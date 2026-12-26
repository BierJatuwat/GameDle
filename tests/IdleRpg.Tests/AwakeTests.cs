using IdleRpg.Core;
using IdleRpg.Data;
using static IdleRpg.Tests.BattleSetup;

namespace IdleRpg.Tests;

/// <summary>One effect test for every awake in the data.</summary>
public class AwakeTests
{
    private const int Huge = 100_000;

    private static readonly GameData Data = GameData.Load(TestPaths.Data);

    private static readonly UnitFactory Factory = new(
        Data.Skills, Data.ClassStats, Data.ClassTiers, Data.Combat, new BaseStatCalculator(Data.ClassStats));

    private static readonly CombatConfig Exact = Config with
    {
        VarianceMinBp = 10000, VarianceMaxBp = 10000, HitMaxBp = 10000, StatusMaxBp = 10000,
    };

    // Four class levels allow level 20. Attacks are 100, never missing or critting.
    private static UnitSpec Hero(ClassId classId, string skill, int level, int choice = 0, int delayMs = 0)
    {
        var build = new CharacterBuild(
            "hero", Enumerable.Repeat(classId, 4).ToList(), new[] { new SkillLevel(skill, level) },
            new[] { new LoadoutEntry(skill) })
        {
            AwakeChoices = new Dictionary<string, int> { [skill] = choice },
            GaugeUses = Array.Empty<GaugeUseChoice>(),
        };
        var spec = Factory.Create(build, At(3, 3));
        return spec with
        {
            Stats = spec.Stats with
            {
                PAtk = 100, MAtk = 100, AccuracyBp = 10000, CritChanceBp = 0, StatusPowerBp = 10000,
            },
            Skills = spec.Skills.Select(s => s with { InitialCooldownMs = delayMs }).ToList(),
        };
    }

    private static UnitSpec Dummy(HexCell cell, int hp = Huge, int atk = 1, int intervalMs = 1_000_000) =>
        Enemy(cell, Stats(hp: hp, atk: atk, range: 20, intervalMs: intervalMs));

    // In front of the hero: direction 1 and its neighbors.
    private static HexCell Front(int steps = 1) => At(3, 3).Offset(1, steps);

    private static IReadOnlyList<BattleEvent> Run(params UnitSpec[] units) =>
        BattleEngine.Run(Input(units) with { Config = Exact }).Events;

    private static List<DamageEvent> Hits(IReadOnlyList<BattleEvent> events, string source, int t = 0) =>
        events.OfType<DamageEvent>().Where(d => d.SourceId == source && d.T == t).ToList();

    private static EquippedSkill Big(Affects affects, int castMs, params EffectDef[] effects) =>
        new(
            new SkillDef(
                "big", "big", SkillKind.Active, Array.Empty<SkillClassDef>(), 1, SkillCategory.SingleDamage,
                NoteType.Attack, new[] { SkillTag.Physical }, 60_000, 0, castMs, true,
                new TargetingDef(20, new ShapeDef(ShapeType.Single), affects, false), effects),
            1);

    [Fact]
    public void Power_Strike_1_cuts_the_targets_armor()
    {
        var events = Run(Hero(ClassId.Fighter, "power-strike", 6), Dummy(Front()));

        var cuts = events.OfType<ModifierApplyEvent>().Where(m => m.T == 0 && m.SourceId == "power-strike");
        Assert.Equal(new[] { -1000, -1000 }, cuts.Select(m => m.ValueBp));
    }

    [Theory]
    [InlineData(0, 2, 198)] // two hits of 60%
    [InlineData(1, 1, 462)] // one hit, 40% harder
    public void Power_Strike_2_hits_twice_or_harder(int choice, int count, int amount)
    {
        var hits = Hits(Run(Hero(ClassId.Fighter, "power-strike", 11, choice), Dummy(Front())), "power-strike");

        Assert.Equal(Enumerable.Repeat(amount, count), hits.Select(h => h.Amount));
    }

    [Theory]
    [InlineData(15, false)]
    [InlineData(16, true)]
    public void Power_Strike_3_has_no_cooldown_after_a_crit(int level, bool reset)
    {
        var hero = Hero(ClassId.Fighter, "power-strike", level);
        hero = hero with { Stats = hero.Stats with { CritChanceBp = 10000 } };

        var casts = Run(hero, Dummy(Front())).OfType<CastEvent>().ToList();

        Assert.Equal(reset, casts[1].T < 4000);
    }

