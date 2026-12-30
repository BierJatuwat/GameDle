using System.Globalization;
using System.Text;
using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Sim;

/// <summary>
/// A small look at what each part of a whole build adds (task 43): the same builds bare, with stats, with
/// items too, and with a companion as well.
/// </summary>
public static class Trial
{
    // A stream of its own, away from the builds' and the rolls'.
    private const ulong Stream = 4_000UL * 1_000_000UL;

    public static IReadOnlyList<string> Variants { get; } = new[] { "bare", "+stat", "+stat+items", "+stat+items+pet" };

    /// <summary>The builds of the trial: the lines in turn, each with a companion, each in the four variants.</summary>
    public static IReadOnlyList<(string Line, CharacterBuild[] Variants)> Builds(
        GameData data, ulong seed, int buildsPerLine)
    {
        var generator = new BuildGenerator(data);
        var companions = BuildGenerator.Companions(data.Companions);
        var lines = generator.Lines;
        return Enumerable.Range(0, buildsPerLine * lines.Count).Select(i =>
        {
            var full = generator.WholeAt(seed, i);
            if (companions.Count > 1)
            {
                full = full with { Companion = companions[1 + (i % (companions.Count - 1))] };
            }

            // The same throws for every variant, so that only what is taken away differs.
            CharacterBuild Variant(CharacterBuild build) => generator.Refit(new Pcg32(seed, Stream + (ulong)i), build);
            var withItems = full with { Companion = null };
            var withStats = withItems with { Equipment = new Dictionary<string, ItemInstance>() };
            var bare = withStats with { Stats = StatAllocation.None };
            return (lines[i % lines.Count], new[] { Variant(bare), Variant(withStats), Variant(withItems), Variant(full) });
        }).ToList();
    }

    public static string Run(
        GameData data, BalanceOptions options, int buildsPerLine, string contentVersion = "",
        Action<BalanceProgress>? progress = null, CancellationToken cancel = default)
    {
        var scorer = new BuildScorer(data);
        var presets = scorer.Presets;
        var builds = Builds(data, options.Seed, buildsPerLine);
        var queue = new WorkQueue(options.Threads, cancel, progress);
        options = options with { Queue = queue };
        var queued = builds.Select(b => b.Variants.Select(build =>
        {
            var party = scorer.Party(build);
            return queue.Add(presets.Count, p => scorer.Measure(options, party, presets[p]));
        }).ToArray()).ToList();
        Task.WhenAll(queued.SelectMany(q => q).Select(t => (Task)t)).GetAwaiter().GetResult();
        var scores = queued.Select(q => q.Select(t => new VariantScore("", t.Result)).ToArray()).ToList();

        return Markdown(data, options, buildsPerLine, contentVersion, presets, builds, scores);
    }

    private static string Markdown(
        GameData data, BalanceOptions options, int buildsPerLine, string contentVersion,
        IReadOnlyList<string> presets,
        IReadOnlyList<(string Line, CharacterBuild[] Variants)> builds, IReadOnlyList<VariantScore[]> scores)
    {
        var text = new StringBuilder();
        string Number(decimal value) => value.ToString("0.0", CultureInfo.InvariantCulture);
        string Mean(IEnumerable<int> values) => Number((decimal)values.Sum() / values.Count());
        void Table(string corner, IEnumerable<string> columns)
        {
            var names = columns.ToList();
            text.Append($"| {corner} | {string.Join(" | ", names)} |\n|---|{string.Concat(names.Select(_ => "---|"))}\n");
        }

        text.Append("# Whole builds, a small trial\n\n")
            .Append(CultureInfo.InvariantCulture, $"Data {contentVersion[..Math.Min(12, contentVersion.Length)]}, seed {options.Seed}, ")
            .Append(CultureInfo.InvariantCulture, $"{(options.Quick ? "quick" : "thorough")}, {options.Fights} fights a stage, ")
            .Append(CultureInfo.InvariantCulture, $"stages up to {options.MaxStage}, {buildsPerLine} builds a line. ")
            .Append("Items at tier 5 with middle values. The builds are random, not searched for.\n");

        var lines = new BuildGenerator(data).Lines;
        text.Append("\n## Mean highest stage over every preset\n\n");
        Table("line", Variants);
        foreach (var line in lines.Append("all"))
        {
            var mine = Enumerable.Range(0, builds.Count).Where(i => line == "all" || builds[i].Line == line).ToList();
            text.Append($"| {line} | ")
                .Append(string.Join(" | ", Variants.Select((_, v) =>
                    Mean(mine.SelectMany(i => scores[i][v].Presets.Select(p => p.Stage))))))
                .Append(" |\n");
        }

        text.Append("\n## Mean highest stage by preset\n\n");
        Table("preset", Variants);
        for (var p = 0; p < presets.Count; p++)
        {
            text.Append($"| {presets[p]} | ")
                .Append(string.Join(" | ", Variants.Select((_, v) => Mean(scores.Select(s => s[v].Presets[p].Stage)))))
                .Append(" |\n");
        }

        text.Append("\n## Builds at the ceiling\n\n");
        Table($"stage {options.MaxStage}", Variants);
        text.Append("| builds there against any preset | ")
            .Append(string.Join(" | ", Variants.Select((_, v) =>
                scores.Count(s => s[v].Presets.Any(p => p.Stage >= options.MaxStage)))))
            .Append(" |\n| builds there against every preset | ")
            .Append(string.Join(" | ", Variants.Select((_, v) =>
                scores.Count(s => s[v].Presets.All(p => p.Stage >= options.MaxStage)))))
            .Append(" |\n| measurements there | ")
            .Append(string.Join(" | ", Variants.Select((_, v) =>
                scores.SelectMany(s => s[v].Presets).Count(p => p.Stage >= options.MaxStage))))
            .Append(CultureInfo.InvariantCulture, $" |\n\nMeasurements in each column: {builds.Count * presets.Count}.\n");

        text.Append("\n## Best of each line, all presets added up\n\n");
        Table("line", new[] { "build", "total stage", "classes", "weapon", "companion" });
        foreach (var line in lines)
        {
            var best = Score.Rank(
                Enumerable.Range(0, builds.Count).Where(i => builds[i].Line == line),
                i => BuildScorer.Total(scores[i][^1]), i => builds[i].Variants[^1].Name)[0];
            var build = builds[best].Variants[^1];
            var weapons = Wearing.Of(data.Items, build, data.Skills).Effects;
            text.Append($"| {line} | {build.Name} | {BuildScorer.Total(scores[best][^1]).Stage} | ")
                .Append(string.Join(" / ", build.ClassLevels.GroupBy(c => c)
                    .OrderBy(g => data.Combat.Progression.OrderOf(g.Key))
                    .Select(g => $"{g.Key} {g.Count()}")))
                .Append($" | {weapons.Weapon}{(weapons.OffHandWeapon is { } other ? " + " + other : "")} | ")
                .Append($"{BuildScorer.Label(build.Companion)} |\n");
        }

        text.Append("\n## Items each position can take\n\n");
        Table("slot", new[] { "items", "ids when there are 2 or fewer" });
        foreach (var slot in data.Items.Slots)
        {
            var items = data.Items.Items.Where(i => i.Slot == slot.Id).ToList();
            text.Append($"| {slot.Id} ({slot.Positions}) | {items.Count} | ")
                .Append(items.Count <= 2 ? string.Join(", ", items.Select(i => i.Id)) : "")
                .Append(" |\n");
        }

        return text.ToString();
    }
}
