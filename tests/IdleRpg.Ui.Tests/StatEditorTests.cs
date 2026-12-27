using System.Text.Json;
using IdleRpg.Core;
using IdleRpg.Data;
using IdleRpg.Web;
using static IdleRpg.Tests.TierSetup;

namespace IdleRpg.Tests;

/// <summary>Task 22: what the editor shows about character level and stats.</summary>
public class StatEditorTests
{
    private static readonly BuildAdvisor Advisor = new(Game);

    private static CharacterBuild Fighter(int level, StatAllocation stats) =>
        new("mine", new[] { ClassId.Fighter }, Array.Empty<SkillLevel>(), Array.Empty<LoadoutEntry>())
        {
            SpentPoints = Array.Empty<SpentPoint>(), CharacterLevel = level, Stats = stats,
        };

    [Fact]
    public void Points_left_prices_and_before_and_after_are_reported()
    {
        var report = Advisor.Check(Fighter(30, new StatAllocation(Str: 20, Vit: 10))).Stats;

        Assert.Equal((30, 60, 30), (report.CharacterLevel, report.Budget, report.Spent));
        var str = report.Lines.Single(l => l.Id == StatId.Str);
        Assert.Equal((20, 2, null), (str.Value, str.NextCost, str.Blocked));
        Assert.True(report.Final!.PAtk > report.Plain!.PAtk);
        Assert.True(report.Final.MaxHp > report.Plain.MaxHp);
    }

    [Fact]
    public void A_point_the_level_cannot_pay_for_is_blocked()
    {
        var report = Advisor.Check(Fighter(1, new StatAllocation(Str: 2))).Stats;

        Assert.All(report.Lines, l => Assert.NotNull(l.Blocked));
    }

    [Fact]
    public void Too_many_stats_are_the_validators_error()
    {
        var report = Advisor.Check(Fighter(1, new StatAllocation(Str: 3)));

        Assert.Contains(report.Errors, e => e.Code == BuildErrorCodes.StatPointsExceeded);
    }

    [Fact]
    public void A_build_with_stats_can_fight()
    {
        var build = Fighter(100, new StatAllocation(Str: 80));
        var json = JsonDocument.Parse(BuildJson.Write(build)).RootElement.Clone();

        var response = new BattleService(Game, Array.Empty<NamedBuild>())
            .Run(new BattleRequest(null, 1, "squad", 1, json), out var problem);

        Assert.Null(problem);
        Assert.NotNull(response);
    }
}