    [Fact]
    public void Cleave_1_makes_targets_bleed()
    {
        var events = Run(Hero(ClassId.Fighter, "cleave", 6), Dummy(Front()));

        Assert.Contains(events.OfType<StatusApplyEvent>(), s => s.Status == StatusId.Bleed && s.T == 0);
        Assert.Equal(10, Assert.Single(Hits(events, "cleave", 1000)).Amount); // 60 over 6 s
    }

    [Theory]
    [InlineData(0, 6)]
    [InlineData(1, 3)]
    public void Cleave_2_widens_to_a_ring_or_hits_harder(int choice, int targets)
    {
        var around = Enumerable.Range(0, 6).Select(d => Dummy(At(3, 3).Neighbor(d))).ToArray();

        var hits = Hits(Run(around.Prepend(Hero(ClassId.Fighter, "cleave", 11, choice)).ToArray()), "cleave");

        Assert.Equal(targets, hits.Count);
        Assert.Equal(choice == 0 ? 210 : 315, hits[0].Amount);
    }

    [Theory]
    [InlineData(15, 1)]
    [InlineData(16, 3)]
    public void Cleave_3_fills_momentum_once_per_target(int level, int momentum)
    {
        var events = Run(
            Hero(ClassId.Fighter, "cleave", level),
            Dummy(At(3, 3).Neighbor(0)), Dummy(At(3, 3).Neighbor(1)), Dummy(At(3, 3).Neighbor(2)));

        Assert.Equal(momentum, events.OfType<GaugeChangeEvent>().Last(g => g.T == 0).Value);
    }

    [Fact]
    public void Shield_Bash_1_gives_a_shield()
    {
        var hero = Hero(ClassId.Fighter, "shield-bash", 6);

        var shield = Assert.Single(Run(hero, Dummy(Front())).OfType<ShieldGainEvent>(), s => s.T == 0);

        Assert.Equal((1, hero.Stats.MaxHp * 5 / 100), (shield.TargetId, shield.Amount));
    }

    [Fact]
    public void Shield_Bash_2_stuns_longer()
    {
        var events = Run(Hero(ClassId.Fighter, "shield-bash", 11, 0), Dummy(Front()));

        Assert.Equal(2500, events.OfType<StatusApplyEvent>().First().DurationMs);
    }

    [Fact]
    public void Shield_Bash_2_or_pushes_two_cells()
    {
        var events = Run(Hero(ClassId.Fighter, "shield-bash", 11, 1), Dummy(Front()));

        Assert.Equal(2, events.OfType<MoveEvent>().Count(m => m.T == 0 && m.UnitId == 2));
    }

    [Theory]
    [InlineData(15, false)]
    [InlineData(16, true)]
    public void Shield_Bash_3_interrupts_a_big_cast_without_needing_the_stun(int level, bool interrupted)
    {
        var hero = Hero(ClassId.Fighter, "shield-bash", level, delayMs: 1000);
        hero = hero with
        {
            Skills = hero.Skills.Select(s => s with
            {
                Def = s.Def with { Effects = s.Def.Effects.Where(e => e is not StatusEffect).ToList() },
            }).ToList(),
        };
        var boss = Dummy(Front()) with
        {
            Skills = new[] { Big(Affects.Enemies, 5000, new DamageEffect(AtkType.P, Flat, 1, 0, false, null, false)) },
        };

        var events = Run(hero, boss);

        Assert.Equal(interrupted, events.OfType<CastInterruptedEvent>().Any(c => c.T == 1000));
    }

    private static ScaledValue Flat => new(10000, 0);

    [Fact]
    public void Second_Wind_1_removes_a_status()
    {
        var hero = Hero(ClassId.Fighter, "second-wind", 6, delayMs: 1000) with { StartHp = 10 };
        var burner = Dummy(At(3, 6)) with
        {
            Skills = new[]
            {
                Big(Affects.Enemies, 0, new OverTimeEffect(
                    OverTimeKind.Damage, StatusId.Burn, AtkType.P, new ScaledValue(100, 0), 8000)),
            },
        };

        var events = Run(hero, burner);

        Assert.Contains(events.OfType<StatusExpireEvent>(), s => s.T == 1000 && s.Status == StatusId.Burn);
    }

