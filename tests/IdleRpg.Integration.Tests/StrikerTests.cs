using IdleRpg.Core;
using IdleRpg.Data;
using static IdleRpg.Tests.BattleSetup;
using static IdleRpg.Tests.TierSetup;

namespace IdleRpg.Tests;

/// <summary>Task 47: the companion that fights (docs/character/04).</summary>
public class StrikerTests
{
    private static readonly UnitFactory Factory = new(
        Game.Skills, Game.ClassStats, Game.ClassTiers, Game.Combat,
        new BaseStatCalculator(Game.ClassStats), Game.Companions);

    private static CharacterBuild Build(CompanionChoice? companion) =>
        new("owner", new[] { ClassId.Fighter }, Array.Empty<SkillLevel>(), Array.Empty<LoadoutEntry>())
        {
            Companion = companion,
        };

    private static UnitSpec Owner(int hp = 1000) =>
        TierSetup.Hero(ClassId.Fighter, 1) with
        {
            Gauges = Array.Empty<EquippedGauge>(),
            Stats = TierSetup.Hero(ClassId.Fighter, 1).Stats with { MaxHp = hp, CritChanceBp = 0 },
        };

    // Shares of its own, so that tuning the data does not change who dies when in these tests.
    private static UnitSpec Striker(HexCell at, params string[] skills)
    {
        var pet = Factory.CreateParty(Build(new CompanionChoice("striker", skills)), At(3, 3))[1];
        return pet with { StartCell = at, Companion = pet.Companion! with { AtkBp = 3000, HpBp = 3500 } };
    }

    private static HexCell Between =>
        Enumerable.Range(0, HexCell.DirectionCount).Select(At(3, 3).Neighbor).First(c => c.DistanceTo(Front()) == 1);

    private static List<DamageEvent> Hits(IReadOnlyList<BattleEvent> events, string source) =>
        events.OfType<DamageEvent>().Where(d => d.UnitId == 2 && d.SourceId == source).ToList();

    private static int Param(string skill, string name) => int.Parse(
        ((CustomEffect)Game.Companions.Types.Single(t => t.Id == "striker").Skills.Single(s => s.Id == skill)
            .Effects.OfType<CustomEffect>().Single()).Params[name]);

    [Fact]
    public void Gnaw_grows_on_the_same_enemy_up_to_its_limit()
    {
        var events = Fight(Owner(), Striker(Between, "gnaw"), Dummy(Front()));

        var bites = Hits(events, "gnaw").Where(h => !h.Crit).Select(h => h.Amount).ToList();
        var all = Hits(events, "gnaw");
        Assert.True(all.Count > Param("gnaw", "maxStacks") + 1);
        var first = bites.Min();
        var top = bites.Max();
        var expected = (double)(Param("gnaw", "bp") + (Param("gnaw", "stepBp") * Param("gnaw", "maxStacks")))
            / Param("gnaw", "bp");
        Assert.InRange((double)top / first, expected * 0.95, expected * 1.05);
    }

    [Fact]
    public void Gnaw_starts_again_on_a_new_enemy()
    {
        // The first falls after a few bites; the second is bitten from the bottom of the stack.
        var weak = Dummy(Front()) with { Stats = Dummy(Front()).Stats with { MaxHp = 600 } };
        var other = Dummy(Front(2));

        var events = Fight(Owner(), Striker(Between, "gnaw"), weak, other);

        var onFirst = Hits(events, "gnaw").Where(h => h.TargetId == 3 && !h.Crit).ToList();
        var onSecond = Hits(events, "gnaw").Where(h => h.TargetId == 4 && !h.Crit).ToList();
        Assert.NotEmpty(onSecond);
        Assert.True(onSecond[0].Amount <= onFirst.Max(h => h.Amount));
        Assert.True(onSecond[0].Amount < onSecond.Max(h => h.Amount));
    }

    [Fact]
    public void Rend_adds_to_the_owners_damage_and_nobody_elses()
    {
        var quiet = Fight(Owner(), Striker(Between), Dummy(Front()));
        var rent = Fight(Owner(), Striker(Between, "rend-armor"), Dummy(Front()));
        var cast = rent.OfType<CastEvent>().First(c => c.SkillId == "rend-armor").T;
        var until = cast + Param("rend-armor", "durationMs");

        int Basic(IReadOnlyList<BattleEvent> events, int unit) => events.OfType<DamageEvent>()
            .First(d => d.UnitId == unit && d.SourceId == "basic" && d.T > cast && d.T < until && !d.Crit).Amount;

        var owners = quiet.OfType<DamageEvent>().First(d => d.UnitId == 1 && !d.Crit).Amount;
        var pets = quiet.OfType<DamageEvent>().First(d => d.UnitId == 2 && !d.Crit).Amount;
        Assert.InRange(Basic(rent, 1), (owners * (10000 + Param("rend-armor", "bp")) / 10000) - 1,
            (owners * (10000 + Param("rend-armor", "bp")) / 10000) + 1);
        Assert.Equal(pets, Basic(rent, 2));
    }

