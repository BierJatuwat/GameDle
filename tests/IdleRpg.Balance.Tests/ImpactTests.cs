using System.Globalization;
using System.Text.Json;
using IdleRpg.Data;
using IdleRpg.Sim;

namespace IdleRpg.Tests;

// Task 53 PR 5: what a change of the numbers did to the champions of a finished run.
public sealed class ImpactTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "idlerpg-impact-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    // A copy of the game's data that a test may change.
    private string Copy()
    {
        var to = Path.Combine(_root, "data");
        foreach (var file in Directory.GetFiles(TestPaths.GameData, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(to, Path.GetRelativePath(TestPaths.GameData, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }

        return to;
    }

    [Fact]
    public void Nothing_changed_is_no_difference_and_a_changed_skill_shows()
    {
        var data = Copy();
        var folder = Path.Combine(_root, "base");
        var run = new SearchRun(data, folder);
        var options = RunPlan.Read(
            """{"classes":["Bard"],"presets":["swarm","single"],"companions":["guardian"],"perLine":70,"minAvgMax":false,"removal":false}""",
            run.Data).Options(Environment.ProcessorCount);
        LeaderboardReport.Write(run.Data, run.Execute(options), folder);

        var same = Impact.Execute(data, folder, Path.Combine(_root, "same"), Environment.ProcessorCount);

        Assert.True(same.SameData);
        Assert.True(same.SameCode);
        Assert.Empty(same.Illegal);
        Assert.NotEmpty(same.Rows);
        Assert.All(same.Rows, r => Assert.Equal(0, r.Change));

        Weaken(data, folder);
        var changed = Impact.Execute(data, folder, Path.Combine(_root, "changed"), Environment.ProcessorCount);

        Assert.False(changed.SameData);
        Assert.Contains(changed.Rows, r => r.Change < 0);
    }

    // The damage or healing of one skill that a champion of the run uses is cut to a tenth.
    private static void Weaken(string data, string folder)
    {
        using var results = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, LeaderboardReport.ResultsFile)));
        var used = results.RootElement.GetProperty("builds").EnumerateArray()
            .SelectMany(b => b.GetProperty("skills").EnumerateArray().Select(s => s.GetString()!))
            .ToHashSet(StringComparer.Ordinal);
        foreach (var path in Directory.GetFiles(Path.Combine(data, "balance", "character"), "*.csv")
            .Order(StringComparer.Ordinal))
        {
            var lines = File.ReadAllLines(path);
            for (var i = 0; i < lines.Length; i++)
            {
                var cells = lines[i].Split(',');
                if (cells.Length == 5 && used.Contains(cells[0]) && cells[1] is "damage" or "heal"
                    && int.TryParse(cells[2], out var n) && n >= 10)
                {
                    cells[2] = (n / 10).ToString(CultureInfo.InvariantCulture);
                    lines[i] = string.Join(',', cells);
                    File.WriteAllLines(path, lines);
                    return;
                }
            }
        }

        Assert.Fail("No champion uses a skill with damage or healing of its own.");
    }
}