    [Fact]
    public void Second_Wind_2_keeps_healing()
    {
        var events = Run(Hero(ClassId.Fighter, "second-wind", 11, 0) with { StartHp = 10 }, Dummy(Front()));

        var later = events.OfType<HealEvent>().Where(h => h.SourceId == "second-wind" && h.T is > 0 and <= 6000);
        Assert.Equal(6, later.Count());
    }

    [Fact]
    public void Second_Wind_2_or_heals_half_again_as_much()
    {
        var hero = Hero(ClassId.Fighter, "second-wind", 11, 1) with { StartHp = 10 };

        var heal = Run(hero, Dummy(Front())).OfType<HealEvent>().First();

        Assert.Equal(hero.Stats.MaxHp * 3750 / 10000, heal.Amount);
    }

    [Fact]
    public void Second_Wind_3_heals_neighbors_half()
    {
        var hero = Hero(ClassId.Fighter, "second-wind", 16, 1) with { StartHp = 10 };
        var friend = Player(At(2, 3), Stats(hp: 100_000, atk: 1)) with { StartHp = 10 };

        var heals = Run(hero, friend, Dummy(Front())).OfType<HealEvent>().Where(h => h.T == 0).ToList();

        Assert.Equal(new[] { 1, 2 }, heals.Select(h => h.TargetId));
        Assert.Equal(heals[0].Amount / 2, heals[1].Amount);
    }

    [Fact]
    public void Burning_Hands_1_burns()
    {
        var events = Run(Hero(ClassId.Sorcerer, "burning-hands", 6), Dummy(Front()));

        Assert.Contains(events.OfType<StatusApplyEvent>(), s => s.Status == StatusId.Burn && s.T == 0);
        Assert.Equal(10, Assert.Single(Hits(events, "burning-hands", 1000)).Amount);
    }

    [Fact]
    public void Burning_Hands_2_reaches_three_cells()
    {
        var events = Run(Hero(ClassId.Sorcerer, "burning-hands", 11, 0), Dummy(Front()), Dummy(Front(3)));

        Assert.Equal(2, Hits(events, "burning-hands").Count);
    }

    [Fact]
    public void Burning_Hands_2_or_burns_one_target_twice_as_hard()
    {
        var events = Run(
            Hero(ClassId.Sorcerer, "burning-hands", 11, 1), Dummy(Front()), Dummy(At(3, 3).Neighbor(0)));

        Assert.Equal(910, Assert.Single(Hits(events, "burning-hands")).Amount);
    }

    [Theory]
    [InlineData(15, false)]
    [InlineData(16, true)]
    public void Burning_Hands_3_explodes_the_dead(int level, bool explodes)
    {
        // Survives the cast (at most 630) and falls to a burn beat.
        var direct = Hits(Run(Hero(ClassId.Sorcerer, "burning-hands", level), Dummy(Front())), "burning-hands");
        var weak = Dummy(Front(), hp: direct[0].Amount + 5);

        var events = Run(Hero(ClassId.Sorcerer, "burning-hands", level), weak, Dummy(Front().Neighbor(1)));

        var death = events.OfType<DeathEvent>().First(d => d.UnitId == 2);
        Assert.Equal(explodes, Hits(events, "burning-hands", death.T).Any(h => h.TargetId == 3 && h.Amount == 100));
    }

    [Theory]
    [InlineData(5, true)]
    [InlineData(6, false)]
    public void Magic_Missile_1_goes_through_shields(int level, bool absorbed)
    {
        var shielded = Dummy(Front(2)) with
        {
            Skills = new[] { Big(Affects.Self, 0, new ShieldEffect(null, Flat, 10_000)) },
        };

        var hits = Hits(
            Run(Hero(ClassId.Sorcerer, "magic-missile", level, delayMs: 1000), shielded), "magic-missile", 1000);

        Assert.All(hits, h => Assert.Equal(absorbed, h.Absorbed > 0));
    }

    [Fact]
    public void Magic_Missile_2_hits_harder()
    {
        var hits = Hits(Run(Hero(ClassId.Sorcerer, "magic-missile", 11, 0), Dummy(Front(2))), "magic-missile");

        Assert.Equal(Enumerable.Repeat(58, 13), hits.Select(h => h.Amount)); // 45% x 1.3
    }

