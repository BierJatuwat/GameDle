using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Sim;

/// <summary>A build the search keeps, with what it did against its enemy group.</summary>
public sealed record Found(CharacterBuild Build, int Stage, int? ClearMs)
{
    public Score Score => new(Stage, ClearMs);
}

/// <summary>One search: one level, one enemy group and one type of companion, over every line.</summary>
public sealed class SearchState
{
    public SearchState(string preset, string companion, int index, int level)
    {
        Preset = preset;
        Companion = companion;
        Index = index;
        Level = level;
    }

    public string Preset { get; }

    /// <summary>The companion type, or <see cref="BuildSearch.AnyType"/>.</summary>
    public string Companion { get; }

    /// <summary>The character level of its builds.</summary>
    public int Level { get; }

    /// <summary>Which of all the searches there could be this is, so that a smaller run finds the same.</summary>
    public int Index { get; }

    /// <summary>The next generation to make.</summary>
    public int Generation { get; set; }

    public int Used { get; set; }

    /// <summary>Generations in a row in which no line got a better best.</summary>
    public int Stale { get; set; }

    public bool Done { get; set; }

    /// <summary>The builds kept for each line, best first.</summary>
    public SortedDictionary<string, List<Found>> Kept { get; } = new(StringComparer.Ordinal);

    /// <summary>Keys of the builds already measured.</summary>
    public SortedSet<string> Seen { get; } = new(StringComparer.Ordinal);
}

/// <summary>
/// Looks for the strongest builds there are time to find (task 44). Every search goes forward one generation
/// at a time through one queue; a generation changes nothing until all of it is measured, so a run stopped
/// anywhere and resumed finds what an unbroken one finds. What it finds is the strongest it saw, never the
/// strongest there is.
/// </summary>
public sealed class BuildSearch
{
    // Streams of their own, away from the other builds'.
    private const ulong Stream = 4_000UL * 1_000_000UL;

    private const int Tries = 8;

    /// <summary>A search whose builds take whichever companion type.</summary>
    public const string AnyType = "any";

    private readonly GameData _data;
    private readonly BuildScorer _scorer;
    private readonly IReadOnlyList<CompanionChoice> _companions;

    public BuildSearch(GameData data)
    {
        _data = data;
        _scorer = new BuildScorer(data);
        _companions = BuildGenerator.Companions(data.Companions).OfType<CompanionChoice>().ToList();
    }

    /// <summary>Called after each measurement, from whichever thread made it.</summary>
    internal Action? Measured { get; set; }

    /// <summary>Who may measure for this search besides this machine; null for nobody.</summary>
    internal HelpBroker? Broker { get; set; }

    /// <summary>
    /// The measurements asked, in the order asked, on the queue's threads and on those of any helpers. each is
    /// called once for each as it is had.
    /// </summary>
    internal static PresetScore[] MeasureAll(
        BuildScorer scorer, BalanceOptions options, IReadOnlyList<HelpJob> jobs, WorkQueue queue, HelpBroker? broker,
        Action each)
    {
        PresetScore Make(int i) => scorer.Measure(options, scorer.Party(jobs[i].Build), jobs[i].Preset);

        if (broker is null)
        {
            return Wait(queue.Add(jobs.Count, i =>
            {
                var score = Make(i);
                each();
                return score;
            }));
        }

        var batch = broker.Open(
            new HelpRules(options.Seed, options.Fights, options.Quick, options.MaxStage), jobs, Make, each);
        try
        {
            // One job of the queue for each measurement; those a helper made leave theirs with nothing to do.
            Wait(queue.Add(jobs.Count, _ => batch.RunOne()));
            return batch.Results();
        }
        finally
        {
            broker.Close(batch);
        }
    }

    /// <summary>The lines of one level: those asked for that its class levels can hold.</summary>
    public static IReadOnlyList<string> LinesAt(GameData data, SearchOptions options, int level)
    {
        var classes = data.ClassStats.Order.Where(c => options.Classes?.Contains(c.ToString()) != false).ToList();
        var room = level == LevelStep.Top.CharacterLevel
            ? data.Combat.Progression.MaxClassLevel : LevelStep.Of(level).ClassLevels;
        return (options.Lines ?? BuildLines.All(classes, options.MaxClasses))
            .Where(l => BuildLines.Parts(l).Count <= room)
            .ToList();
    }

    /// <summary>The measurements one search of a level may take.</summary>
    public static int Budget(GameData data, SearchOptions options, int level) =>
        options.PerLine > 0 ? options.PerLine * LinesAt(data, options, level).Count : options.Size.Budget;

