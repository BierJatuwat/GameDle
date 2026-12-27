using IdleRpg.Core;
using IdleRpg.Data;
using static IdleRpg.Tests.BattleSetup;

namespace IdleRpg.Tests;

public class StatusTests
{
    private static readonly GameData Data = GameData.Load(TestPaths.Data);

    // No variance and certain hits, so damage numbers are exact.
    private static readonly CombatConfig Exact = Config with
    {
        VarianceMinBp = 10000, VarianceMaxBp = 10000, HitMaxBp = 10000,
    };

    private static UnitStats Fighter(int atk = 100, int range = 1, int hp = 1000) =>
        Stats(hp: hp, atk: atk, range: range, accuracyBp: 10000) with { CritChanceBp = 0, MaxMp = 100 };

    // Sturdy, harmless and unable to move.
    private static UnitSpec Dummy(HexCell cell, params UnitTag[] tags) =>
        Enemy(cell, Stats(hp: 100000, atk: 1, range: 20, intervalMs: 1_000_000)) with { Tags = tags };

    private static UnitSpec Hero(HexCell cell, UnitStats stats, params EquippedSkill[] skills) =>
        Player(cell, stats) with { Skills = skills };

    private static EquippedSkill Skill(
        string id, EffectDef effect, int cooldownMs = 60000, SkillCategory category = SkillCategory.SingleDamage,
        Affects affects = Affects.Enemies, UnitTag? requiresTag = null, ShapeDef? shape = null) =>
        new(
            new SkillDef(
                id, id, SkillKind.Active, Array.Empty<SkillClassDef>(), 20, category, NoteType.Attack,
                new[] { SkillTag.Spell }, cooldownMs, 0, 0, false,
                new TargetingDef(4, shape ?? new ShapeDef(ShapeType.Single), affects, false, requiresTag),
                new[] { effect }),
            1);

    private static EquippedSkill Passive(string id, params EffectDef[] effects) =>
        new(
            new SkillDef(
                id, id, SkillKind.Passive, Array.Empty<SkillClassDef>(), 5, null, null,
                Array.Empty<SkillTag>(), 0, 0, 0, false, null, effects),
            1);

    private static ScaledValue Flat(int value) => new(value, 0);

    private static EffectDef Status(StatusId status, int ms, int valueBp = 0) =>
        new StatusEffect(status, ms, valueBp, Flat(10000));

    private static EffectDef Buff(string stat, int bp, int ms) =>
        new ModifierEffect(stat, Flat(bp), ms, Affects.Self, null);

    private static EffectDef Dot(int totalBp, int ms, StatusId? status = null) =>
        new OverTimeEffect(OverTimeKind.Damage, status, AtkType.P, Flat(totalBp), ms);

    private static BattleResult Run(params UnitSpec[] units) =>
        BattleEngine.Run(Input(units) with { Config = Exact });

    private static List<DamageEvent> Hits(BattleResult result, string source) =>
        result.Events.OfType<DamageEvent>().Where(d => d.SourceId == source).ToList();

    [Fact]
    public void Only_the_strongest_buff_counts_and_the_weaker_one_returns_when_it_ends()
    {
        var result = Run(
            Hero(At(3, 3), Fighter(),
                Skill("small", Buff("damageDealtBp", 2000, 8000), category: SkillCategory.Buff, affects: Affects.Self),
                Skill("big", Buff("damageDealtBp", 3500, 3000), category: SkillCategory.Buff, affects: Affects.Self)),
            Dummy(At(3, 4)));

        var basics = Hits(result, "basic");
        var both = basics.Where(d => d.T >= 500 && d.T < 3500).ToList();
        var after = basics.Where(d => d.T >= 3500 && d.T < 8000).ToList();
        Assert.NotEmpty(both);
        Assert.NotEmpty(after);
        Assert.All(both, d => Assert.Equal(81, d.Amount));
        Assert.All(after, d => Assert.Equal(72, d.Amount));
        Assert.Contains(result.Events.OfType<ModifierExpireEvent>(), e => e.SourceId == "big" && e.T == 3500);
    }

