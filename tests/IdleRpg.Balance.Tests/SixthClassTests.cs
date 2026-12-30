using IdleRpg.Data;
using IdleRpg.Sim;

namespace IdleRpg.Tests;

/// <summary>A class added by files alone is a class of the game everywhere (task 49).</summary>
public sealed class SixthClassTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("sixth-").FullName;

    private string Data => Path.Combine(_root, "data");

    public SixthClassTests() => SixthClass.Make(
        TestPaths.GameData, Path.Combine(TestPaths.Root, "tests", "fixtures", "sixth-class"), Data);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void It_loads_after_the_others_and_pairs_with_every_one()
    {
        var before = GameData.Load(TestPaths.GameData).ClassStats.Order;
        var order = GameData.Load(Data).ClassStats.Order;

        Assert.Equal(before.Append(new(SixthClass.Name)), order);
        var lines = BuildLines.All(order);
        Assert.Contains(SixthClass.Name, lines);
        Assert.All(before, other => Assert.Contains($"{other}+{SixthClass.Name}", lines));
    }

    [Fact]
    public void It_is_searched_ranked_and_given_the_next_colour()
    {
        var options = new SearchOptions(new SearchSize("test", 16, 8, 1, 1, 2, 2, 2), 1, 8)
        {
            Presets = new[] { "swarm" },
            Lines = new[] { SixthClass.Name, "Fighter+" + SixthClass.Name },
            MaxStage = 6,
            ScreenFights = 2,
            KeepFights = 2,
            FinalFights = 2,
        };

        var boards = new SearchRun(Data, Path.Combine(_root, "run")).Execute(options).Boards!;

        Assert.Equal(options.Lines, boards.Champions.Select(c => c.Line).OrderByDescending(l => l, StringComparer.Ordinal));
        Assert.All(boards.Champions, c => Assert.True(c.Stage > 0));
        var classes = boards.Names!.Classes;
        Assert.Equal(new[] { 1, 2, 3, 4, 5, 6 }, classes.Select(c => c.Chart));
        Assert.Equal(SixthClass.Name, classes[5].Name);
        Assert.Equal("Warden Power Strike", boards.Names.Things["warden-power-strike"]);
    }
}