    public static IReadOnlyList<int> LevelsOf(SearchOptions options) =>
        options.Levels ?? new[] { LevelStep.Top.CharacterLevel };

    public static IReadOnlyList<string> TypesOf(GameData data, SearchOptions options) =>
        options.CompanionTypes ?? data.Companions.Types.Select(t => t.Id).ToList();

    /// <summary>The searches of these options, not yet begun.</summary>
    public IReadOnlyList<SearchState> States(SearchOptions options)
    {
        var all = _scorer.Presets.ToList();
        var asked = options.Presets ?? all;
        if (asked.FirstOrDefault(p => !all.Contains(p)) is { } unknown)
        {
            throw new ArgumentException($"Unknown preset '{unknown}'. Presets: {string.Join(", ", all)}.");
        }

        if (options.Lines?.FirstOrDefault(l => !BuildLines.All(_data.ClassStats.Order, 0).Contains(l)) is { } line)
        {
            throw new ArgumentException($"Unknown line '{line}'.");
        }

        if (options.Required.FirstOrDefault(id => _data.Items.Find(id) is null) is { } item)
        {
            throw new ArgumentException($"Unknown item '{item}'.");
        }

        var types = _data.Companions.Types.Select(t => t.Id).ToList();
        // The index says which search of all there could be this is, whatever else is asked for.
        return (
            from level in LevelsOf(options)
            let step = LevelStep.All.ToList().IndexOf(LevelStep.Of(level))
            from preset in asked
            from type in TypesOf(_data, options)
            let which = type == AnyType ? types.Count : types.IndexOf(type)
            select new SearchState(
                preset, type, (step * 100_000) + (all.IndexOf(preset) * 10) + which, level))
            .ToList();
    }

    /// <summary>
    /// Runs every search to its end. After each generation, between is called with everything in order. A
    /// cancelled run throws, leaving the states as the last whole generation left them.
    /// </summary>
    internal void Run(
        SearchOptions options, IReadOnlyList<SearchState> states, WorkQueue queue, Action<IReadOnlyList<SearchState>> between)
    {
        var screen = Fights(options, options.ScreenFights, queue);
        var keep = Fights(options, options.KeepFights, queue);
        while (states.Where(s => !s.Done).ToList() is { Count: > 0 } open)
        {
            // Read before anything of this generation is kept, so the order of the searches changes nothing.
            var arrivals = open.Select(s => Arrivals(options, s, states)).ToList();
            var proposed = Wait(queue.Add(open.Count, i => Propose(options, open[i], arrivals[i], queue.Cancel)));
            var candidates = open.SelectMany((s, i) => proposed[i].Select(b => (State: s, Build: b))).ToList();
            var screened = MeasureAll(
                _scorer, screen, candidates.Select(c => new HelpJob(c.Build, c.State.Preset)).ToList(), queue, Broker,
                () => Measured?.Invoke());

            // Only those that would be kept on their first look are measured again, the best of each line.
            var promising = candidates.Zip(screened, (c, s) => (c.State, c.Build, s.Score))
                .GroupBy(c => (c.State.Index, Line: BuildLines.Of(_data.ClassStats.Order, c.Build.ClassLevels)))
                .SelectMany(g => Score.Rank(g, c => c.Score, c => c.Build.Name)
                    .Where(c => WouldKeep(options, c.State, c.Build, c.Score))
                    .Take(options.Size.Elites))
                .ToList();
            var kept = MeasureAll(
                _scorer, keep, promising.Select(p => new HelpJob(p.Build, p.State.Preset)).ToList(), queue, Broker,
                () => Measured?.Invoke());

            for (var i = 0; i < open.Count; i++)
            {
                var state = open[i];
                var best = Bests(state);
                foreach (var build in proposed[i])
                {
                    state.Seen.Add(BuildGenerator.Key(build));
                }

                var measured = promising.Zip(kept, (p, k) => (p.State, p.Build, k.Score))
                    .Where(p => p.State == state)
                    .ToList();
                foreach (var (_, build, score) in measured)
                {
                    Keep(options, state, new Found(build, score.Stage, score.ClearMs));
                }

                state.Used += proposed[i].Count + measured.Count;
                state.Stale = Bests(state).Any(b => !best.TryGetValue(b.Key, out var old) || Score.Compare(b.Value, old) < 0)
                    ? 0
                    : state.Stale + 1;
                state.Generation++;
                state.Done = proposed[i].Count == 0 || state.Used >= Budget(_data, options, state.Level)
                    || (!options.RandomOnly && state.Stale >= options.Size.Patience);
            }

            between(states);
        }
    }

