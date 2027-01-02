using IdleRpg.Data;
using IdleRpg.Sim;

namespace IdleRpg.Tests;

/// <summary>The boards a run ends with (task 44): measured again, with every companion, on fresh seeds.</summary>
public sealed class LeaderboardTests : IDisposable
{
    private static readonly GameData Data = GameData.Load(TestPaths.GameData);

    private static readonly SearchOptions Tiny = new(new SearchSize("test", 16, 8, 1, 1, 2, 2, 2), 1, 8)
    {
        Presets = new[] { "swarm", "single" },
        Lines = new[] { "Cleric", "Fighter+Bard" },
        MaxStage = 6,
        ScreenFights = 2,
        KeepFights = 2,
        FinalFights = 2,
    };

    private readonly string _root = Directory.CreateTempSubdirectory("boards-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private SearchResult Run(string folder, SearchOptions options) =>
        new SearchRun(TestPaths.GameData, Path.Combine(_root, folder)).Execute(options);

    private static string Written(string folder, SearchResult result)
    {
        LeaderboardReport.Write(Data, result, folder);
        var text = File.ReadAllText(Path.Combine(folder, LeaderboardReport.ResultsFile));
        // The time taken and the threads used are of the run, not of what it found.
        return string.Join('\n', text.Split('\n').Where(l => !l.Contains("\"elapsedMs\"") && !l.Contains("\"threads\"")));
    }

    [Fact]
    public void Every_group_has_a_board_for_every_companion_and_a_champion_of_every_line()
    {
        var result = Run("all", Tiny);
        var boards = result.Boards!;
        var companions = BuildGenerator.Companions(Data.Companions);

        Assert.Equal(2 * companions.Count, boards.Boards.Count);
        Assert.Equal(4, boards.Champions.Count);
        Assert.All(boards.Boards, board =>
        {
            Assert.Equal(2, board.Entries.Count);
            Assert.Equal(new int?[] { 1, 2 }, board.Entries.Select(e => e.Rank));
            // Task 53: ranked by the score at the middle values; only a champion is measured over many.
            Assert.True(board.Entries[0].Stage >= board.Entries[1].Stage);
            Assert.All(board.Entries.Where(e => e.Rolls is not null), e => Assert.InRange(e.Rolls!.Avg, e.Rolls.Min, e.Rolls.Max));
        });
        Assert.Equal(2, boards.Cross.Count);
        Assert.NotEmpty(boards.WatchList);
    }

    // What the dashboard shows is all here, so that no page works anything out (task 45).
    [Fact]
    public void The_results_say_everything_the_dashboard_shows()
    {
        var boards = Run("dashboard", Tiny).Boards!;

        Assert.Equal(new[] { "swarm", "single" }, boards.Overall.Select(b => b.Preset));
        Assert.All(boards.Overall, board =>
        {
            Assert.Equal(Leaderboards.AnyCompanion, board.Companion);
            Assert.All(board.Entries, e => Assert.NotNull(e.Companion));
            var count = board.Entries.Count;
            var places = Enumerable.Range(1, count).Select(i => (int?)i).ToArray();
            Assert.Equal(places, board.Entries.Select(e => e.Rank));

        });

        var named = boards.Boards.SelectMany(b => b.Entries).Select(e => e.Build)
            .Concat(boards.Champions.Select(c => c.Build));
        Assert.Empty(named.Except(boards.Builds.Select(b => b.Name)));
        Assert.All(boards.Builds, card =>
        {
            Assert.Contains(card.Line, boards.Lines);
            Assert.Equal(6, card.Stats.Count);
            Assert.NotEmpty(card.Skills);
        });

        Assert.All(boards.Champions, champion =>
        {
            var profile = boards.Profiles.Single(
                p => p.Build == champion.Build && p.Companion == champion.Companion);
            Assert.Equal(new[] { "single", "swarm" }, profile.Stages.Keys.Order());
        });

        Assert.Equal(boards.Champions.Count, boards.Gains.Count);
        Assert.All(boards.Gains, g => Assert.Equal(g.With - g.Alone, g.Stages));
        Assert.Equal(WatchList.FewChoiceItems(Data, boards.Rules).Order(), boards.FewChoiceItems.Order());
    }

    [Fact]
    public void Two_result_files_are_compared_and_files_of_other_shapes_are_not()
    {
        var folder = Path.Combine(_root, "compare");
        LeaderboardReport.Write(Data, Run("compare", Tiny), folder);
        var file = Path.Combine(folder, LeaderboardReport.ResultsFile);

        var same = ResultsCompare.Of(file, file, out var problem)!;
        Assert.Null(problem);
        Assert.Empty(same.Warnings);
        Assert.All(same.Lines, l => Assert.Equal(0, l.Change));
        Assert.Empty(same.Entered);
        Assert.Empty(same.Left);

        var other = Path.Combine(_root, "other.json");
        File.WriteAllText(other, File.ReadAllText(file).Replace("\"seed\": 1,", "\"seed\": 2,"));
        Assert.Single(ResultsCompare.Of(file, other, out _)!.Warnings);

        File.WriteAllText(other, File.ReadAllText(file).Replace("\"format\": 3,", "\"format\": 1,"));
        Assert.Null(ResultsCompare.Of(other, file, out problem));
        Assert.NotNull(problem);

        File.WriteAllText(other, "not json");
        Assert.Null(ResultsCompare.Of(file, other, out problem));
        Assert.NotNull(problem);
    }

    [Fact]
    public void A_score_on_a_board_is_the_one_the_score_command_gives()
    {
        var folder = Path.Combine(_root, "check");
        var result = Run("check", Tiny);
        LeaderboardReport.Write(Data, result, folder);
        var boards = result.Boards!;
        var scorer = new BuildScorer(Data);
        var companions = BuildGenerator.Companions(Data.Companions).ToDictionary(BuildScorer.Label, c => c);
        var options = new BalanceOptions(boards.FinalFightSeed, 1, boards.Fights, 4)
        {
            MaxStage = boards.MaxStage,
        };

        foreach (var board in boards.Boards.Where((_, i) => i % 9 == 0))
        {
            var entry = board.Entries[0];
            var build = BuildJson.Read(File.ReadAllText(Path.Combine(folder, "builds", entry.Build + ".json")));
            var report = scorer.Score(
                options, build, new[] { board.Preset }, Tiny.Size.RollThrows, new[] { companions[board.Companion] });
            var measured = report.Companions.Single();

            Assert.Empty(measured.Illegal);
            var saved = measured.Variants.First(v => v.Variant == BuildScorer.Saved).Presets.Single();
            Assert.Equal((entry.Stage, entry.ClearMs), (saved.Stage, saved.ClearMs));
            if (entry.Rolls is { } spread)
            {
                var rolls = measured.Rolls.First(r => r.Preset == board.Preset);
                Assert.Equal((spread.Min, spread.Avg, spread.Max), (rolls.Min, rolls.Avg, rolls.Max));
            }
        }
    }

    [Fact]
    public void A_run_stopped_in_the_final_round_goes_on_to_the_same_boards()
    {
        var unbroken = Run("unbroken", Tiny);
        using var stop = new CancellationTokenSource();

        Assert.Throws<OperationCanceledException>(() =>
            new SearchRun(TestPaths.GameData, Path.Combine(_root, "broken")).Execute(
                Tiny, cancel: stop.Token, progress: p =>
                {
                    if (p.Step == "boards")
                    {
                        stop.Cancel();
                    }
                }));
        var resumed = Run("broken", Tiny);

        Assert.Equal(
            Written(Path.Combine(_root, "a"), unbroken), Written(Path.Combine(_root, "b"), resumed));
    }

    [Fact]
    public void A_file_named_stop_stops_a_run_and_it_goes_on_later()
    {
        var folder = Path.Combine(_root, "file");

        Assert.Throws<OperationCanceledException>(() => new SearchRun(TestPaths.GameData, folder).Execute(
            Tiny, after: _ =>
            {
                File.WriteAllText(Path.Combine(folder, SearchRun.StopFile), "");
                // The file is looked for twice a second.
                Thread.Sleep(1500);
            }));

        Assert.NotNull(Run("file", Tiny).Boards);
    }
}
