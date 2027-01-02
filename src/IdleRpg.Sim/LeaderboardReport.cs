using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using IdleRpg.Data;

namespace IdleRpg.Sim;

/// <summary>Writes a finished run: results.json for programs, report.md for people, and a file of each build.</summary>
public static class LeaderboardReport
{
    public const string ResultsFile = "results.json";

    public const string ReportFile = "report.md";

    private static readonly JsonSerializerOptions Format = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true,
    };

    public static void Write(GameData data, SearchResult result, string folder)
    {
        var boards = result.Boards ?? throw new ArgumentException("The run has no boards yet.");
        var builds = Path.Combine(folder, "builds");
        Directory.CreateDirectory(builds);
        var named = result.Searches.SelectMany(s => s.Kept.Values.Select(k => k[0].Build)).DistinctBy(b => b.Name);
        foreach (var build in named)
        {
            File.WriteAllText(Path.Combine(builds, build.Name + ".json"), BuildJson.Write(build));
        }

        File.WriteAllText(Path.Combine(folder, ResultsFile), JsonSerializer.Serialize(boards, Format));
        File.WriteAllText(Path.Combine(folder, ReportFile), Markdown(boards));
    }

    private static string Markdown(LeaderboardResults r)
    {
        var text = new StringBuilder();
        void Line(string line = "") => text.Append(line).Append('\n');
        void Table(string head, IEnumerable<string> rows)
        {
            Line(head);
            Line(string.Concat(Enumerable.Repeat("|---", head.Count(c => c == '|') - 1)) + "|");
            foreach (var row in rows)
            {
                Line(row);
            }

            Line();
        }

        var inv = CultureInfo.InvariantCulture;
        string Spread(RollSpread? s) => s is null ? "| | | |"
            : string.Create(inv, $"| {s.Avg} | {s.Min}–{s.Max} | {s.P10}–{s.P90} |");

        Line("# Strongest builds found");
        Line();
        Line($"{r.Note} Size {r.Size}, seed {r.Seed}, data {r.ContentVersion[..12]}, code {r.CodeVersion}. "
            + $"Scores are the highest stage on fresh fight seeds ({r.FinalFightSeed} on, {r.Fights} fights a stage, "
            + $"stages up to {r.MaxStage}). {r.ElapsedMs / 1000}s on {r.Threads} threads.");
        Line();
        Line("## Worth a look");
        Line();
        Line($"Common: used by {r.Rules.CommonSharePercent}% of lines or more (a line uses a thing when "
            + $"{r.Rules.LineUsesPercent}% of its champions do). Unused: in no champion. Behind: mean best stage "
            + $"{r.Rules.BehindStages} or more under the best line's. Everywhere: within {r.Rules.WinsWithinStages} "
            + $"stage of the first in {r.Rules.WinsPresets} enemy groups or more. Loop: a skill of "
            + $"{r.Rules.LoopCooldownMs / 1000}s cooldown or more cast again within {r.Rules.LoopCooldownPercent}% of it "
            + $"{r.Rules.LoopTimes} times running. Runaway: the first of a group {r.Rules.RunawayStages} stages or more "
            + "over the second.");
        Line();
        foreach (var kind in r.WatchList.GroupBy(w => w.Kind))
        {
            if (kind.Key == "unused")
            {
                Line($"- **unused** ({kind.Count()}): {string.Join(", ", kind.Select(w => w.Id))}");
                continue;
            }

            foreach (var w in kind)
            {
                Line($"- **{w.Kind}** {w.Id}: {w.Detail}");
            }
        }

        Line();
        Line($"Measurements at stage {r.MaxStage}: {r.CeilingMeasurements}.");
        Line();
        var fallen = r.Drops.Select(d => d.SearchStage - d.FinalStage).ToList();
        Line(string.Create(inv, $"On fresh seeds the builds the search picked lost {(fallen.Count == 0 ? 0 : (decimal)fallen.Sum() / fallen.Count):0.0} stages on average, {(fallen.Count == 0 ? 0 : fallen.Max())} at most."));
        Line();

        var levels = r.Levels ?? new[] { LevelStep.Top.CharacterLevel };
        if (r.LevelSteps is { } steps)
        {
            Line("Assumed at each level: " + string.Join("; ", steps.Select(
                s => $"level {s.CharacterLevel} = {s.ClassLevels} class levels, item tier {s.ItemTier}")) + ".");
            Line();
        }

        foreach (var (level, preset) in levels.SelectMany(l => r.Presets.Select(p => (l, p))))
        {
            Line(levels.Count == 1 ? $"## {preset}" : $"## level {level} · {preset}");
            Line();
            var alone = r.Boards.First(b => b.Level == level && b.Preset == preset && b.Companion == "none").Entries
                .ToDictionary(e => e.Line, StringComparer.Ordinal);
            Table(
                "| line | best stage | companion | avg | min–max | 80% | without | build | sways most |",
                r.Champions.Where(c => c.Level == level && c.Preset == preset)
                    .OrderByDescending(c => c.Stage)
                    .ThenBy(c => c.ClearMs ?? int.MaxValue)
                    .Select(c => $"| {c.Line} | {c.Stage} | {c.Companion} {Spread(c.Rolls)} "
                        + $"{(alone.TryGetValue(c.Line, out var a) ? a.Stage.ToString(inv) : "")} | {c.Build} | "
                        + $"{(c.SwingItem is null ? "" : $"{c.SwingItem} {c.SwingLow}→{c.SwingHigh}")} |"));
            var missing = r.Lines
                .Where(l => r.Champions.All(c => c.Level != level || c.Preset != preset || c.Line != l))
                .ToList();
            if (missing.Count > 0)
            {
                Line($"No build of: {string.Join(", ", missing)} (the search made no legal one in its budget).");
                Line();
            }
        }

        Line("## Use among the champions");
        Line();
        foreach (var kind in r.Uses.Where(u => u.Line is null).GroupBy(u => u.Kind))
        {
            Line($"- **{kind.Key}**: {string.Join(", ", kind.Take(20).Select(u => $"{u.Id} {u.Share}%"))}");
        }

        Line();
        Line("## The first of each group against the others");
        Line();
        Table(
            "| build | first of | " + string.Join(" | ", r.Presets) + " |",
            r.Cross.Select(c => $"| {c.Build} | {c.From}{(levels.Count == 1 ? "" : $" {c.Level}")} | "
                + $"{string.Join(" | ", r.Presets.Select(p => c.Stages[p]))} |"));
        Line("## Search");
        Line();
        Table(
            "| level | enemy group | companion | measurements | generations |",
            r.Searches.Select(
                s => $"| {s.Level} | {s.Preset} | {s.Companion} | {s.Measurements} | {s.Generations} |"));
        Line($"Boards for every group and companion are in {ResultsFile}. A build is checked with "
            + $"`score --build builds/<name>.json --presets <group> --companion <label> --seed {r.FinalFightSeed} "
            + $"--fights {r.Fights}`.");
        return text.ToString();
    }
}