    [Fact]
    public void Magic_Missile_2_or_spreads_over_everyone_in_range()
    {
        var events = Run(Hero(ClassId.Sorcerer, "magic-missile", 11, 1), Dummy(Front(2)), Dummy(Front(3)));

        Assert.Equal(
            new[] { (2, 7), (3, 6) },
            Hits(events, "magic-missile").GroupBy(h => h.TargetId).Select(g => (g.Key, g.Count())));
    }

    [Theory]
    [InlineData(15, 1)]
    [InlineData(16, 2)]
    public void Magic_Missile_3_counts_twice_for_metamagic(int level, int value)
    {
        var events = Run(Hero(ClassId.Sorcerer, "magic-missile", level), Dummy(Front(2)));

        Assert.Equal(value, events.OfType<GaugeChangeEvent>().First().Value);
    }

    [Theory]
    [InlineData(5, 78)] // 60 x 1.3
    [InlineData(6, 108)] // 60 x 1.8
    public void Sleep_1_makes_the_waking_hit_stronger(int level, int amount)
    {
        var events = Run(Hero(ClassId.Sorcerer, "sleep", level), Dummy(Front()));

        Assert.Equal(amount, events.OfType<DamageEvent>().First(d => d.UnitId == 1).Amount);
    }

    [Fact]
    public void Sleep_2_covers_a_ring()
    {
        var events = Run(
            Hero(ClassId.Sorcerer, "sleep", 11, 0), Dummy(Front(2)), Dummy(Front(2).Neighbor(0)));

        Assert.Equal(2, events.OfType<StatusApplyEvent>().Count(s => s.T == 0 && s.Status == StatusId.Sleep));
    }

    [Fact]
    public void Sleep_2_or_lasts_longer()
    {
        var events = Run(Hero(ClassId.Sorcerer, "sleep", 11, 1), Dummy(Front()));

        Assert.Equal(4500, events.OfType<StatusApplyEvent>().First().DurationMs);
    }

    [Fact]
    public void Sleep_3_drains_without_waking()
    {
        var hero = Hero(ClassId.Sorcerer, "sleep", 16, 1);
        hero = hero with { Stats = hero.Stats with { AttackRange = 0 } };

        var events = Run(hero, Dummy(Front(2)));

        Assert.Equal(1500, Assert.Single(Hits(events, "sleep", 1000)).Amount);
        Assert.DoesNotContain(events.OfType<StatusExpireEvent>(), s => s.T <= 1000);
    }

    [Theory]
    [InlineData(5, false)]
    [InlineData(6, true)]
    public void Shield_1_returns_mp_when_broken(int level, bool returns)
    {
        var hero = Hero(ClassId.Sorcerer, "shield", level);

        var events = Run(hero, Dummy(Front(), atk: 400)).ToList();

        var broke = events.FindIndex(e => e is ShieldBreakEvent { Expired: false });
        var mp = events.Take(broke).OfType<MpChangeEvent>().Last().Mp;
        Assert.Equal(returns, events[broke + 1] is MpChangeEvent gained && gained.Mp == mp + 4);
    }

    [Fact]
    public void Shield_2_is_half_again_as_strong()
    {
        var events = Run(Hero(ClassId.Sorcerer, "shield", 11, 0), Dummy(Front()));

        Assert.Equal(270, events.OfType<ShieldGainEvent>().First().Amount); // (8000 + 10 x 1000) x 1.5
    }

    [Fact]
    public void Shield_2_or_explodes_when_broken()
    {
        var events = Run(Hero(ClassId.Sorcerer, "shield", 11, 1), Dummy(Front(), atk: 400));

        Assert.Equal(100, events.OfType<DamageEvent>().First(d => d.SourceId == "shield").Amount);
    }

    [Theory]
    [InlineData(15, false)]
    [InlineData(16, true)]
    public void Shield_3_is_cast_ahead_of_a_big_hit(int level, bool casts)
    {
        // Too far for the usual "enemy within 3" condition.
        var far = Dummy(At(3, 7)) with
        {
            Skills = new[] { Big(Affects.Enemies, 2000, new DamageEffect(AtkType.P, Flat, 1, 0, false, null, false)) },
        };
        var hero = Hero(ClassId.Sorcerer, "shield", level);
        hero = hero with { Stats = hero.Stats with { AttackRange = 0 } };

        var events = Run(hero, far);

        Assert.Equal(casts, events.OfType<ShieldGainEvent>().Any(s => s.T == 100));
    }
}
