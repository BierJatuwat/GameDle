using IdleRpg.Core;
using IdleRpg.Data;
using static IdleRpg.Tests.BattleSetup;

namespace IdleRpg.Tests;

public class StarterKitTests
{
    private static readonly GameData Data = GameData.Load(TestPaths.Data);

    private static readonly CombatConfig Exact = Config with
    {
        VarianceMinBp = 10000, VarianceMaxBp = 10000, HitMaxBp = 10000,
    };

    private static readonly UnitFactory Factory = new(
        Data.Skills, Data.ClassStats, Data.ClassTiers, Data.Combat, new BaseStatCalculator(Data.ClassStats));

    private static CharacterBuild Build(ClassId classId, params (string Id, int Level)[] skills) =>
        new(
            "hero", new[] { classId },
            skills.Select(s => new SkillLevel(s.Id, s.Level)).ToList(),
            skills.Where(s => Data.Skills.Single(d => d.Id == s.Id).Kind == SkillKind.Active)
                .Select(s => new LoadoutEntry(s.Id)).ToList());

    // Never misses and never crits, so numbers are exact.
    private static UnitSpec Hero(CharacterBuild build, int? pAtk = null)
    {
        var spec = Factory.Create(build, At(3, 3));
        return spec with
        {
            Stats = spec.Stats with
            {
                AccuracyBp = 10000, CritChanceBp = 0, PAtk = pAtk ?? spec.Stats.PAtk,
            },
        };
    }

    private static UnitSpec Dummy(HexCell cell) =>
        Enemy(cell, Stats(hp: 100000, atk: 1, range: 20, intervalMs: 1_000_000));

    private static BattleResult Run(params UnitSpec[] units) =>
        BattleEngine.Run(Input(units) with { Config = Exact });

    [Fact]
    public void Fighter_spends_momentum_on_the_fourth_hit_and_the_free_attack_does_not_count()
    {
        var result = Run(Hero(Build(ClassId.Fighter)), Dummy(At(3, 4)));

        var basics = result.Events.OfType<DamageEvent>().Where(d => d.SourceId == "basic" && d.UnitId == 1).ToList();
        var untilFourth = result.Events.TakeWhile(e => e.T <= basics[3].T).ToList();
        Assert.Single(untilFourth.OfType<GaugeUseEvent>());
        var free = Assert.Single(untilFourth.OfType<DamageEvent>(), d => d.SourceId == "freeAttack");
        Assert.Equal(basics[3].T, free.T);
        Assert.Equal(18, free.Amount); // 30% of 60 P.atk
        Assert.Equal(
            new[] { 1, 2, 3, 4, 0 }, untilFourth.OfType<GaugeChangeEvent>().Select(g => g.Value));
        var next = result.Events.OfType<GaugeChangeEvent>().First(g => g.T > basics[3].T);
        Assert.Equal((basics[4].T, 1), (next.T, next.Value));
    }

    [Fact]
    public void Cleave_hitting_three_targets_counts_one_momentum()
    {
        var at = At(3, 3);
        var result = Run(
            Hero(Build(ClassId.Fighter, ("cleave", 1))),
            Dummy(at.Neighbor(0)), Dummy(at.Neighbor(1)), Dummy(at.Neighbor(2)));

        Assert.Equal(3, result.Events.OfType<DamageEvent>().Count(d => d.T == 0 && d.SourceId == "cleave"));
        var change = Assert.Single(result.Events.OfType<GaugeChangeEvent>(), g => g.T == 0);
        Assert.Equal(1, change.Value);
    }

    [Fact]
    public void Every_hit_of_a_multi_hit_skill_counts_and_can_fill_the_gauge_twice()
    {
        var flurry = new SkillDef(
            "flurry", "flurry", SkillKind.Active, Array.Empty<SkillClassDef>(), 20,
            SkillCategory.SingleDamage, NoteType.Attack, new[] { SkillTag.Physical }, 60000, 0, 0, false,
            new TargetingDef(1, new ShapeDef(ShapeType.Single), Affects.Enemies, false),
            new EffectDef[] { new DamageEffect(AtkType.P, new ScaledValue(1000, 0), 8, 0, false, null, false) });
        var hero = Hero(Build(ClassId.Fighter)) with { Skills = new[] { new EquippedSkill(flurry, 1) } };

        var result = Run(hero, Dummy(At(3, 4)));

        Assert.Equal(2, result.Events.OfType<GaugeUseEvent>().Count(g => g.T == 0));
    }

    [Fact]
    public void Fifth_spell_is_empowered_by_12_percent_and_does_not_start_the_next_count()
    {
        var result = Run(Hero(Build(ClassId.Sorcerer, ("magic-missile", 1))), Dummy(At(3, 6)));

        var casts = result.Events.OfType<CastEvent>().Where(c => c.SkillId == "magic-missile").Take(6).ToList();
        int[] Missiles(CastEvent cast) => result.Events.OfType<DamageEvent>()
            .Where(d => d.T == cast.T && d.SourceId == "magic-missile").Select(d => d.Amount).ToArray();
        Assert.All(casts.Take(4), c => Assert.Equal(new[] { 27, 27, 27 }, Missiles(c)));
        Assert.Equal(new[] { 30, 30, 30 }, Missiles(casts[4]));
        Assert.Equal(new[] { 27, 27, 27 }, Missiles(casts[5]));

        var use = Assert.Single(result.Events.OfType<GaugeUseEvent>(), g => g.T <= casts[5].T);
        Assert.Equal((casts[4].T, "empowered"), (use.T, use.UseId));
        var values = result.Events.OfType<GaugeChangeEvent>().Where(g => g.T <= casts[5].T).Select(g => g.Value);
        Assert.Equal(new[] { 1, 2, 3, 4, 0, 1 }, values);
    }

