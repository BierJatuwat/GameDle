using IdleRpg.Core;
using IdleRpg.Data;
using static IdleRpg.Tests.BattleSetup;

namespace IdleRpg.Tests;

/// <summary>What worn items do while the fight runs (task 31).</summary>
public class ItemBattleTests
{
    private static GameData Game => ItemFixtures.Game;

    private static SkillDef Def(string id) => Game.Skills.Single(s => s.Id == id);

    private static TriggerEffect On(
        string on, EffectDef effect, string? source = null, int cooldown = 0, bool proc = false, bool once = true,
        int chance = 0, int every = 0) =>
        new(on, new[] { effect }, null, cooldown)
        {
            View = EventDef.Doer,
            Filter = source is null ? null : new TagFilterDef(new[] { "source:" + source }, Array.Empty<string>(), Array.Empty<string>()),
            IgnoresProc = !proc,
            OncePerAction = once,
            ChanceBp = chance,
            Every = every,
        };

    private static EquippedSkill Item(string id, params EffectDef[] effects) => new(
        new SkillDef(
            "item:" + id, id, SkillKind.Passive, Array.Empty<SkillClassDef>(), 1, null, null,
            new[] { "spell", "untyped" }, 0, 0, false, null, effects),
        1);

    private static UnitSpec Hero(int col, int row, int range, params EquippedSkill[] skills) =>
        Player(At(col, row), Stats(hp: 100_000, atk: 100, range: range, moveMs: 100_000, accuracyBp: 100_000),
            range > 1 ? Behavior.KeepDistance : Behavior.Frontline) with
        {
            Skills = skills,
        };

    private static UnitSpec Dummy(int col, int row, int atk = 1) =>
        Enemy(At(col, row), Stats(hp: 100_000, atk: atk, range: 1, moveMs: 100_000));

    private static IReadOnlyList<BattleEvent> Fight(EffectRegistry? effects, params UnitSpec[] units) =>
        BattleEngine.Run(Input(units) with { Config = Game.Combat, Effects = effects }).Events;

    private static IReadOnlyList<BattleEvent> Fight(params UnitSpec[] units) => Fight(null, units);

    private static List<DamageEvent> Damage(IReadOnlyList<BattleEvent> log, string source) =>
        log.OfType<DamageEvent>().Where(d => d.SourceId == source).ToList();

    // Basic attacks that landed: only those set a "hit" off.
    private static int Swings(IReadOnlyList<BattleEvent> log) => Damage(log, "basic").Count(d => d.UnitId == 1);

    // Every time a skill was sent out on a single enemy, landed or not.
    private static int Sent(IReadOnlyList<BattleEvent> log, string source) =>
        Damage(log, source).Count + log.OfType<MissEvent>().Count(m => m.SourceId == source);

    private static CastSkillEffect Cast(string skill, int level = 3) => new(Def(skill), level);

    [Theory]
    [InlineData(2, 1, 3, 4)]
    [InlineData(1, 4, 5, 6)]
    public void An_attack_an_item_casts_starts_from_whom_was_hit(int heroCol, int range, int targetCol, int behindCol)
    {
        var hero = Hero(heroCol, 3, range, Item("orb", On("hit", Cast("fireball"), "basic")));

        var log = Fight(hero, Dummy(targetCol, 3), Dummy(behindCol, 3));

        // The one behind is out of the hero's own reach but inside the blast round the target.
        var struck = Damage(log, "item:orb/fireball").Select(d => d.TargetId).Distinct().OrderBy(id => id);
        Assert.Equal(new[] { 2, 3 }, struck);
        Assert.DoesNotContain(log.OfType<CastEvent>(), c => c.UnitId == 1);
    }

    [Fact]
    public void Help_an_item_casts_starts_from_the_wearer()
    {
        var hero = Hero(3, 3, 1, Item("charm", On("damageTaken", Cast("cure-wounds")) with { View = EventDef.Receiver }));

        var log = Fight(hero, Dummy(4, 3, atk: 300));

        var heals = log.OfType<HealEvent>().Where(h => h.SourceId == "item:charm/cure-wounds").ToList();
        Assert.NotEmpty(heals);
        Assert.All(heals, h => Assert.Equal(1, h.TargetId));
    }

    [Fact]
    public void What_an_item_casts_does_not_set_items_off_again()
    {
        var spark = Item("spark", On("hit", Cast("burning-hands"), once: false));

        var log = Fight(Hero(3, 3, 1, spark), Dummy(4, 3));

        Assert.Equal(Swings(log), Sent(log, "item:spark/burning-hands"));
    }

    [Fact]
    public void An_item_that_answers_procs_stops_at_the_depth_limit()
    {
        var echo = Item("echo", On("hit", Cast("burning-hands"), proc: true, once: false));

        var log = Fight(Hero(3, 3, 1, echo), Dummy(4, 3));

        var procs = Damage(log, "item:echo/burning-hands").Count;
        Assert.True(procs > Swings(log));
        Assert.True(procs <= Swings(log) * Game.Combat.TriggerMaxDepth);
    }

