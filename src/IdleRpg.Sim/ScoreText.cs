using System.Globalization;
using System.Text;
using System.Text.Json;

namespace IdleRpg.Sim;

/// <summary>A score report as JSON and as tables to read.</summary>
public static class ScoreText
{
    public static string Json(ScoreReport report) =>
        JsonSerializer.Serialize(report, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = true,
        });

    public static string Markdown(ScoreReport report)
    {
        var text = new StringBuilder();
        text.Append(Invariant($"# Score of {report.Build}\n\n"))
            .Append(Invariant($"Data {report.ContentVersion[..Math.Min(12, report.ContentVersion.Length)]}, "))
            .Append(Invariant($"seed {report.Seed}, {report.Mode}, {report.Fights} fights a stage, "))
            .Append(Invariant($"stages up to {report.MaxStage}. "))
            .Append(Invariant($"Measurements at that ceiling: {report.CappedCells}.\n"));
        foreach (var companion in report.Companions)
        {
            text.Append(Invariant($"\n## Companion {companion.Companion}\n\n"));
            var named = companion.Variants
                .Where(v => !v.Variant.StartsWith("seeded-", StringComparison.Ordinal))
                .ToList();
            if (named.Count > 0)
            {
                text.Append("| preset | " + string.Join(" | ", named.Select(v => v.Variant)) + " |\n")
                    .Append("|---|" + string.Concat(named.Select(_ => "---|")) + "\n");
                for (var i = 0; i < named[0].Presets.Count; i++)
                {
                    text.Append("| " + named[0].Presets[i].Preset + " | "
                        + string.Join(" | ", named.Select(v => Cell(v.Presets[i]))) + " |\n");
                }

                text.Append("| total | "
                    + string.Join(" | ", named.Select(v => Invariant($"{BuildScorer.Total(v).Stage}"))) + " |\n");
            }

            if (companion.Rolls.Count > 0)
            {
                text.Append(Invariant($"\nStages over {report.RollSets} seeded throws of the same pieces:\n\n"))
                    .Append("| preset | min | avg | max | middle 80% | above high (by stage) | below low (by stage) |\n")
                    .Append("|---|---|---|---|---|---|---|\n");
                foreach (var row in companion.Rolls)
                {
                    text.Append(Invariant(
                        $"| {row.Preset} | {row.Min} | {row.Avg} | {row.Max} | {row.P10}–{row.P90} "))
                        .Append(Invariant($"| {row.AboveHigh} ({row.AboveHighStage}) "))
                        .Append(Invariant($"| {row.BelowLow} ({row.BelowLowStage}) |\n"));
                }
            }

            foreach (var problem in companion.Illegal)
            {
                text.Append(Invariant($"\nNot measured, the build is not allowed with these values: {problem}\n"));
            }
        }

        return text.ToString();
    }

    // The stage, and the seconds it took.
    private static string Cell(PresetScore score) => score.ClearMs is { } ms
        ? Invariant($"{score.Stage} ({ms / 1000m:0.0}s)")
        : Invariant($"{score.Stage}");

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
