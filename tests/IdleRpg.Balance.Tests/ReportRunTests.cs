using IdleRpg.Data;
using IdleRpg.Sim;

namespace IdleRpg.Tests;

/// <summary>Running part of a report, the quick way, stopping it, and reading what it wrote (task 42).</summary>
public class ReportRunTests
{
    private static readonly GameData Data = GameData.Load(TestPaths.GameData);

    private static readonly BalanceOptions Tiny = new(Seed: 1, BuildsPerLevel: 8, Fights: 6, Threads: 4)
    {
        StudyBuilds = 1,
        MaxStage = 3,
        Levels = new[] { 5 },
    };

    private static BalanceData Run(BalanceOptions options) => new Balance(Data).Run(options);

    private static List<StudyRow> Of(BalanceData data, string study) =>
        data.Studies.Where(s => s.Study.Split('-')[0] == study).ToList();

    [Fact]
    public void Only_the_named_studies_and_what_they_need_are_run()
    {
        var data = Run(Tiny with { Only = new[] { "hazard", "pair" } });

        // In the order of the full report, whatever order they were asked for in.
        Assert.Equal(new[] { "pair", "hazard" }, data.Only);
        Assert.NotEmpty(Of(data, "pair"));
        Assert.Equal(data.Studies.Count, Of(data, "pair").Count + Of(data, "hazard").Count);
        Assert.Empty(data.Builds);
    }

    [Fact]
    public void A_study_that_starts_from_the_sample_brings_it_along_and_finds_the_same()
    {
        var swaps = Run(Tiny with { Only = new[] { "swap" } });
        var more = Run(Tiny with { Only = new[] { "sample", "swap", "pair" }, Threads = 1 });

        Assert.Equal(8, swaps.Builds.Count);
        Assert.NotEmpty(Of(swaps, "swap"));
        Assert.Equal(Of(more, "swap"), Of(swaps, "swap"));
    }

    [Fact]
    public void A_wrong_name_lists_the_studies_there_are()
    {
        var error = Assert.Throws<ArgumentException>(() => Run(Tiny with { Only = new[] { "pairs" } }));

        Assert.Contains("'pairs'", error.Message);
        Assert.All(Balance.StudyNames, name => Assert.Contains(name, error.Message));
    }

    [Fact]
    public void A_quick_report_says_so_and_is_not_compared_with_a_thorough_one()
    {
        var only = new[] { "pair" };
        var thorough = Run(Tiny with { Only = only });
        var quick = Run(Tiny with { Only = only, Quick = true });
        var read = BalanceReport.Load(BalanceReport.Save(quick));

        Assert.True(read.Quick);
        Assert.Contains("โหมดเร็ว", BalanceReport.Markdown(quick, ""));
        Assert.DoesNotContain("โหมดเร็ว", BalanceReport.Markdown(thorough, ""));
        var error = Assert.Throws<ArgumentException>(() => BalanceReport.Compare(thorough, read));
        Assert.Contains("โหมด", error.Message);
    }

    [Fact]
    public void Reports_of_different_sizes_are_not_compared()
    {
        var data = new BalanceData(1, 10, 20, new[] { "squad" }, Array.Empty<BuildResult>(), Array.Empty<StudyRow>());

        foreach (var other in new[] { data with { BuildsPerLevel = 11 }, data with { Fights = 21 }, data with { StudyBuilds = 1 } })
        {
            Assert.Throws<ArgumentException>(() => BalanceReport.Compare(data, other));
        }
    }

    [Fact]
    public void A_study_only_one_report_holds_is_skipped_and_named()
    {
        var before = Run(Tiny with { Only = new[] { "pair" } });
        var after = Run(Tiny with { Only = new[] { "pair", "hazard" } });

        var text = BalanceReport.Compare(before, after);

        Assert.Contains("ข้ามไป: hazard", text);
    }

    [Fact]
    public void Cancelling_stops_the_run()
    {
        using var stop = new CancellationTokenSource();
        var seen = 0;

        Assert.ThrowsAny<OperationCanceledException>(() => new Balance(Data).Run(
            Tiny with { StudyBuilds = 3, Only = new[] { "pair" } },
            step =>
            {
                seen = step.Done;
                stop.Cancel();
            },
            stop.Token));
        // 45 builds were asked for; only those already started went on.
        Assert.InRange(seen, 1, 1 + Tiny.Threads);
    }

    [Fact]
    public void Progress_ends_with_everything_done()
    {
        var steps = new List<BalanceProgress>();

        new Balance(Data).Run(Tiny with { Only = new[] { "pair", "swap" } }, steps.Add);

        Assert.Equal(steps.Max(s => s.Total), steps[^1].Done);
        Assert.Equal(new[] { "pair", "swap" }, steps.Select(s => s.Finished).OfType<string>().OrderBy(s => s));
    }

    [Fact]
    public void A_file_from_before_reads_as_thorough_complete_and_of_thirty()
    {
        const string old = """
            {"Seed":1,"BuildsPerLevel":400,"Fights":20,"Presets":["squad"],"Builds":[],"Studies":[],"RandomStats":false}
            """;

        var data = BalanceReport.Load(old);

        Assert.False(data.Quick);
        Assert.Equal(30, data.StudyBuilds);
        Assert.Null(data.Only);
    }
}
