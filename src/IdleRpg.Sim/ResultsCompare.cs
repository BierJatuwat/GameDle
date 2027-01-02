using System.Text.Json;

namespace IdleRpg.Sim;

/// <summary>The best of one line against one group in two runs. Before or After null is a line one run has not.</summary>
public sealed record LineChange(string Preset, string Line, int? Before, int? After, int Change, int Level = 100);

/// <summary>A build among the first few of a group in one run and not in the other.</summary>
public sealed record RankChange(string Preset, string Line, string Build, int Stage, int Level = 100);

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
            : old.Format != now.Format || !LeaderboardResults.Readable(old.Format)
                ? $"รูปแบบผลต่างกัน ({old.Format} กับ {now.Format}) เทียบไม่ได้"
                : null;
        return problem is null ? Of(old!, now!) : null;
    }

    public static Comparison Of(LeaderboardResults before, LeaderboardResults after)
    {
        var warnings = new List<string>();
        if (before.Format != after.Format)
        {
            // Format 2 named a line after two classes, so only the lines of one class mean the same in both.
            warnings.Add("รูปแบบผลต่างกัน เทียบได้เฉพาะสายอาชีพเดียวที่เลเวล 100");
            before = OneClass(before);
            after = OneClass(after);
        }

        if (before.Plan is { } was && after.Plan is { } asked && Differences(was, asked) is { Count: > 0 } differs)
        {
            warnings.Add($"แผนต่างกันที่: {string.Join(", ", differs)}");
        }

        if (before.Size != after.Size || before.Seed != after.Seed || before.FinalFightSeed != after.FinalFightSeed)
        {
            warnings.Add(
                $"ขนาดหรือชุด seed ไม่ตรงกัน ({before.Size}/{before.Seed} กับ {after.Size}/{after.Seed}) "
                + "ส่วนต่างอาจมาจากการค้นหา");
        }

        var old = before.Champions.ToDictionary(c => (c.Level, c.Preset, c.Line));
        var now = after.Champions.ToDictionary(c => (c.Level, c.Preset, c.Line));
        var lines = old.Keys.Union(now.Keys)
            .Select(k =>
            {
                int? was = old.TryGetValue(k, out var a) ? a.Stage : null;
                int? next = now.TryGetValue(k, out var b) ? b.Stage : null;
                return new LineChange(
                    k.Preset, k.Line, was, next, was is null || next is null ? 0 : next.Value - was.Value, k.Level);
            })
            .OrderByDescending(c => Math.Abs(c.Change))
            .ThenBy(c => c.Level)
            .ThenBy(c => c.Preset, StringComparer.Ordinal)
            .ThenBy(c => c.Line, StringComparer.Ordinal)
            .ToList();

        static List<RankChange> Top(LeaderboardResults r) => r.Champions.GroupBy(c => (c.Level, c.Preset))
            .SelectMany(g => Score.Rank(g, c => new Score(c.Stage, c.ClearMs), c => c.Build).Take(First))
            .Select(c => new RankChange(c.Preset, c.Line, c.Build, c.Stage, c.Level))
            .ToList();
        var first = Top(before);
        var second = Top(after);
        Listed(warnings, "สาย", before.Lines, after.Lines);
        Listed(warnings, "กลุ่มศัตรู", before.Presets, after.Presets);
        Listed(warnings, "คู่หู", before.Companions, after.Companions);

        return new Comparison(
            warnings, lines,
            second.Where(n => first.All(o => o.Level != n.Level || o.Preset != n.Preset || o.Build != n.Build))
                .ToList(),
            first.Where(o => second.All(n => n.Level != o.Level || n.Preset != o.Preset || n.Build != o.Build))
                .ToList());
    }

    private static LeaderboardResults OneClass(LeaderboardResults r)
    {
        bool Kept(string line) => !line.Contains('+');
        return r with
        {
            Champions = r.Champions.Where(c => c.Level == LevelStep.Top.CharacterLevel && Kept(c.Line)).ToList(),
            Lines = r.Lines?.Where(Kept).ToList()!,
        };
    }

    // The fields of the two plans that differ; the seed is warned of on its own.
    private static List<string> Differences(RunPlan a, RunPlan b)
    {
        var differs = new List<string>();
        void Check(string name, bool same)
        {
            if (!same)
            {
                differs.Add(name);
            }
        }

        Check("อาชีพที่ให้ใช้", a.Classes.SequenceEqual(b.Classes));
        Check("อาชีพสูงสุด", a.MaxClasses == b.MaxClasses);
        Check("เลเวล", a.Levels.SequenceEqual(b.Levels));
        Check("กลุ่มศัตรู", a.Presets.SequenceEqual(b.Presets));
        Check("คู่หู", a.Companions.SequenceEqual(b.Companions));
        Check("build ต่อสาย", a.PerLine == b.PerLine);
        Check("Min/Avg/Max", a.MinAvgMax == b.MinAvgMax);
        Check("ถอดทีละอย่าง", a.Removal == b.Removal);
        return differs;
    }

    // What only one run has is said to be new or gone: it is no rise and no fall.
    private static void Listed(
        List<string> warnings, string what, IReadOnlyList<string>? before, IReadOnlyList<string>? after)
    {
        // A file that says nothing of what it covered has nothing to be compared by.
        if (before is null || after is null)
        {
            return;
        }

        var added = after.Except(before).ToList();
        var removed = before.Except(after).ToList();
        if (added.Count > 0)
        {
            warnings.Add($"{what}ที่เพิ่มในรอบหลัง: {string.Join(", ", added)}");
        }

        if (removed.Count > 0)
        {
            warnings.Add($"{what}ที่รอบหลังไม่มีแล้ว: {string.Join(", ", removed)}");
        }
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
