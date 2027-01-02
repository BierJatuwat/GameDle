using IdleRpg.Core;
using IdleRpg.Data;
using IdleRpg.Sim;

namespace IdleRpg.Tests;

// Task 53 PR 2: what a champion loses without each thing, and two files of different formats side by side.
public sealed class RemovalTests : IDisposable
{
    private static readonly GameData Data = GameData.Load(TestPaths.GameData);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "idlerpg-removal-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    [Fact]
    public void The_table_of_removals_is_what_measuring_each_by_hand_gives()
    {
        var set = Data.Items.Sets[0].Pieces;
        var options = new SearchOptions(new SearchSize("test", 16, 8, 1, 1, 2, 2, 2), 1, 8)
        {
            Presets = new[] { "swarm" },
            Lines = new[] { "Cleric", "Fighter+Bard" },
            CompanionTypes = new[] { "guardian" },
            Required = set,
            ScreenFights = 1,
            KeepFights = 2,
            FinalFights = 3,
            MaxStage = 30,
        };
        var folder = Path.Combine(_root, "run");
        var run = new SearchRun(TestPaths.GameData, folder);
        var result = run.Execute(options);
        LeaderboardReport.Write(run.Data, result, folder);
        var boards = result.Boards!;
        var scorer = new BuildScorer(Data);
        var pets = BuildGenerator.Companions(Data.Companions).ToDictionary(BuildScorer.Label, c => c);
        var fights = new BalanceOptions(boards.FinalFightSeed, 1, boards.Fights, 1) { MaxStage = boards.MaxStage };
        var checkedSetPiece = false;
        var checkedRows = 0;

        foreach (var champion in boards.Champions)
        {
            var build = BuildJson.Read(File.ReadAllText(Path.Combine(folder, "builds", champion.Build + ".json")))
                with { Companion = pets[champion.Companion] };
            var without = Removals.Of(Data, build);
            Assert.Equal(without.Select(w => (w.Kind, w.Id)), champion.Removals!.Select(r => (r.Kind, r.Id)));
            foreach (var (what, row) in without.Zip(champion.Removals!))
            {
                if (row.Stage is null)
                {
                    // One that cannot be measured says why, and is never counted as stage 0.
                    Assert.True(row.Illegal);
                    Assert.NotNull(row.Note);
                    Assert.Null(row.Change);
                    continue;
                }

                var stage = scorer.Measure(fights, scorer.Party(what.Build), champion.Preset).Stage;
                Assert.Equal((stage, champion.Stage - stage), (row.Stage.Value, row.Change!.Value));
                checkedSetPiece |= what.Kind == Removals.Item && set.Contains(what.Id);
                checkedRows++;
            }
        }

        Assert.True(checkedRows >= 5);
        Assert.True(checkedSetPiece);
    }

    [Fact]
    public void A_removal_the_rules_no_longer_allow_is_measured_where_a_fight_can_be_made()
    {
        var generator = new BuildGenerator(Data);
        var scorer = new BuildScorer(Data);
        var rng = new Pcg32(3, 1);
        var pets = BuildGenerator.Companions(Data.Companions).OfType<CompanionChoice>().ToList();

        var codes = new SortedSet<string>(StringComparer.Ordinal);
        var measured = 0;
        var refused = 0;
        var lines = BuildLines.All(Data.ClassStats.Order);
        for (var i = 0; i < 400; i++)
        {
            if (generator.Seeded(rng, lines[i % lines.Count], pets[i % pets.Count], Array.Empty<string>()) is not { } build)
            {
                continue;
            }

            foreach (var broken in Removals.Of(Data, build).Where(w => generator.Problems(w.Build).Count > 0))
            {
                var problems = string.Join("; ", generator.Problems(broken.Build).Select(p => p.Split(':')[0]).Distinct());
                try
                {
                    Assert.True(scorer.Party(broken.Build).Count > 0);
                    measured++;
                    codes.Add("measured " + problems);
                }
                catch (ArgumentException e)
                {
                    Assert.NotEmpty(e.Message);
                    refused++;
                    codes.Add("refused " + problems);
                }
            }
        }

        Assert.True(refused > 0, string.Join(" | ", codes));
        Assert.True(measured > 0, string.Join(" | ", codes));
    }

    [Fact]
    public void Files_of_format_2_and_3_are_compared_on_the_lines_of_one_class_only()
    {
        LeaderboardResults Of(int format, params (string Line, int Level, int Stage)[] champions) => new(
            format, "", "v", "c", "normal", 1, 1, 2, 20, 100, 0, 1,
            new[] { "swarm" }, new[] { "none" }, champions.Select(c => c.Line).Distinct().ToList(),
            Array.Empty<SearchDone>(), Array.Empty<IdleRpg.Sim.Board>(),
            champions.Select(c => new Champion(
                "swarm", c.Line, "b", "none", c.Stage, null, null, null, null, null, c.Level)).ToList(),
            Array.Empty<CrossScore>(), Array.Empty<Drop>(), Array.Empty<Use>(), Array.Empty<Watch>(), WatchRules.Default, 0);

        var changes = ResultsCompare.Of(
            Of(2, ("Bard", 100, 50), ("Rogue+Bard", 100, 60)),
            Of(3, ("Bard", 100, 55), ("Bard", 10, 9), ("Rogue+Bard", 100, 70)));

        var only = Assert.Single(changes.Lines);
        Assert.Equal(("Bard", 100, 5), (only.Line, only.Level, only.Change));
        Assert.NotEmpty(changes.Warnings);
    }
}