    [Fact]
    public void Weapon_training_level_5_adds_10_percent_P_attack()
    {
        var plain = Run(Hero(Build(ClassId.Fighter), pAtk: 100), Dummy(At(3, 4)));
        var trained = Run(Hero(Build(ClassId.Fighter, ("weapon-training", 5)), pAtk: 100), Dummy(At(3, 4)));

        int FirstBasic(BattleResult r) =>
            r.Events.OfType<DamageEvent>().First(d => d.SourceId == "basic" && d.UnitId == 1).Amount;
        Assert.Equal(60, FirstBasic(plain));
        Assert.Equal(66, FirstBasic(trained));
    }

    [Fact]
    public void Other_passives_apply_from_data()
    {
        var fighter = Run(Factory.Create(Build(ClassId.Fighter, ("heavy-armor", 5)), At(3, 3)), Dummy(At(3, 4)));
        var sorcerer = Run(
            Factory.Create(
                Build(ClassId.Sorcerer, ("font-of-magic", 5), ("elemental-affinity", 5)) with
                {
                    Element = SkillTag.Fire,
                },
                At(3, 3)),
            Dummy(At(3, 6)));

        Assert.Contains(
            fighter.Events.OfType<ModifierApplyEvent>(), m => m.Stat == "damageTakenBp" && m.ValueBp == -1000);
        Assert.Contains(sorcerer.Events.OfType<ModifierApplyEvent>(), m => m.Stat == "maxMpBp" && m.ValueBp == 2000);
        Assert.Contains(
            sorcerer.Events.OfType<ModifierApplyEvent>(),
            m => m.SourceId == "elemental-affinity" && m.ValueBp == 1500);
    }

    [Fact]
    public void Stats_come_from_the_first_class_then_each_later_level()
    {
        var stats = new BaseStatCalculator(Data.ClassStats)
            .Calculate(new[] { ClassId.Fighter, ClassId.Fighter, ClassId.Sorcerer });

        Assert.Equal((900 + 90 + 55, 60 + 5 + 10, 60 + 6 + 1, 20 + 1 + 6), (stats.MaxHp, stats.MaxMp, stats.PAtk, stats.MAtk));
        Assert.Equal((1, 30), (stats.AttackRange, stats.Armor));
    }

    [Fact]
    public void Factory_rejects_builds_the_rules_do_not_allow()
    {
        Assert.Throws<ArgumentException>(() => Hero(Build(ClassId.Sorcerer, ("elemental-affinity", 1))));
        Assert.Throws<ArgumentException>(() => Hero(Build(ClassId.Fighter, ("magic-missile", 1))));
        Assert.Throws<ArgumentException>(() => Hero(Build(ClassId.Fighter, ("cleave", 21))));
        Assert.Throws<ArgumentException>(
            () => Hero(Build(ClassId.Fighter) with { Loadout = new[] { new LoadoutEntry("cleave") } }));
        Assert.Throws<ArgumentException>(
            () => Hero(Build(ClassId.Fighter) with { GaugeUses = new[] { new GaugeUseChoice("empowered") } }));
    }

    private sealed class Marker : IGaugeUseHandler
    {
        public bool CanUse(GaugeContext context) => true;

        public void Apply(GaugeContext context, int valueBp)
        {
        }
    }

    [Theory]
    [InlineData(5000, "freeAttack")]
    [InlineData(20000, "extra")]
    public void A_use_whose_condition_holds_is_picked_over_the_base_mechanic(int selfHpBelowBp, string expected)
    {
        var momentum = Data.ClassTiers.Gauges.Single(g => g.Id == "momentum");
        var extended = momentum with
        {
            Uses = momentum.Uses.Append(new GaugeUseDef("extra", 1, false, "marker", new[] { 1, 1, 1, 1, 1 }))
                .ToList(),
        };
        var condition = new SkillConditions { SelfHpBelowBp = selfHpBelowBp };
        var hero = Hero(Build(ClassId.Fighter)) with
        {
            Gauges = new[]
            {
                new EquippedGauge(
                    extended, 1, new[] { new GaugeUseChoice("freeAttack"), new GaugeUseChoice("extra", condition) }),
            },
        };
        var uses = GaugeRegistry.CreateDefault();
        uses.Register("marker", new Marker());

        var result = BattleEngine.Run(Input(new[] { hero, Dummy(At(3, 4)) }) with { Config = Exact, GaugeUses = uses });

        Assert.Equal(expected, result.Events.OfType<GaugeUseEvent>().First().UseId);
    }
}
