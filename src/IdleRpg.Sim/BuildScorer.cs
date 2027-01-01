using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Sim;

public sealed record PresetScore(string Preset, int Stage, int? ClearMs)
{
    public Score Score => new(Stage, ClearMs);
}

/// <summary>One set of item values measured against every preset asked for.</summary>
public sealed record VariantScore(string Variant, IReadOnlyList<PresetScore> Presets);

/// <summary>
/// The stages the seeded throws reached against one preset, or all of them added up for "total". P10 to P90
/// holds the middle four fifths. A throw is above the high roll when its score is better, by stage and then
/// by clear time; the Stage counts go by stage alone.
/// </summary>
public sealed record RollSummary(
    string Preset, int Min, decimal Avg, int Max, int P10, int P90,
    int AboveHigh, int BelowLow, int AboveHighStage, int BelowLowStage);

public sealed record CompanionScore(
    string Companion, IReadOnlyList<VariantScore> Variants, IReadOnlyList<RollSummary> Rolls,
    IReadOnlyList<string> Illegal);

/// <summary>CappedCells counts the measurements that reached the highest stage there is to measure.</summary>
public sealed record ScoreReport(
    string ContentVersion, ulong Seed, string Mode, int Fights, int MaxStage, int RollSets, string Build,
    IReadOnlyList<CompanionScore> Companions, int CappedCells);

/// <summary>Measures whole builds: the items worn, the companion along, every fight on the same seeds.</summary>
public sealed class BuildScorer
{
    public const string Saved = "saved";

    private readonly GameData _data;
    private readonly Balance _balance;
    private readonly BuildGenerator _generator;
    private readonly UnitFactory _units;
    private readonly StageFactory _stages;

    public BuildScorer(GameData data)
    {
        _data = data;
        _balance = new Balance(data);
        _generator = new BuildGenerator(data);
        _units = new UnitFactory(
            data.Skills, data.ClassStats, data.ClassTiers, data.Combat, new BaseStatCalculator(data.ClassStats),
            data.Companions, data.Stats, data.Weapons);
        _stages = new StageFactory(data.Stage, data.Enemies, data.ClassStats.Common, data.Combat);
    }

    /// <summary>Every enemy group there is.</summary>
    public IReadOnlyList<string> Presets => _data.Stage.Presets.Select(p => p.Id).ToList();

    /// <summary>The fights of a stage the search takes for the scores it shows.</summary>
    public static int ShownFights => new SearchOptions(SearchSize.Of("small"), 0, 1).FinalFights;

    /// <summary>The party as the fight takes it. A build without a start cell stands where the web puts it.</summary>
    public IReadOnlyList<UnitSpec> Party(CharacterBuild build) =>
        _units.CreateParty(
            build, build.StartCell ?? HexCell.FromOffset(3, 1), Wearing.Of(_data.Items, build, _data.Skills).Effects);

    /// <summary>One fight with its events, as a measurement fights it.</summary>
    public BattleResult Fight(IReadOnlyList<UnitSpec> party, string preset, int stage, ulong seed) =>
        BattleEngine.Run(_stages.Create(stage, preset, party, seed));

    /// <summary>The highest stage passed, and the median time of the fights won there.</summary>
    public PresetScore Measure(BalanceOptions options, IReadOnlyList<UnitSpec> party, string preset) =>
        Measure(options, preset, (stage, seed) => Fight(party, preset, stage, seed));

    /// <summary>
    /// The same against one wave of chosen enemies, each grown from its own numbers to the level that stands
    /// for the stage. It is not a preset's fight, so the two cannot be set side by side.
    /// </summary>
    public PresetScore Measure(
        BalanceOptions options, IReadOnlyList<UnitSpec> party, string name, Encounter enemies) =>
        Measure(options, name, (stage, seed) => BattleEngine.Run(_stages.CreateEncounter(enemies, stage, party, seed)));

    private PresetScore Measure(BalanceOptions options, string name, Func<int, ulong, BattleResult> fight)
    {
        var stage = _balance.MaxStage(options, fight);
        if (stage == 0)
        {
            return new PresetScore(name, 0, null);
        }

        var clears = new List<int>();
        for (var i = 0; i < options.Fights; i++)
        {
            options.Queue?.Cancel.ThrowIfCancellationRequested();
            options.Stop.ThrowIfCancellationRequested();
            var result = fight(stage, options.Seed + (ulong)i);
            if (result.Outcome == BattleOutcome.Victory)
            {
                clears.Add(result.DurationMs);
            }
        }

        clears.Sort();
        var middle = clears.Count / 2;
        return new PresetScore(name, stage, clears.Count == 0 ? null
            : clears.Count % 2 == 1 ? clears[middle]
            : (clears[middle - 1] + clears[middle]) / 2);
    }