    /// <summary>
    /// The best build so far of every other enemy group, searched the same way. What is strong against one
    /// group is often strong against another, and a small search may not come upon it twice.
    /// </summary>
    public static IReadOnlyList<CharacterBuild> Arrivals(
        SearchOptions options, SearchState state, IReadOnlyList<SearchState> states)
    {
        if (options.RandomOnly || options.ShareEvery <= 0 || state.Generation == 0
            || state.Generation % options.ShareEvery != 0)
        {
            return Array.Empty<CharacterBuild>();
        }

        return states.Where(o => o.Companion == state.Companion && o.Level == state.Level && o.Preset != state.Preset)
            .Where(o => o.Kept.Count > 0)
            .Select(o => First(o).Build)
            .ToList();
    }

    /// <summary>The best build a search holds, of any line.</summary>
    internal static Found First(SearchState state) =>
        Score.Rank(state.Kept.Values.Select(k => k[0]), f => f.Score, f => f.Build.Name)[0];

    private static T Wait<T>(Task<T> task) => task.GetAwaiter().GetResult();

    private static Dictionary<string, Score> Bests(SearchState state) =>
        state.Kept.ToDictionary(k => k.Key, k => k.Value[0].Score, StringComparer.Ordinal);

    private static BalanceOptions Fights(SearchOptions options, int fights, WorkQueue queue) =>
        new(options.SearchFightSeed, 1, fights, options.Threads)
        {
            Quick = true,
            MaxStage = options.MaxStage,
            Queue = queue,
        };

    private bool WouldKeep(SearchOptions options, SearchState state, CharacterBuild build, Score score)
    {
        if (!state.Kept.TryGetValue(BuildLines.Of(_data.ClassStats.Order, build.ClassLevels), out var kept))
        {
            return true;
        }

        var alike = kept.FirstOrDefault(f => BuildLines.Alike(_data, f.Build, build, options.MaxDifferentSkills));
        return alike is not null ? Score.Compare(score, alike.Score) < 0
            : kept.Count < options.Size.Elites || Score.Compare(score, kept[^1].Score) < 0;
    }

    // Of those alike only the best stays; of the rest, the best few.
    private void Keep(SearchOptions options, SearchState state, Found found)
    {
        var line = BuildLines.Of(_data.ClassStats.Order, found.Build.ClassLevels);
        if (!state.Kept.TryGetValue(line, out var kept))
        {
            state.Kept[line] = kept = new List<Found>();
        }

        var alike = kept
            .Where(f => BuildLines.Alike(_data, f.Build, found.Build, options.MaxDifferentSkills))
            .ToList();
        if (alike.Any(f => Score.Compare(f.Score, found.Score) <= 0))
        {
            return;
        }

        var ranked = Score.Rank(kept.Except(alike).Append(found), f => f.Score, f => f.Build.Name)
            .Take(options.Size.Elites)
            .ToList();
        kept.Clear();
        kept.AddRange(ranked);
    }

    // The builds of one generation, never one measured before. The same state gives the same builds. A first
    // generation takes long to make, so it is left at any build when the run is stopped.
    private IReadOnlyList<CharacterBuild> Propose(
        SearchOptions options, SearchState state, IReadOnlyList<CharacterBuild> arrivals, CancellationToken cancel)
    {
        var rng = new Pcg32(options.Seed, Stream + ((ulong)state.Index * 1_000_000UL) + (ulong)state.Generation);
        var made = new List<CharacterBuild>();
        var keys = new HashSet<string>(StringComparer.Ordinal);
        var budget = Budget(_data, options, state.Level);
        var room = budget - state.Used;
        var lines = LinesAt(_data, options, state.Level);
        var allowed = lines.ToHashSet(StringComparer.Ordinal);
        var generator = new BuildGenerator(_data)
        {
            Step = state.Level == LevelStep.Top.CharacterLevel ? null : LevelStep.Of(state.Level),
            Allowed = options.Classes,
        };

        bool Add(CharacterBuild? build)
        {
            cancel.ThrowIfCancellationRequested();
            if (build is null || !BuildGenerator.Wears(build, options.Required)
                || !allowed.Contains(BuildLines.Of(_data.ClassStats.Order, build.ClassLevels)))
            {
                return false;
            }

            var key = BuildGenerator.Key(build);
            if (state.Seen.Contains(key) || !keys.Add(key))
            {
                return false;
            }

            made.Add(build);
            return true;
        }

        // First, so that they are never the ones cut for room. They count against the budget like any other.
        foreach (var build in arrivals)
        {
            Add(build);
        }

        if (state.Generation == 0)
        {
            foreach (var build in options.Start)
            {
                var kept = build.Companion is { } own && (state.Companion == AnyType || own.Type == state.Companion)
                    ? own : Companion(rng, state);
                Add(generator.Settle(rng, build with { Companion = kept }, build.Loadout));
            }

            if (!options.RandomOnly)
            {
                foreach (var (line, required, style) in Plans(options, state, lines))
                {
                    Add(generator.Seeded(rng, line, Companion(rng, state), required, style));
                }
            }

            var first = options.PerLine > 0 ? budget * options.Size.Initial / options.Size.Budget : options.Size.Initial;
            var initial = Math.Min(room, Math.Max(first, lines.Count));
            for (var i = 0; made.Count < initial && i < initial * Tries; i++)
            {
                Add(generator.Seeded(rng, lines[i % lines.Count], Companion(rng, state), options.Required));
            }
        }
        else
        {
            var step = state.Used * 2 < budget ? BuildGenerator.StatStep : BuildGenerator.StatStep / 4;
            foreach (var line in lines)
            {
                for (var child = 0; child < options.Size.Children; child++)
                {
                    for (var i = 0; i < Tries; i++)
                    {
                        if (Add(Child(generator, options, state, rng, line, step)))
                        {
                            break;
                        }
                    }
                }
            }
        }

        return made.Take(room).ToList();
    }

