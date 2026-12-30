using IdleRpg.Core;
using static IdleRpg.Tests.BattleSetup;
using static IdleRpg.Tests.TierSetup;

namespace IdleRpg.Tests;

/// <summary>The five behaviours the game's owner confirmed for task 16b.</summary>
public class ClassFixTests
{
    private static readonly ClassId Sorcerer = ClassId.Sorcerer;

    private static SkillDef Def(string id) => Game.Skills.Single(s => s.Id == id);

    private static EquippedSkill Equip(string id, int level = 1, int delayMs = 0) =>
        new(Def(id), level) { InitialCooldownMs = delayMs };

    private static List<DamageEvent> From(IReadOnlyList<BattleEvent> events, string source) =>
        events.OfType<DamageEvent>().Where(d => d.SourceId == source).ToList();

    private static UnitSpec Delay(UnitSpec hero, string id, int delayMs) =>
        hero with
        {
            Skills = hero.Skills
                .Select(s => s.Def.Id == id ? s with { InitialCooldownMs = delayMs } : s).ToArray(),
        };

    // ---- 1. Metamagic waits for a spell it can change ----

    [Fact]
    public void A_full_gauge_waits_through_spells_that_Empowered_cannot_change()
    {
        var ward = Stand(
            "ward", Sorcerer, NoteType.Buff, SkillCategory.Buff, SkillTag.Spell, cooldownMs: 100,
            affects: Affects.Self, effects: new ShieldEffect(AtkType.M, new ScaledValue(100, 0), 100));
        var bolt = Stand(
            "bolt", Sorcerer, kind: SkillTag.Spell, cooldownMs: 60_000, effects: Damage(10000, AtkType.M));
        var hero = Delay(Hero(Sorcerer, 1, skills: new[] { bolt, ward }), "bolt", 10_000);

        var events = Fight(hero, Dummy(Front()));

        var cast = events.OfType<CastEvent>().First(c => c.SkillId == "bolt").T;
        var counts = events.OfType<GaugeChangeEvent>().Where(g => g.T < cast).Select(g => g.Value).ToList();
        Assert.Equal(new[] { 1, 2, 3, 4 }, counts);
        Assert.True(events.OfType<CastEvent>().Count(c => c.SkillId == "ward" && c.T < cast) > 4);
        var use = events.OfType<GaugeUseEvent>().First();
        Assert.Equal((cast, "empowered"), (use.T, use.UseId));
        Assert.Equal(112, From(events, "bolt")[0].Amount);
    }

    [Fact]
    public void Heightened_does_not_take_a_spell_without_a_chance_to_raise()
    {
        var mark = Stand(
            "mark", Sorcerer, NoteType.Control, SkillCategory.SingleDamage, SkillTag.Spell, cooldownMs: 100,
            effects: new ModifierEffect("damageTakenBp", new ScaledValue(100, 0), 1000, Affects.Enemies, null));
        var hero = Hero(Sorcerer, 2, new[] { "heightened" }, new[] { mark });

        var events = Fight(hero, Dummy(Front()));

        Assert.Empty(events.OfType<GaugeUseEvent>());
        Assert.Equal(4, events.OfType<GaugeChangeEvent>().Last().Value);
    }

    // ---- 2. Jack of All Trades raises heals and shields ----

    // P.atk 200 and M.atk 100, and Jack of All Trades at 5: 30% of P.atk counts as M.atk.
    private static UnitSpec Jack(params EquippedSkill[] skills)
    {
        var bare = TierSetup.Hero(ClassId.Bard, 1);
        return bare with
        {
            // Each is cast once.
            Skills = skills.Select(s => s with { Def = s.Def with { CooldownMs = 600_000 } })
                .Prepend(Equip("jack-of-all-trades", 5)).ToArray(),
            Gauges = Array.Empty<EquippedGauge>(),
            Stats = bare.Stats with { PAtk = 200 },
            StartHp = 100,
        };
    }

    [Fact]
    public void Jack_of_All_Trades_raises_the_shield_of_another_class()
    {
        var events = Fight(Jack(Equip("shield")), Dummy(Front()));

        // 80% of 100 + 60.
        Assert.Equal(128, events.OfType<ShieldGainEvent>().First().Amount);
    }

    [Fact]
    public void Jack_of_All_Trades_raises_heals_and_heals_over_time_of_another_class()
    {
        var mend = Stand(
            "mend", ClassId.Cleric, NoteType.Heal, SkillCategory.Heal, SkillTag.Spell, cooldownMs: 60_000,
            affects: Affects.Allies, effects: new EffectDef[]
            {
                new HealEffect(AtkType.M, new ScaledValue(10000, 0)),
                new OverTimeEffect(OverTimeKind.Heal, null, AtkType.M, new ScaledValue(10000, 0), 1000),
            });

        var events = Fight(Jack(new EquippedSkill(mend, 1)), Dummy(Front()));

        Assert.Equal(new[] { 160, 160 }, events.OfType<HealEvent>().Select(h => h.Amount).Take(2));
    }

