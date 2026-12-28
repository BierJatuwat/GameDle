using IdleRpg.Core;
using IdleRpg.Data;
using static IdleRpg.Tests.BattleSetup;

namespace IdleRpg.Tests;

/// <summary>Sleep and Hold Person as the game ships them.</summary>
public class SleepHoldTests
{
    private static readonly GameData Data = GameData.Load(TestPaths.GameData);

    private static UnitStats Still() => Stats(hp: 1_000_000, atk: 1, range: 20, intervalMs: 1_000_000);

    private static UnitSpec Person(HexCell cell) =>
        Enemy(cell, Still()) with { Tags = new[] { UnitTag.Humanoid } };

    // The skill as a Sorcerer equips it, made sure to take hold.
    private static EquippedSkill Sure(string id, int level, int rank = 0)
    {
        var factory = new UnitFactory(
            Data.Skills, Data.ClassStats, Data.ClassTiers, Data.Combat, new BaseStatCalculator(Data.ClassStats));
        var build = new CharacterBuild(
            "hero", Enumerable.Repeat(ClassId.Sorcerer, 10).ToArray(),
            id == "sleep"
                ? new[] { new SkillLevel("sleep", level) }
                : new[] { new SkillLevel("sleep", 3), new SkillLevel(id, level) },
            new[] { new LoadoutEntry(id) { Rank = rank } })
        {
            CharacterLevel = 100,
            AwakeChoices = id == "sleep" && rank >= 2
                ? new Dictionary<string, int> { ["sleep"] = 0 }
                : new Dictionary<string, int>(),
        };
        var skill = factory.Create(build, At(3, 3)).Skills.Single(s => s.Def.Id == id);
        var effects = skill.Def.Effects
            .Select(e => e is StatusEffect s ? s with { ChanceBp = new ScaledValue(100000, 0) } : e).ToList();
        return skill with { Def = skill.Def with { Effects = effects, CooldownMs = 600_000 } };
    }

    private static List<StatusApplyEvent> Applied(BattleResult result, StatusId status) =>
        result.Events.OfType<StatusApplyEvent>().Where(s => s.Status == status && s.T == 0).ToList();

    private static BattleResult Cast(EquippedSkill skill, params UnitSpec[] enemies) =>
        Run(enemies.Prepend(Player(At(3, 3), Still()) with { Skills = new[] { skill } }).ToArray());

    [Theory]
    [InlineData(5, 0, 1)]
    [InlineData(10, 1, 2)]
    [InlineData(15, 2, 3)]
    [InlineData(20, 3, 4)]
    public void Hold_Person_holds_one_more_at_each_rank(int level, int rank, int held)
    {
        var result = Cast(
            Sure("hold-person", level, rank),
            new[] { At(3, 4), At(2, 4), At(4, 4), At(3, 5), At(2, 5) }.Select(Person).ToArray());

        var applied = Applied(result, StatusId.Hold);
        Assert.Equal(held, applied.Count);
        Assert.All(applied, a => Assert.Equal(3500, a.DurationMs));
    }

    [Fact]
    public void Hold_Person_holds_no_one_who_is_not_a_humanoid()
    {
        var result = Cast(
            Sure("hold-person", 20, 3), Person(At(3, 4)), Enemy(At(2, 4), Still()), Person(At(4, 4)));

        Assert.Equal(new[] { 2, 4 }, Applied(result, StatusId.Hold).Select(a => a.TargetId).OrderBy(i => i));
    }

    [Theory]
    [InlineData(5, 0, 1)]
    [InlineData(15, 2, 2)]
    public void Sleep_takes_everyone_in_its_circle(int level, int rank, int radius)
    {
        var centre = At(3, 4);
        var enemies = new[] { centre, At(2, 4), At(4, 4), At(3, 5) }.Select(Person).ToArray();

        var result = Cast(Sure("sleep", level, rank), enemies);

        Assert.Equal(4, Applied(result, StatusId.Sleep).Count);
        var cast = result.Events.OfType<CastEvent>().First(c => c.SkillId == "sleep");
        Assert.Equal(radius == 1 ? 7 : 19, HexShapes.Circle(new Board(7, 8), centre, radius).Count);
        Assert.True(cast.Cells.Count <= HexShapes.Circle(new Board(7, 8), centre, radius).Count);
    }

    [Fact]
    public void Only_the_sleeper_that_is_hit_wakes()
    {
        var sleep = Sure("sleep", 1);
        var hero = Player(At(3, 3), Stats(hp: 1_000_000, atk: 1, range: 20, accuracyBp: 100000))
            with { Skills = new[] { sleep } };
        var result = Run(new[] { At(3, 4), At(2, 4), At(4, 4) }.Select(Person).Prepend(hero).ToArray());

        var asleep = Applied(result, StatusId.Sleep).Select(a => a.TargetId).ToList();
        Assert.Equal(3, asleep.Count);
        var struck = result.Events.OfType<BasicAttackEvent>().First(a => a.UnitId == 1);
        var woken = result.Events.OfType<StatusExpireEvent>()
            .Where(e => e.Status == StatusId.Sleep && e.T < 3000).Select(e => e.UnitId).Distinct();
        Assert.Equal(new[] { struck.TargetId }, woken);
    }
}