    [Fact]
    public void Chance_and_cooldown_hold_a_cast_back()
    {
        var always = Item("a", On("hit", Cast("burning-hands"), "basic"));
        var half = Item("a", On("hit", Cast("burning-hands"), "basic", chance: 5000));
        var slow = Item("a", On("hit", Cast("burning-hands"), "basic", cooldown: 3000));
        int Casts(EquippedSkill item) => Damage(Fight(Hero(3, 3, 1, item), Dummy(4, 3)), "item:a/burning-hands").Count;

        Assert.InRange(Casts(half), 1, Casts(always) - 1);
        var times = Damage(Fight(Hero(3, 3, 1, slow), Dummy(4, 3)), "item:a/burning-hands").Select(d => d.T).ToList();
        Assert.All(times.Zip(times.Skip(1)), pair => Assert.True(pair.Second - pair.First >= 3000));
    }

    [Fact]
    public void Every_third_basic_attack_casts()
    {
        var third = Item("third", On("hit", Cast("burning-hands"), "basic", every: 3));

        var log = Fight(Hero(3, 3, 1, third), Dummy(4, 3));

        Assert.Equal(Swings(log) / 3, Sent(log, "item:third/burning-hands"));
    }

    [Fact]
    public void A_skill_that_strikes_many_rolls_once()
    {
        var fireball = new EquippedSkill(Def("fireball"), 1);
        var item = Item("once", On("hit", Cast("burning-hands"), "skill"));

        var log = Fight(Hero(2, 3, 4, fireball, item), Dummy(5, 3), Dummy(6, 3));

        var fireballs = log.OfType<CastEvent>().Count(c => c.SkillId == "fireball");
        // Once for each fireball, however many it struck: one cast of the item's skill, at one of them.
        var procs = log.Where(e => e is DamageEvent { SourceId: "item:once/burning-hands" }
                or MissEvent { SourceId: "item:once/burning-hands" })
            .Select(e => e.T)
            .Distinct()
            .Count();
        Assert.True(fireballs > 0);
        Assert.InRange(procs, fireballs - 1, fireballs);
    }

    [Fact]
    public void A_trigger_can_set_up_the_next_action()
    {
        // Only a skill spends it: with no filter the next basic attack would.
        var twice = Item("twice", On("cast", new NextActionEffect(Bp.One, 1, true)
        {
            Filter = new TagFilterDef(new[] { "source:skill" }, Array.Empty<string>(), Array.Empty<string>()),
        }));
        var fireball = new EquippedSkill(Def("fireball") with { CooldownMs = 20_000 }, 1);
        int Casts(params EquippedSkill[] skills) =>
            Fight(Hero(2, 3, 4, skills), Dummy(5, 3)).OfType<CastEvent>().Count(c => c.SkillId == "fireball");

        Assert.True(Casts(fireball, twice) > Casts(fireball));
    }

    [Fact]
    public void A_next_action_may_repeat_and_hit_harder()
    {
        var double_ = Item("d", On("hit", new NextActionEffect(Bp.One, 2, false), "basic"));

        var log = Fight(Hero(3, 3, 1, double_), Dummy(4, 3));

        Assert.True(Swings(log) > log.OfType<BasicAttackEvent>().Count(a => a.UnitId == 1) * 3 / 2);
    }

    [Fact]
    public void A_conditional_modifier_counts_only_while_it_holds_and_only_for_its_tags()
    {
        EquippedSkill Rage(string tag) => Item("rage", new ModifierEffect(
            "damageDealtBp", new ScaledValue(10_000, 0), null, Affects.Self, null)
        {
            Filter = new TagFilterDef(new[] { tag }, Array.Empty<string>(), Array.Empty<string>()),
            While = new SkillConditions { SelfHpBelowBp = 3000 },
        });
        int FirstHit(string tag, int? hp) => Damage(
            Fight(Hero(3, 3, 1, Rage(tag)) with { StartHp = hp }, Dummy(4, 3)), "basic")[0].Amount;

        var full = FirstHit("kind:physical", null);
        Assert.InRange(FirstHit("kind:physical", 1000), full * 2 - 1, full * 2 + 1);
        Assert.Equal(full, FirstHit("kind:spell", 1000));
    }