    [Fact]
    public void Jack_of_All_Trades_leaves_Bard_skills_and_basic_attacks_alone()
    {
        var events = Fight(Jack(Equip("cure-wounds")), Dummy(Front()));

        // Cure Wounds is a Bard skill too, so it gets nothing extra: 120% of 100.
        Assert.Equal(120, events.OfType<HealEvent>().First().Amount);
        // A basic attack is 60% of 200; with the bonus it would be 138.
        Assert.Equal(120, From(events, "basic").First(d => d.UnitId == 1).Amount);
    }

    // ---- 3. Grand Finale weighs each charge ----

    private static UnitSpec Finisher(int startStrengthBp, params EquippedSkill[] skills)
    {
        var full = TierSetup.Hero(ClassId.Bard, 1);
        var gauges = full.Gauges.Select(g => g with
        {
            Uses = Array.Empty<GaugeUseChoice>(),
            Passives = g.Passives.Where(p => p.Id == "notes")
                .Select(p => p with
                {
                    Params = new Dictionary<string, int>(p.Params) { ["startStrengthBp"] = startStrengthBp },
                })
                .ToList(),
        }).ToArray();
        return full with { Skills = skills, Gauges = gauges };
    }

    [Theory]
    [InlineData(6000, 248)]
    [InlineData(7500, 260)]
    [InlineData(9000, 272)]
    [InlineData(10000, 280)]
    public void Grand_Finale_adds_80_percent_times_the_charge_strength(int strength, int amount)
    {
        var events = Fight(Finisher(strength, Equip("grand-finale")), Dummy(Front()));

        Assert.Equal(amount, From(events, "grand-finale")[0].Amount);
    }

    [Fact]
    public void Grand_Finale_adds_every_charge_at_its_own_strength()
    {
        // Four different attack skills make a charge of 60% beside the full one held at the start.
        var hero = Finisher(
            10000, Equip("blade-flourish"), Equip("thunderwave"), Equip("shatter"), Equip("blade-dance"),
            Equip("grand-finale", delayMs: 9000));

        var events = Fight(hero, Dummy(Front()));

        var blow = From(events, "grand-finale")[0];
        var held = events.OfType<GaugeChangeEvent>().Last(g => g.GaugeId == "charges" && g.T < blow.T);
        Assert.Equal(2, held.Value);
        // 200% + 80% + 48%.
        Assert.Equal(328, blow.Amount);
    }

    // ---- 4. Twin Soul goes by category ----

    private static List<ShieldGainEvent> FriendShields(UnitSpec hero)
    {
        var friend = Player(At(2, 3), Stats(hp: Huge, atk: 1));
        return Fight(hero, friend, Dummy(Front())).OfType<ShieldGainEvent>().Where(s => s.TargetId == 2).ToList();
    }

    [Fact]
    public void Twin_Soul_shares_Shield()
    {
        var hero = TierSetup.Hero(Sorcerer, 3) with { Skills = new[] { Equip("shield") } };

        // Half of 80% of 100.
        Assert.Equal(40, FriendShields(hero)[0].Amount);
    }

    [Theory]
    [InlineData(SkillCategory.Buff, true)]
    [InlineData(SkillCategory.Defense, true)]
    [InlineData(SkillCategory.Heal, false)]
    public void Twin_Soul_looks_at_the_category_of_a_self_skill(SkillCategory category, bool shared)
    {
        // A note type that says nothing about it.
        var ward = Stand(
            "ward", Sorcerer, NoteType.Control, category, SkillTag.Spell, cooldownMs: 60_000,
            affects: Affects.Self, effects: new ShieldEffect(AtkType.M, new ScaledValue(10000, 0), 5000));
        var hero = TierSetup.Hero(Sorcerer, 3, skills: new[] { ward }) with { StartHp = 100 };

        Assert.Equal(shared, FriendShields(hero).Count > 0);
    }

    // ---- 5. Revivify is once a fight for each Cleric ----

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Revivify_works_once_for_each_Cleric_who_has_it(int clerics)
    {
        var cleric = TierSetup.Hero(ClassId.Cleric, 1) with
        {
            Skills = new[] { Equip("revivify") }, Gauges = Array.Empty<EquippedGauge>(),
        };
        var frail = Player(At(3, 3).Offset(0), Stats(hp: 10, atk: 1));
        var units = new List<UnitSpec>
        {
            cleric with { StartCell = At(2, 2) },
            frail with { StartCell = At(3, 3) },
            frail with { StartCell = At(4, 3) },
            Enemy(Front(), Stats(hp: Huge, atk: 400, range: 2, intervalMs: 1000)),
        };
        if (clerics == 2)
        {
            units.Add(cleric with { StartCell = At(2, 1) });
        }

        var events = Fight(units.ToArray());

        var revivals = events.OfType<HealEvent>().Where(h => h.SourceId == "revivify").ToList();
        Assert.Equal(clerics, revivals.Count);
        Assert.Equal(clerics, revivals.Select(r => r.UnitId).Distinct().Count());
        // The same friend or the other one dies again with nobody left to raise them.
        Assert.True(events.OfType<DeathEvent>().Count() >= 2);
    }
}