    [Fact]
    public void A_hunt_that_kills_comes_round_sooner_but_never_at_once()
    {
        var prey = Enumerable.Range(0, 6)
            .Select(i => Dummy(At(i, 5)) with { Stats = Dummy(At(i, 5)).Stats with { MaxHp = 1 } })
            .ToArray();

        var events = Fight(new[] { Owner(), Striker(Between, "hunt-prey") }.Concat(prey).ToArray());

        var casts = events.OfType<CastEvent>().Where(c => c.SkillId == "hunt-prey").Select(c => c.T).ToList();
        Assert.True(casts.Count >= 2, $"{casts.Count} hunts");
        var least = Param("hunt-prey", "killCooldownMs");
        Assert.All(casts.Zip(casts.Skip(1), (a, b) => b - a), gap => Assert.True(gap >= least, $"{gap} ms"));
    }

    [Theory]
    [InlineData(500, 100, AtkType.P)]
    [InlineData(100, 500, AtkType.M)]
    public void It_strikes_with_the_owners_better_attack(int physical, int magical, AtkType expected)
    {
        var owner = Owner() with { Stats = Owner().Stats with { PAtk = physical, MAtk = magical } };

        var events = Fight(owner, Striker(Between), Dummy(Front()));

        Assert.Equal(expected, events.OfType<DamageEvent>().First(d => d.UnitId == 2).AtkType);
    }

    [Fact]
    public void Its_damage_bonuses_are_added_together_before_they_multiply()
    {
        var rally = Stand(
            "rally", ClassId.Cleric, category: SkillCategory.Buff, affects: Affects.Allies,
            effects: new ModifierEffect("damageDealtBp", new ScaledValue(5000, 0), 60_000, Affects.Allies, null));
        rally = rally with
        {
            Targeting = rally.Targeting! with { Shape = new ShapeDef(ShapeType.Circle, Radius: 4), Range = 2 },
        };

        // Shepherd comes with a Cleric of the third tier.
        int First(ClassId classId, params SkillDef[] skills)
        {
            var owner = TierSetup.Hero(classId, 3, skills: skills);
            var pet = Striker(Between);
            var events = Fight(owner, pet, Dummy(Front()));
            return events.OfType<DamageEvent>().First(d => d.UnitId == 2 && !d.Crit && d.T > 1500).Amount;
        }

        var plain = First(ClassId.Fighter);
        var shepherd = First(ClassId.Cleric);
        var both = First(ClassId.Cleric, rally);
        var ally = shepherd * 10000 / plain - 10000;

        Assert.True(ally > 0);
        // Added: 1 + rally + shepherd. Multiplied would be (1 + rally) x (1 + shepherd).
        Assert.InRange(both, (plain * (15000 + ally) / 10000) - 2, (plain * (15000 + ally) / 10000) + 2);
    }

    [Fact]
    public void It_goes_for_its_owners_target()
    {
        // The owner is beside the far enemy only; the near one is nearer the companion.
        var events = Fight(Owner(), Striker(At(1, 1)), Dummy(Front()), Dummy(At(0, 4)));

        Assert.Equal(3, events.OfType<BasicAttackEvent>().First(a => a.UnitId == 2).TargetId);
    }

    [Fact]
    public void Its_damage_fills_no_gauge_of_its_owner()
    {
        // The owner never gets anywhere near: all the fighting is the companion's.
        var owner = TierSetup.Hero(ClassId.Fighter, 1, at: At(0, 0));
        owner = owner with { Stats = owner.Stats with { MoveMsPerHex = 1_000_000 } };
        var enemy = Dummy(At(6, 7));

        var events = Fight(owner, Striker(At(5, 5)), enemy);

        Assert.Contains(events.OfType<DamageEvent>(), d => d.UnitId == 2);
        Assert.DoesNotContain(events.OfType<DamageEvent>(), d => d.UnitId == 1);
        Assert.NotEmpty(owner.Gauges);
        Assert.DoesNotContain(events.OfType<GaugeChangeEvent>(), g => g.Value > 0);
    }

    [Fact]
    public void Its_numbers_are_a_share_of_the_owners()
    {
        var def = Game.Companions.Types.Single(t => t.Id == "striker");
        var pet = Factory.CreateParty(Build(new CompanionChoice("striker", Array.Empty<string>())), At(3, 3))[1];

        var events = Fight(Owner(), pet with { StartCell = Between }, Dummy(Front()));

        var spawn = events.OfType<SpawnEvent>().Single(s => s.UnitId == 2);
        Assert.Equal((def.HpBp / 10, def.HpBp / 10), (spawn.Hp, spawn.MaxHp));
    }
}