    [Fact]
    public void Permanent_modifiers_add_on_top_of_temporary_ones()
    {
        // Weapon Training Lv1 (+2% P.atk) with a temporary +20% P.atk: 60% of 122.
        var result = Run(
            Hero(At(3, 3), Fighter(),
                new EquippedSkill(Data.Skills.Single(s => s.Id == "weapon-training"), 1),
                Skill("buff", Buff("pAtkBp", 2000, 8000), category: SkillCategory.Buff, affects: Affects.Self)),
            Dummy(At(3, 4)));

        Assert.Equal(73, Hits(result, "basic").First(d => d.T > 0).Amount);
    }

    [Fact]
    public void Over_time_total_is_exact_after_the_remainder()
    {
        // Attack range 0: the caster never adds basic attacks.
        var result = Run(
            Hero(At(3, 3), Fighter(atk: 103, range: 0), Skill("dot", Dot(10000, 8000))),
            Dummy(At(3, 4)));

        var ticks = Hits(result, "dot").Where(d => d.T < 60000).ToList();
        Assert.Equal(Enumerable.Range(1, 8).Select(i => i * 1000), ticks.Select(t => t.T));
        Assert.Equal(new[] { 12, 12, 12, 12, 12, 12, 12, 19 }, ticks.Select(t => t.Amount));
    }

    [Fact]
    public void Boss_resists_stun_for_6_seconds_after_it_ends_but_can_still_be_held()
    {
        var result = Run(
            Hero(At(3, 3), Fighter(range: 0),
                Skill("stun", Status(StatusId.Stun, 1000), cooldownMs: 2000),
                Skill("hold", Status(StatusId.Hold, 1000))),
            Dummy(At(3, 4), UnitTag.Boss));

        var applied = result.Events.OfType<StatusApplyEvent>().ToList();
        var resisted = result.Events.OfType<StatusResistEvent>().Where(r => r.Status == StatusId.Stun).ToList();
        Assert.Contains(result.Events.OfType<StatusExpireEvent>(), e => e.T == 1000 && e.Status == StatusId.Stun);
        Assert.Equal(new[] { 2000, 4000, 6000 }, resisted.Where(r => r.T < 7000).Select(r => r.T));
        Assert.All(resisted, r => Assert.True(r.Immune));
        Assert.Contains(applied, a => a.Status == StatusId.Hold && a.T < 7000);
        Assert.Contains(applied, a => a.Status == StatusId.Stun && a.T == 8000);
    }

    [Fact]
    public void First_hit_on_a_sleeper_does_30_percent_more_and_wakes_it()
    {
        var result = Run(
            Hero(At(3, 3), Fighter(), Skill("sleep", Status(StatusId.Sleep, 3000))),
            Dummy(At(3, 4)));

        var basics = Hits(result, "basic").Where(d => d.UnitId == 1).ToList();
        Assert.Equal(new[] { 78, 60 }, basics.Take(2).Select(d => d.Amount));
        Assert.Contains(
            result.Events.OfType<StatusExpireEvent>(), e => e.Status == StatusId.Sleep && e.T == basics[0].T);
    }

    [Fact]
    public void Over_time_damage_does_not_wake_a_sleeper()
    {
        var result = Run(
            Hero(At(3, 3), Fighter(range: 0),
                Skill("dot", Dot(10000, 4000)),
                Skill("sleep", Status(StatusId.Sleep, 3000))),
            Dummy(At(3, 4)));

        Assert.All(Hits(result, "dot").Where(d => d.T < 60000), d => Assert.Equal(25, d.Amount));
        var woke = result.Events.OfType<StatusExpireEvent>().First(e => e.Status == StatusId.Sleep);
        Assert.Equal(3500, woke.T);
    }

