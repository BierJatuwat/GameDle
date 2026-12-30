using System.Text.Json;
using System.Text.Json.Nodes;
using IdleRpg.Sim;

namespace IdleRpg.Tests;

/// <summary>A result file says what its things were called, and two with other lists still compare (task 49).</summary>
public sealed class ResultNamesTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("names-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Written(string name, params string[] lines)
    {
        var options = new SearchOptions(new SearchSize("test", 16, 8, 1, 1, 2, 2, 2), 1, 8)
        {
            Presets = new[] { "swarm" },
            Lines = lines,
            MaxStage = 6,
            ScreenFights = 2,
            KeepFights = 2,
            FinalFights = 2,
        };
        var run = new SearchRun(TestPaths.GameData, Path.Combine(_root, name));
        var folder = Path.Combine(_root, name, "out");
        LeaderboardReport.Write(run.Data, run.Execute(options), folder);
        return Path.Combine(folder, LeaderboardReport.ResultsFile);
    }

    [Fact]
    public void A_line_only_one_run_has_is_new_or_gone_and_an_older_file_still_opens()
    {
        var one = Written("one", "Fighter");
        var two = Written("two", "Fighter", "Cleric");

        var old = JsonNode.Parse(File.ReadAllText(one))!.AsObject();
        Assert.True(old.Remove("names"));
        File.WriteAllText(one, old.ToJsonString());

        var found = ResultsCompare.Of(one, two, out var problem)!;

        Assert.Null(problem);
        var added = found.Lines.Single(l => l.Line == "Cleric");
        Assert.Null(added.Before);
        Assert.Equal(0, added.Change);
        Assert.Contains(found.Warnings, w => w.Contains("ที่เพิ่มในรอบหลัง: Cleric", StringComparison.Ordinal));
        Assert.Contains(
            ResultsCompare.Of(two, one, out _)!.Warnings,
            w => w.Contains("ที่รอบหลังไม่มีแล้ว: Cleric", StringComparison.Ordinal));

        var names = JsonDocument.Parse(File.ReadAllText(two)).RootElement.GetProperty("names");
        Assert.Equal("Fighter", names.GetProperty("classes")[0].GetProperty("id").GetString());
        Assert.True(names.GetProperty("things").EnumerateObject().Any());
    }
}
