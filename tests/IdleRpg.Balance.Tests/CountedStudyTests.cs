using IdleRpg.Core;
using IdleRpg.Data;
using IdleRpg.Sim;

namespace IdleRpg.Tests;

public class CountedStudyTests
{
    private static readonly GameData Data = GameData.Load(TestPaths.GameData);

    [Trait("Category", "Balance")]
    [Fact]
    public void The_counted_presets_are_measured_apart_from_the_score()
    {
        var options = new BalanceOptions(1, 1, 2, 4) { StudyBuilds = 1, MaxStage = 3 };

        var rows = new Balance(Data).CountedStudies(options).ToList();

        // Five classes on squad and the six counted presets, at both levels.
        Assert.Equal(5 * 7, rows.Count(r => r.Study == "counted-L10"));
        Assert.Equal(5 * 7, rows.Count(r => r.Study == "counted-L5"));
        // No stat and each of the six, for every class on every counted preset.
        Assert.Equal(5 * 6 * 7, rows.Count(r => r.Study == "countedStat-L10"));
        foreach (var skill in Balance.ControlSkills)
        {
            foreach (var mode in new[] { "with", "swapped", "removed" })
            {
                Assert.Contains(rows, r => r.Study == "control" && r.Group == $"{skill}:shieldwall:{mode}");
            }
        }
    }
}