    /// <summary>
    /// The build as saved, and with rollSets above 0 also with low, middle and high item values and that many
    /// seeded throws. Null companions takes the build's own. All the work goes through one queue.
    /// </summary>
    public ScoreReport Score(
        BalanceOptions options, CharacterBuild build, IReadOnlyList<string> presets, int rollSets,
        IReadOnlyList<CompanionChoice?>? companions = null, string contentVersion = "",
        Action<BalanceProgress>? progress = null, CancellationToken cancel = default)
    {
        if (presets.FirstOrDefault(p => !Presets.Contains(p)) is { } unknown)
        {
            throw new ArgumentException($"Unknown preset '{unknown}'. Presets: {string.Join(", ", Presets)}.");
        }

        var queue = new WorkQueue(options.Threads, cancel, progress);
        options = options with { Queue = queue };
        var queued = new List<(string Companion, List<(string Variant, Task<PresetScore[]> Scores)> Variants,
            List<string> Illegal)>();
        foreach (var companion in companions ?? new[] { build.Companion })
        {
            // Another companion than the build's own finds its own cell.
            var with = companion == build.Companion ? build : build with { Companion = companion };
            var variants = new List<(string, CharacterBuild)> { (Saved, with) };
            if (rollSets > 0)
            {
                variants.Add(("low", ItemRolls.With(_data.Items, with, RollMode.Low)));
                variants.Add(("middle", ItemRolls.With(_data.Items, with, RollMode.Middle)));
                variants.Add(("high", ItemRolls.With(_data.Items, with, RollMode.High)));
                variants.AddRange(Enumerable.Range(0, rollSets).Select(i =>
                    ($"seeded-{i + 1:00}", ItemRolls.With(_data.Items, with, RollMode.Seeded, options.Seed + (ulong)i))));
            }

            var illegal = new List<string>();
            var jobs = new List<(string, Task<PresetScore[]>)>();
            foreach (var (name, variant) in variants)
            {
                var problems = _generator.Problems(variant);
                if (problems.Count > 0)
                {
                    illegal.Add($"{name}: {string.Join("; ", problems)}");
                    continue;
                }

                var party = Party(variant);
                jobs.Add((name, queue.Add(presets.Count, i => Measure(options, party, presets[i]))));
            }

            queued.Add((Label(companion), jobs, illegal));
        }

        Task.WhenAll(queued.SelectMany(q => q.Variants).Select(v => (Task)v.Scores)).GetAwaiter().GetResult();
        var measured = queued.Select(q =>
        {
            var variants = q.Variants.Select(v => new VariantScore(v.Variant, v.Scores.Result)).ToList();
            return new CompanionScore(q.Companion, variants, Summaries(presets, variants), q.Illegal);
        }).ToList();

        return new ScoreReport(
            contentVersion, options.Seed, options.Quick ? "quick" : "thorough", options.Fights, options.MaxStage,
            rollSets, build.Name, measured,
            measured.SelectMany(c => c.Variants).SelectMany(v => v.Presets).Count(p => p.Stage >= options.MaxStage));
    }

    /// <summary>"none", or "type:skill+skill".</summary>
    public static string Label(CompanionChoice? companion) =>
        companion is null ? "none" : $"{companion.Type}:{string.Join('+', companion.Skills)}";

    private static IReadOnlyList<RollSummary> Summaries(
        IReadOnlyList<string> presets, IReadOnlyList<VariantScore> variants)
    {
        var thrown = variants.Where(v => v.Variant.StartsWith("seeded-", StringComparison.Ordinal)).ToList();
        var low = variants.FirstOrDefault(v => v.Variant == "low");
        var high = variants.FirstOrDefault(v => v.Variant == "high");
        if (thrown.Count == 0)
        {
            return Array.Empty<RollSummary>();
        }

        RollSummary Sum(string name, Func<VariantScore, Score> score)
        {
            var scores = thrown.Select(score).ToList();
            var stages = scores.Select(s => s.Stage).Order().ToList();
            // Nearest rank.
            int Percentile(int percent) => stages[Math.Max(0, ((percent * stages.Count) + 99) / 100 - 1)];
            var top = high is null ? (Score?)null : score(high);
            var bottom = low is null ? (Score?)null : score(low);
            return new RollSummary(
                name, stages[0], decimal.Round((decimal)stages.Sum() / stages.Count, 1), stages[^1],
                Percentile(10), Percentile(90),
                top is { } t ? scores.Count(s => Sim.Score.Compare(s, t) < 0) : 0,
                bottom is { } b ? scores.Count(s => Sim.Score.Compare(s, b) > 0) : 0,
                top is { } ts ? scores.Count(s => s.Stage > ts.Stage) : 0,
                bottom is { } bs ? scores.Count(s => s.Stage < bs.Stage) : 0);
        }

        var rows = presets.Select((preset, i) => Sum(preset, v => v.Presets[i].Score)).ToList();
        rows.Add(Sum("total", Total));
        return rows;
    }

    /// <summary>All presets added up; a time only when every one of them was passed.</summary>
    public static Score Total(VariantScore variant) => new(
        variant.Presets.Sum(p => p.Stage),
        variant.Presets.All(p => p.ClearMs is not null) ? variant.Presets.Sum(p => p.ClearMs!.Value) : null);
}
