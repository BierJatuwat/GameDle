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
            Assert.True(board.Entries[0].Rolls!.Avg >= board.Entries[1].Rolls!.Avg);
            Assert.All(board.Entries, e => Assert.InRange(e.Rolls!.Avg, e.Rolls.Min, e.Rolls.Max));
        });
        Assert.Equal(2, boards.Cross.Count);
        Assert.NotEmpty(boards.WatchList);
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
            Quick = boards.Quick,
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
            var rolls = measured.Rolls.First(r => r.Preset == board.Preset);
            Assert.Equal((entry.Rolls!.Min, entry.Rolls.Avg, entry.Rolls.Max), (rolls.Min, rolls.Avg, rolls.Max));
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
