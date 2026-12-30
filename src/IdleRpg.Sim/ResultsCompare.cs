using System.Text.Json;

namespace IdleRpg.Sim;

/// <summary>The best of one line against one group in two runs. Before or After null is a line one run has not.</summary>
public sealed record LineChange(string Preset, string Line, int? Before, int? After, int Change);

/// <summary>A build among the first few of a group in one run and not in the other.</summary>
public sealed record RankChange(string Preset, string Line, string Build, int Stage);

public sealed record Comparison(
    IReadOnlyList<string> Warnings, IReadOnlyList<LineChange> Lines, IReadOnlyList<RankChange> Entered,
    IReadOnlyList<RankChange> Left);

/// <summary>
/// What changed between two result files (task 45). It is worked out here so that no page works out a score.
/// </summary>
public static class ResultsCompare
{
    public const int First = 5;

    private static readonly JsonSerializerOptions Format = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <summary>Null with a reason when a file cannot be read or the two are of different shapes.</summary>
    public static Comparison? Of(string before, string after, out string? problem)
    {
        var old = Read(before);
        var now = Read(after);
        problem = old is null || now is null ? "อ่านไฟล์ผลไม่ได้"
            : old.Format != now.Format || old.Format != LeaderboardResults.CurrentFormat
                ? $"รูปแบบผลต่างกัน ({old.Format} กับ {now.Format}) เทียบไม่ได้"
                : null;
        return problem is null ? Of(old!, now!) : null;
    }

    public static Comparison Of(LeaderboardResults before, LeaderboardResults after)
    {
        var warnings = new List<string>();
        if (before.Size != after.Size || before.Seed != after.Seed || before.FinalFightSeed != after.FinalFightSeed)
        {
            warnings.Add(
                $"ขนาดหรือชุด seed ไม่ตรงกัน ({before.Size}/{before.Seed} กับ {after.Size}/{after.Seed}) "
                + "ส่วนต่างอาจมาจากการค้นหา");
        }

        var old = before.Champions.ToDictionary(c => (c.Preset, c.Line));
        var now = after.Champions.ToDictionary(c => (c.Preset, c.Line));
        var lines = old.Keys.Union(now.Keys)
            .Select(k =>
            {
                int? was = old.TryGetValue(k, out var a) ? a.Stage : null;
                int? next = now.TryGetValue(k, out var b) ? b.Stage : null;
                return new LineChange(k.Preset, k.Line, was, next, was is null || next is null ? 0 : next.Value - was.Value);
            })
            .OrderByDescending(c => Math.Abs(c.Change))
            .ThenBy(c => c.Preset, StringComparer.Ordinal)
            .ThenBy(c => c.Line, StringComparer.Ordinal)
            .ToList();

        static List<RankChange> Top(LeaderboardResults r) => r.Champions.GroupBy(c => c.Preset)
            .SelectMany(g => Score.Rank(g, c => new Score(c.Stage, c.ClearMs), c => c.Build).Take(First))
            .Select(c => new RankChange(c.Preset, c.Line, c.Build, c.Stage))
            .ToList();
        var first = Top(before);
        var second = Top(after);
        return new Comparison(
            warnings, lines,
            second.Where(n => first.All(o => o.Preset != n.Preset || o.Build != n.Build)).ToList(),
            first.Where(o => second.All(n => n.Preset != o.Preset || n.Build != o.Build)).ToList());
    }

    private static LeaderboardResults? Read(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<LeaderboardResults>(File.ReadAllText(path), Format) is
                { Champions: not null } read ? read : null;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
