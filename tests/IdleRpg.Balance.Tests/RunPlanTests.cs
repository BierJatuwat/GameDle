using IdleRpg.Core;
using IdleRpg.Data;
using IdleRpg.Sim;

namespace IdleRpg.Tests;

// Task 53 PR 1: the plan of a run, its lines and its levels.
public sealed class RunPlanTests : IDisposable
{
    private static readonly GameData Data = GameData.Load(TestPaths.GameData);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "idlerpg-plan-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    [Theory]
    [InlineData(2, 15)]
    [InlineData(3, 25)]
    [InlineData(0, 31)]
    public void The_most_classes_decides_how_many_lines_there_are(int most, int lines) =>
        Assert.Equal(lines, BuildLines.All(Data.ClassStats.Order, most).Count);

    [Fact]
    public void A_level_holds_only_the_lines_its_class_levels_can()
    {
        var options = RunPlan.Standard(Data).Options(1);

        Assert.Equal(5, BuildSearch.LinesAt(Data, options, 10).Count);
        Assert.Equal(25, BuildSearch.LinesAt(Data, options, 30).Count);
        Assert.Equal(330 * 25, BuildSearch.Budget(Data, options, 100));
        Assert.Equal(330 * 5, BuildSearch.Budget(Data, options, 10));
    }

    [Fact]
    public void A_plan_takes_what_is_left_out_from_the_standard_one()
    {
        var standard = RunPlan.Read("{}", Data);

        Assert.Equal(RunPlan.Standard(Data).Write(), standard.Write());
        Assert.Equal(standard.Write(), RunPlan.Read(standard.Write(), Data).Write());
        Assert.Equal(new[] { 100 }, standard.Levels);
        // Lists come back in the order of the data, so that one plan has one shape.
        Assert.Equal(new[] { "Fighter", "Bard" }, RunPlan.Read("""{"classes":["Bard","Fighter"]}""", Data).Classes);
    }

    [Theory]
    [InlineData("""{"classes":["Monk"]}""", "classes")]
    [InlineData("""{"classes":[]}""", "classes")]
    [InlineData("""{"classes":["Bard","Bard"]}""", "classes")]
    [InlineData("""{"classes":"Bard"}""", "classes")]
    [InlineData("""{"maxClasses":4}""", "maxClasses")]
    [InlineData("""{"levels":[20]}""", "levels")]
    [InlineData("""{"levels":["100"]}""", "levels")]
    [InlineData("""{"presets":["nobody"]}""", "presets")]
    [InlineData("""{"companions":["dragon"]}""", "companions")]
    [InlineData("""{"perLine":100}""", "perLine")]
    [InlineData("""{"minAvgMax":1}""", "minAvgMax")]
    [InlineData("""{"removal":"yes"}""", "removal")]
    [InlineData("""{"seed":0}""", "seed")]
    [InlineData("""{"seed":100001}""", "seed")]
    [InlineData("""{"threads":4}""", "threads")]
    [InlineData("[]", "plan")]
    [InlineData("nope", "plan")]
    public void A_wrong_plan_says_which_field_is_wrong(string json, string field) =>
        Assert.Equal(field, Assert.Throws<PlanException>(() => RunPlan.Read(json, Data)).Field);

    [Fact]
    public void A_line_can_share_its_levels_in_every_way()
    {
        var generator = new BuildGenerator(Data);
        var rng = new Pcg32(11, 1);
        var shares = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < 2000; i++)
        {
            var history = generator.LineHistory(rng, "Rogue+Cleric+Bard");
            Assert.Equal("Rogue+Cleric+Bard", BuildLines.Of(Data.ClassStats.Order, history));
            shares.Add(string.Join('/', history.GroupBy(c => c).Select(g => g.Count()).OrderDescending()));
        }