    [Fact]
    public void Hold_person_cannot_be_used_on_a_target_without_the_humanoid_tag()
    {
        var holdPerson = Skill(
            "hold-person", Status(StatusId.Hold, 2000), requiresTag: UnitTag.Humanoid);

        var beast = Run(Hero(At(3, 3), Fighter(), holdPerson), Dummy(At(3, 4)));
        var person = Run(Hero(At(3, 3), Fighter(), holdPerson), Dummy(At(3, 4), UnitTag.Humanoid));

        Assert.DoesNotContain(beast.Events.OfType<CastEvent>(), c => c.SkillId == "hold-person");
        Assert.Contains(person.Events.OfType<StatusApplyEvent>(), a => a.Status == StatusId.Hold);
    }

    [Fact]
    public void Adjacent_hits_on_a_held_target_always_crit()
    {
        var result = Run(
            Hero(At(3, 3), Fighter(), Skill("hold", Status(StatusId.Hold, 3000))),
            Dummy(At(3, 4)));

        Assert.True(Hits(result, "basic")[0].Crit);
    }

    private static EffectDef Blow() => new DamageEffect(AtkType.P, Flat(1000), 1, 0, false, null, false);

    [Fact]
    public void Attacks_and_skills_crit_a_held_target_from_range()
    {
        var result = Run(
            Hero(At(3, 1), Fighter(range: 4),
                Skill("hold", Status(StatusId.Hold, 3000)),
                Skill("zap", Blow())),
            Dummy(At(3, 4)));

        var basics = Hits(result, "basic").Where(d => d.UnitId == 1).ToList();
        Assert.All(basics.Where(d => d.T < 3000), d => Assert.True(d.Crit));
        Assert.All(basics.Where(d => d.T >= 3000 && d.T < 60000), d => Assert.False(d.Crit));
        Assert.Contains(basics, d => d.T < 3000);
        Assert.Contains(basics, d => d.T >= 3000);
        var zap = Assert.Single(Hits(result, "zap"), d => d.T < 60000);
        Assert.True(zap.T < 3000);
        Assert.True(zap.Crit);
    }

    [Fact]
    public void Hold_gives_no_ranged_crit_to_damage_over_time_areas_or_triggers()
    {
        var area = new AreaEffect(2000, 1000, new[] { Blow() });
        var echo = new TriggerEffect("hit", new[] { Blow() }, null, 60000);

        var result = Run(
            Hero(At(3, 1), Fighter(range: 0),
                Skill("hold", Status(StatusId.Hold, 10000)),
                Skill("dot", Dot(10000, 4000)),
                Skill("cloud", area),
                Passive("echo", echo)),
            Dummy(At(3, 4)));

        foreach (var source in new[] { "dot", "cloud", "echo" })
        {
            var hits = Hits(result, source).Where(d => d.T < 10000).ToList();
            Assert.NotEmpty(hits);
            Assert.All(hits, d => Assert.False(d.Crit));
        }
    }

    [Theory]
    [InlineData(0, 8)]
    [InlineData(60000, 1)]
    public void Triggers_that_set_each_other_off_stop(int internalCooldownMs, int expected)
    {
        // A hit deals damage, which is a hit, which deals damage...
        var echo = new TriggerEffect(
            "hit", new EffectDef[] { new DamageEffect(AtkType.P, Flat(1000), 1, 0, false, null, false) },
            null, internalCooldownMs);

        var result = Run(Hero(At(3, 3), Fighter(), Passive("echo", echo)), Dummy(At(3, 4)));

        Assert.Equal(expected, Hits(result, "echo").Count(d => d.T == 0));
        Assert.Equal(BattleOutcome.Defeat, result.Outcome);
    }

    [Fact]
    public void Poison_stacks_up_to_10_and_each_stack_runs_out_on_its_own()
    {
        var result = Run(
            Hero(At(3, 3), Fighter(range: 0), Skill("venom", Status(StatusId.Poison, 8000), cooldownMs: 500)),
            Dummy(At(3, 4)));

        var applied = result.Events.OfType<StatusApplyEvent>().ToList();
        Assert.Equal(10, applied.Max(a => a.Stacks));
        Assert.All(applied, a => Assert.InRange(a.Stacks, 1, 10));
    }

