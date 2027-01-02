using IdleRpg.Core;
using IdleRpg.Data;
using IdleRpg.Sim;

namespace IdleRpg.Tests;

/// <summary>Builds tried across enemy groups, and what the list of things worth a look catches (task 47).</summary>
public sealed class SharingAndWarningTests : IDisposable
{
    private static readonly GameData Data = GameData.Load(TestPaths.GameData);

    private static readonly SearchOptions Tiny = new(new SearchSize("test", 40, 12, 1, 2, 9, 2, 2), 1, 8)
    {
        Presets = new[] { "swarm", "single" },
        Lines = new[] { "Fighter", "Bard" },
        MaxStage = 6,
        ScreenFights = 2,
        KeepFights = 2,
        FinalFights = 2,
        ShareEvery = 1,
    };

    private readonly string _root = Directory.CreateTempSubdirectory("sharing-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private SearchResult Run(string folder, SearchOptions options) =>
        new SearchRun(TestPaths.GameData, Path.Combine(_root, folder)).Execute(options);

    private static string Told(SearchResult result) => System.Text.Json.JsonSerializer.Serialize(
        result.Searches.Select(SearchCheckpoint.Save));

    [Fact]
    public void A_search_is_given_the_best_build_of_every_other_group()
    {
        var states = Run("arrivals", Tiny).Searches;
        var state = states.First(s => s.Preset == "swarm" && s.Companion == "guardian");
        var other = states.First(s => s.Preset == "single" && s.Companion == "guardian");
        var every4 = Tiny with { ShareEvery = 4 };
        SearchState At(int generation)
        {
            var at = new SearchState(state.Preset, state.Companion, state.Index, state.Level) { Generation = generation };
            return at;
        }

        var best = Score.Rank(other.Kept.Values.Select(k => k[0]), f => f.Score, f => f.Build.Name)[0].Build;
        Assert.Equal(best.Name, Assert.Single(BuildSearch.Arrivals(every4, At(4), states)).Name);
        Assert.Empty(BuildSearch.Arrivals(every4, At(3), states));
        Assert.Empty(BuildSearch.Arrivals(every4, At(0), states));
        Assert.Empty(BuildSearch.Arrivals(every4 with { RandomOnly = true }, At(4), states));
        Assert.All(states, s => Assert.InRange(s.Used, 1, Tiny.Size.Budget + 12));
    }

    [Fact]
    public void Sharing_changes_nothing_with_threads_or_with_a_stop_in_between()
    {
        var unbroken = Run("unbroken", Tiny);
        var one = Run("one", Tiny with { Threads = 1 });
        using var stop = new CancellationTokenSource();
        var rounds = 0;
        Assert.Throws<OperationCanceledException>(() =>
            new SearchRun(TestPaths.GameData, Path.Combine(_root, "broken")).Execute(
                Tiny, cancel: stop.Token, after: _ =>
                {
                    if (++rounds == 2)
                    {
                        stop.Cancel();
                    }
                }));

        Assert.Equal(Told(unbroken), Told(one));
        Assert.Equal(Told(unbroken), Told(Run("broken", Tiny)));
    }

    // The build that found the loop of task 47: Arcane Apotheosis, Disintegrate, Time Stop, Misty Step.
    private IReadOnlyList<Loop> LoopsOfTheCombo(string dataFolder)
    {
        var data = GameData.Load(dataFolder);
        var build = BuildJson.Read(File.ReadAllText(
            Path.Combine(TestPaths.Root, "tests", "fixtures", "builds", "quickened-combo.json")));
        var scorer = new BuildScorer(data);
        var party = scorer.Party(build);
        var fight = scorer.Fight(party, "single", 90, 1);
        return WatchList.Loops(WatchRules.Default, party[0], fight.Events, build.Name, "single").ToList();
    }

    [Fact]
    public void The_loop_warning_catches_the_combo_when_Quickened_has_no_cooldown()
    {
        var data = Path.Combine(_root, "data");
        foreach (var file in Directory.EnumerateFiles(TestPaths.GameData, "*", SearchOption.AllDirectories))
        {
            var copy = Path.Combine(data, Path.GetRelativePath(TestPaths.GameData, file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy);
        }

        var numbers = Path.Combine(data, "balance", "character", "class-tiers.csv");
        File.WriteAllText(
            numbers, File.ReadAllText(numbers).Replace("quickened,cooldown,6000", "quickened,cooldown,0"));

        var loop = Assert.Single(LoopsOfTheCombo(data), l => l.Skill == "disintegrate");
        Assert.True(loop.Times >= 3);
        Assert.True(loop.GapMs * 4 < loop.CooldownMs);
        Assert.Empty(LoopsOfTheCombo(TestPaths.GameData));
    }

    [Fact]
    public void Every_kind_of_warning_carries_its_raw_values()
    {
        Champion Of(string preset, string line, string build, int stage) =>
            new(preset, line, build, "none", stage, null, null, null, null, null);
        var champions = new[]
        {
            Of("swarm", "Bard", "a", 40), Of("swarm", "Fighter", "b", 20),
            Of("single", "Bard", "a", 30), Of("single", "Fighter", "c", 29),
        };
        var cross = new[]
        {
            new CrossScore("a", "swarm", "none", new Dictionary<string, int>
            {
                ["swarm"] = 40, ["single"] = 30,
            }),
        };
        var uses = new[]
        {
            new Use("skill", "tumble", "Bard", 2, 100), new Use("skill", "tumble", "Fighter", 2, 100),
        };
        var loops = new[] { new Loop("disintegrate", "a", "single", 5, 14_000, 500) };
        var rules = WatchRules.Default with { WinsPresets = 2 };

        var found = WatchList.Find(Data, rules, uses, champions, cross, 100, loops);

        string Keys(string kind) => string.Join(",", found.First(w => w.Kind == kind).Values!.Keys);
        Assert.Equal("lines,ofLines", Keys("common"));
        Assert.Equal("best,bestLine,stage", Keys("behind"));
        Assert.Equal("first,groups", Keys("everywhere"));
        Assert.Equal("build,cooldownMs,gapMs,preset,skill,times", Keys("loop"));
        Assert.Equal("ahead,line,preset", Keys("runaway"));
        var runaway = Assert.Single(found, w => w.Kind == "runaway");
        Assert.Equal(20, runaway.Values!["ahead"]);
        Assert.Equal("swarm", runaway.Values["preset"]);
        Assert.All(found.Where(w => w.Kind == "unused"), w => Assert.Null(w.Values));
        Assert.All(found, w => Assert.False(string.IsNullOrEmpty(w.Detail)));
    }

    [Fact]
    public void An_ordinary_run_reports_no_loop_and_writes_the_values()
    {
        var result = Run("written", Tiny);
        var folder = Path.Combine(_root, "written");
        LeaderboardReport.Write(Data, result, folder);

        Assert.DoesNotContain(result.Boards!.WatchList, w => w.Kind == "loop");
        Assert.Contains("\"values\"", File.ReadAllText(Path.Combine(folder, LeaderboardReport.ResultsFile)));
    }
}