        Assert.Contains("8/1/1", shares);
        Assert.Contains("4/3/3", shares);
        Assert.Equal(8, shares.Count);
        var tall = generator.LineHistory(rng, "Rogue+Cleric+Bard", LoadoutStyle.Tall);
        var wide = generator.LineHistory(rng, "Rogue+Cleric+Bard", LoadoutStyle.Wide);
        Assert.Equal(new[] { 8, 1, 1 }, tall.GroupBy(c => c).Select(g => g.Count()).OrderDescending());
        Assert.Equal(new[] { 4, 3, 3 }, wide.GroupBy(c => c).Select(g => g.Count()).OrderDescending());
    }

    [Fact]
    public void Builds_of_every_level_are_legal_and_stay_in_the_plan()
    {
        var plan = RunPlan.Read("""{"classes":["Fighter","Cleric","Bard"],"maxClasses":2}""", Data);
        var lines = BuildSearch.LinesAt(Data, plan.Options(1), 100);
        var rng = new Pcg32(13, 1);
        var pets = BuildGenerator.Companions(Data.Companions).OfType<CompanionChoice>().ToList();
        var fullTier = Data.Items.Tiers.Max(t => t.Rows);

        foreach (var step in LevelStep.All)
        {
            var generator = new BuildGenerator(Data) { Step = step };
            var fit = lines.Where(l => BuildLines.Parts(l).Count <= step.ClassLevels).ToList();
            var made = 0;
            for (var i = 0; made < 200 && i < 2000; i++)
            {
                if (generator.Seeded(rng, fit[i % fit.Count], pets[i % pets.Count], Array.Empty<string>()) is not { } build)
                {
                    continue;
                }

                made++;
                Assert.Equal(step.CharacterLevel, build.CharacterLevel);
                Assert.Equal(step.ClassLevels, build.ClassLevels.Count);
                Assert.Contains(BuildLines.Of(Data.ClassStats.Order, build.ClassLevels), lines);
                Assert.Empty(generator.Problems(ItemRolls.With(Data.Items, build, RollMode.Low)));
                Assert.All(build.Equipment.Values, piece =>
                {
                    var item = Data.Items.Find(piece.DefId)!;
                    var rolled = Data.Items.Kinds.First(k => k.Id == item.Kind).RollByTier;
                    Assert.True(step.ItemTier == fullTier || (rolled && piece.Tier == step.ItemTier));
                });
            }

            Assert.Equal(200, made);
        }
    }

    [Fact]
    public void A_small_plan_over_two_levels_finds_the_same_with_any_threads_and_after_a_stop()
    {
        var plan = RunPlan.Read(
            """
            {"classes":["Fighter","Bard"],"levels":[10,100],"presets":["swarm"],"companions":["guardian"],
             "perLine":70,"minAvgMax":false,"removal":false}
            """, Data);
        var options = plan.Options(8) with
        {
            Size = new SearchSize("test", 16, 8, 1, 1, 2, 2, 2),
            PerLine = 4,
            ScreenFights = 1,
            KeepFights = 1,
            FinalFights = 2,
            MaxStage = 20,
        };

        SearchResult Run(string folder, SearchOptions o, CancellationToken cancel = default, Action? each = null) =>
            new SearchRun(TestPaths.GameData, Path.Combine(_root, folder))
                .Execute(o, progress: _ => each?.Invoke(), cancel: cancel);

        string Said(SearchResult r) => System.Text.Json.JsonSerializer.Serialize(
            r.Boards! with { ElapsedMs = 0, Threads = 0 });

        var unbroken = Run("unbroken", options);
        Assert.Equal(Said(unbroken), Said(Run("one", options with { Threads = 1 })));

        using var stop = new CancellationTokenSource();
        var told = 0;
        try
        {
            Run("broken", options, stop.Token, () =>
            {
                if (++told == 2)
                {
                    stop.Cancel();
                }
            });
        }
        catch (OperationCanceledException)
        {
        }

        Assert.Equal(Said(unbroken), Said(Run("broken", options)));
        Assert.Equal(new[] { 10, 100 }, unbroken.Boards!.Levels);
        Assert.Equal(
            new[] { "Bard", "Fighter" },
            unbroken.Boards.Champions.Where(c => c.Level == 10).Select(c => c.Line).Order());
        Assert.Contains(unbroken.Boards.Champions, c => c.Level == 100 && c.Line == "Fighter+Bard");
        Assert.All(unbroken.Boards.Builds, card => Assert.Equal(card.Level == 10 ? 1 : 10, card.ClassLevels!.Values.Sum()));

        // Another plan is not taken up where this one left off.
        Assert.Throws<ArgumentException>(() => Run("unbroken", options with { MaxClasses = 2 }));
    }
}