    [Fact]
    public void Enemies_cannot_target_a_hidden_unit_until_it_attacks()
    {
        var hidden = Hero(
            At(3, 3), Fighter(range: 0),
            Skill("hide", Status(StatusId.Stealth, 3000), category: SkillCategory.Buff, affects: Affects.Self));
        var result = Run(hidden, Enemy(At(3, 4)));

        Assert.DoesNotContain(result.Events.OfType<BasicAttackEvent>(), a => a.UnitId == 2 && a.T < 3000);
        Assert.Contains(result.Events.OfType<BasicAttackEvent>(), a => a.UnitId == 2 && a.T >= 3000);

        var attacking = Run(Hero(At(3, 3), Fighter(), hidden.Skills[0]), Enemy(At(3, 4)));
        Assert.Contains(
            attacking.Events.OfType<StatusExpireEvent>(), e => e.Status == StatusId.Stealth && e.T < 3000);
    }

    [Fact]
    public void A_taunted_enemy_attacks_the_taunter()
    {
        var result = Run(
            Hero(At(2, 3), Fighter()),
            Hero(At(4, 3), Fighter(range: 0), Skill("taunt", Status(StatusId.Taunt, 6000))),
            Enemy(At(3, 4), Stats(hp: 5000, range: 4)));

        var taunted = result.Events.OfType<StatusApplyEvent>().Single(a => a.Status == StatusId.Taunt && a.T == 0);
        Assert.Equal(3, taunted.TargetId);
        Assert.All(
            result.Events.OfType<BasicAttackEvent>().Where(a => a.UnitId == 3 && a.T < 6000),
            a => Assert.Equal(2, a.TargetId));
    }

    [Fact]
    public void A_lingering_area_hits_whoever_stands_in_it_at_each_pulse()
    {
        var cloud = new AreaEffect(
            3000, 1000, new EffectDef[] { new DamageEffect(AtkType.P, Flat(5000), 1, 0, false, null, false) });

        var result = Run(
            Hero(At(3, 3), Fighter(range: 0),
                Skill("cloud", cloud, shape: new ShapeDef(ShapeType.Circle, Radius: 1))),
            Dummy(At(3, 4)));

        Assert.Equal(new[] { 1000, 2000, 3000 }, Hits(result, "cloud").Where(d => d.T < 60000).Select(d => d.T));
        Assert.Contains(result.Events.OfType<AreaExpireEvent>(), e => e.T == 3000);
    }

    [Fact]
    public void Slow_lengthens_the_time_between_attacks()
    {
        var result = Run(
            Hero(At(3, 3), Fighter(range: 0), Skill("slow", Status(StatusId.Slow, 60000))),
            Enemy(At(3, 4), Stats(hp: 5000, atk: 1)));

        // The first attack lands after the slow: 1500 ms becomes 1950, seen on 100 ms ticks.
        var attacks = result.Events.OfType<BasicAttackEvent>().Where(a => a.UnitId == 2).ToList();
        Assert.Equal(2000, attacks[1].T - attacks[0].T);
    }

    [Fact]
    public void Fights_with_statuses_are_repeatable()
    {
        var skills = new[]
        {
            Skill("venom", Status(StatusId.Poison, 8000), cooldownMs: 500),
            Skill("stun", Status(StatusId.Stun, 1000), cooldownMs: 3000),
        };
        var units = new[] { Hero(At(3, 3), Fighter(), skills), Enemy(null), Enemy(null) };

        var first = BattleEngine.Run(Input(units, seed: 5));
        var second = BattleEngine.Run(Input(units, seed: 5));

        Assert.Equal(
            EventLogSerializer.Serialize(first.Events), EventLogSerializer.Serialize(second.Events));
        Assert.Contains("type=statusApply", EventLogSerializer.Serialize(first.Events));
    }
}