    // Every line in a tall and a wide loadout, then each set and each piece that is one of a kind.
    private IEnumerable<(string Line, IReadOnlyList<string> Required, LoadoutStyle Style)> Plans(
        SearchOptions options, SearchState state, IReadOnlyList<string> lines)
    {
        foreach (var style in new[] { LoadoutStyle.Tall, LoadoutStyle.Wide })
        {
            foreach (var line in lines)
            {
                yield return (line, options.Required, style);
            }
        }

        // Sets and one of a kind pieces are had at the highest tier only.
        if (state.Level != LevelStep.Top.CharacterLevel)
        {
            yield break;
        }

        var catalog = _data.Items;
        var fixedKinds = catalog.Kinds.Where(k => !k.RollByTier).Select(k => k.Id).ToHashSet(StringComparer.Ordinal);
        var inSets = catalog.Sets.SelectMany(s => s.Pieces).ToHashSet(StringComparer.Ordinal);
        var wanted = catalog.Sets.Select(s => s.Pieces)
            .Concat(catalog.Items.Where(i => fixedKinds.Contains(i.Kind) && !inSets.Contains(i.Id))
                .Select(i => (IReadOnlyList<string>)new[] { i.Id }))
            .ToList();
        for (var i = 0; i < wanted.Count; i++)
        {
            yield return (lines[i % lines.Count], options.Required.Concat(wanted[i]).Distinct().ToList(), LoadoutStyle.Mixed);
        }
    }

    private IReadOnlyList<CompanionChoice> CompanionsOf(SearchState state) =>
        state.Companion == AnyType ? _companions : _companions.Where(c => c.Type == state.Companion).ToList();

    private CompanionChoice? Companion(Pcg32 rng, SearchState state)
    {
        var choices = CompanionsOf(state);
        return choices.Count > 0 ? choices[rng.NextInt(0, choices.Count - 1)] : null;
    }

    // One kept build of the line changed once, or now and then a new one, so the search does not close in early.
    private CharacterBuild? Child(
        BuildGenerator generator, SearchOptions options, SearchState state, Pcg32 rng, string line, int step)
    {
        if (options.RandomOnly || !state.Kept.TryGetValue(line, out var kept) || rng.NextInt(0, 9) == 0)
        {
            return generator.Seeded(rng, line, Companion(rng, state), options.Required);
        }

        var parent = kept[rng.NextInt(0, kept.Count - 1)].Build;
        return rng.NextInt(0, 17) switch
        {
            0 => generator.DropSkill(rng, parent),
            1 or 2 => generator.RaiseSkill(rng, parent),
            3 => generator.Relevel(rng, parent),
            4 => generator.Resecret(rng, parent),
            5 => generator.Rechoose(rng, parent),
            6 or 7 => generator.Reload(rng, parent),
            8 or 9 or 10 => generator.Restat(rng, parent, step),
            11 or 12 or 13 => generator.Regear(rng, parent, options.Required),
            14 or 15 => kept.Count > 1
                ? generator.Cross(rng, parent, kept[rng.NextInt(0, kept.Count - 1)].Build)
                : null,
            _ => generator.Accompany(rng, parent, CompanionsOf(state)),
        };
    }
}