    [Fact]
    public void Three_fireballs_never_strike_one_enemy_twice()
    {
        var three = Def("fireball") with { Copies = new CopiesDef(3, 6000, false) };
        var alone = Fight(Hero(2, 3, 4, new EquippedSkill(three, 1)), Dummy(5, 3));
        var spread = Fight(Hero(2, 3, 4, new EquippedSkill(three, 1)), Dummy(5, 1), Dummy(5, 3), Dummy(5, 5));
        static IEnumerable<IGrouping<(int, int), DamageEvent>> PerCast(IReadOnlyList<BattleEvent> log) =>
            Damage(log, "fireball").GroupBy(d => (d.T, d.TargetId));

        Assert.NotEmpty(Damage(alone, "fireball"));
        Assert.All(PerCast(alone), g => Assert.Single(g));
        Assert.All(PerCast(spread), g => Assert.Single(g));
        Assert.Contains(
            Damage(spread, "fireball").GroupBy(d => d.T), cast => cast.Select(d => d.TargetId).Distinct().Count() == 3);
    }

    private static EquippedSkill Burner() => Item(
        "burner", On("hit", new OverTimeEffect(
            OverTimeKind.Damage, StatusId.Burn, AtkType.M, new ScaledValue(20_000, 0), 8000), "basic"));

    private static EquippedSkill Rule(string name, string? param = null) => Item(
        "ash", new CustomEffect(
            name,
            param is null
                ? new Dictionary<string, string>()
                : new Dictionary<string, string> { ["stacks"] = param }));

    [Fact]
    public void The_burn_rule_keeps_more_than_one_burn()
    {
        int Stacks(params EquippedSkill[] skills) => Fight(Hero(3, 3, 1, skills), Dummy(4, 3))
            .OfType<StatusApplyEvent>().Where(s => s.Status == StatusId.Burn).Max(s => s.Stacks);
        int Burned(params EquippedSkill[] skills) =>
            Damage(Fight(Hero(3, 3, 1, skills), Dummy(4, 3)), "item:burner").Sum(d => d.Amount);

        Assert.True(Burned(Burner(), Rule(ItemRules.BurnStacks, "2")) > Burned(Burner()) * 3 / 2);
        Assert.True(Stacks(Burner()) >= 1);
    }

    [Fact]
    public void The_log_tells_how_many_burns_there_are()
    {
        List<BattleEvent> Burns(params EquippedSkill[] skills) => Fight(Hero(3, 3, 1, skills), Dummy(4, 3))
            .Where(e => e is StatusApplyEvent { Status: StatusId.Burn } or StatusExpireEvent { Status: StatusId.Burn }).ToList();
        static int Left(BattleEvent e) => e is StatusApplyEvent on ? on.Stacks : ((StatusExpireEvent)e).Stacks;

        // One who keeps two at once, and one who does not.
        Assert.Equal(2, Burns(Burner(), Rule(ItemRules.BurnStacks, "2")).Max(Left));
        Assert.All(Burns(Burner()), e => Assert.Equal(e is StatusApplyEvent ? 1 : 0, Left(e)));
    }

    [Fact]
    public void Fire_skills_detonate_what_is_left_of_a_burn()
    {
        var fireball = new EquippedSkill(Def("fireball"), 1);

        var log = Fight(
            Hero(3, 3, 1, fireball, Burner(), Rule(ItemRules.DetonateBurn)), Dummy(4, 3));

        Assert.NotEmpty(Damage(log, "item:ash"));
    }

    // A rule the game does not have, registered from the test alone.
    private sealed class DoubleDamageRule : IEffectHandler
    {
        public bool PerCast(EffectDef effect) => true;

        public bool CanUse(EffectContext context, EffectDef effect) => true;

        public void Apply(EffectContext context, EffectDef effect) =>
            context.ApplyModifier(true, "damageDealtBp", 10_000, null);
    }

    [Fact]
    public void A_rule_registered_from_outside_works()
    {
        var game = ItemFixtures.Load(
            root => ItemFixtures.Edit(root, "items/sets.json", sets =>
                sets[0]!["bonuses"]![0]!["effects"]!.AsArray().Add(
                    System.Text.Json.Nodes.JsonNode.Parse("""{"type":"rule","rule":"testDouble"}"""))),
            new[] { new RuleDef("testDouble", Array.Empty<string>()) });
        var rule = game.Items.Sets[0].Bonuses[0].Effects.OfType<RuleGrant>().Single(r => r.Rule == "testDouble");
        var registry = EffectRegistry.CreateDefault();
        registry.RegisterCustom(rule.Rule, new DoubleDamageRule());
        int FirstHit(EffectRegistry? effects, params EquippedSkill[] skills) =>
            Damage(Fight(effects, Hero(3, 3, 1, skills), Dummy(4, 3)), "basic")[0].Amount;

        var plain = FirstHit(null);
        var doubled = FirstHit(registry, Item("set", new CustomEffect(rule.Rule, rule.Params)));

        Assert.InRange(doubled, plain * 2 - 1, plain * 2 + 1);
    }

    [Fact]
    public void The_same_items_and_seed_give_the_same_log()
    {
        var half = Item("a", On("hit", Cast("burning-hands"), "basic", chance: 5000));
        string Log() => EventLogSerializer.Serialize(Fight(Hero(3, 3, 1, half), Dummy(4, 3)));

        Assert.Equal(Log(), Log());
    }
}
