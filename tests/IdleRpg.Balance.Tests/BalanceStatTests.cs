using IdleRpg.Core;
using IdleRpg.Data;
using IdleRpg.Sim;

namespace IdleRpg.Tests;

/// <summary>Task 22: random builds with stats, and the study of one stat at a time.</summary>
public class BalanceStatTests
{
    private static readonly GameData Data = GameData.Load(TestPaths.Data);

    private static readonly BalanceOptions Options = new(Seed: 3, BuildsPerLevel: 100, Fights: 1, Threads: 1);

    [Fact]
    public void Stats_leave_the_picks_of_a_random_build_alone_and_stay_legal()
    {
        var plain = new Balance(Data).Sample(Options);
        var statted = new Balance(Data).Sample(Options with { RandomStats = true });
        var validator = new BuildValidator(Data.Skills, Data.ClassTiers, Data.Combat, Data.Companions, Data.Stats);

        Assert.All(plain, p => Assert.Equal(StatAllocation.None, p.Build.Stats));
        Assert.All(statted, s => Assert.Empty(validator.Validate(s.Build)));
        foreach (var (without, with) in plain.Zip(statted))
        {
            Assert.Equal(without.Build.ClassLevels, with.Build.ClassLevels);
            Assert.Equal(without.Build.SpentPoints, with.Build.SpentPoints);
            Assert.Equal(without.Build.Loadout, with.Build.Loadout);
            Assert.Equal(Options.CharacterLevels[with.Level], with.Build.CharacterLevel);
            Assert.InRange(Enum.GetValues<StatId>().Count(id => with.Build.Stats.Of(id) > 0), 1, 3);
        }
    }

    [Fact]
    public void One_stat_takes_every_point_it_can()
    {
        var build = new Balance(Data).Sample(Options)[0].Build;

        var statted = new BuildGenerator(Data).WithStats(build, 80, new[] { StatId.Str });

        Assert.Equal(new StatAllocation(Str: 70), statted.Stats);
    }

    [Fact]
    public void The_stat_study_covers_every_class_and_stat()
    {
        var options = Options with { Fights = 2, StudyBuilds = 2 };
        var rows = new Balance(Data).StatEffects(options).ToList();
        var data = new BalanceData(
            options.Seed, options.BuildsPerLevel, options.Fights, new[] { "squad" },
            Array.Empty<BuildResult>(), rows);

        foreach (var level in new[] { "stat-L5", "stat-L10" })
        {
            Assert.Equal(35, data.Studies.Count(s => s.Study == level));
        }

        Assert.Contains("## ผลของ stat", BalanceReport.Markdown(data, ""));
    }
}
