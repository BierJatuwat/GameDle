using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Sim;

/// <summary>One build to measure against one enemy group, with the values of the final round.</summary>
public readonly record struct Job(CharacterBuild Build, string Preset);

/// <summary>
/// The final round (task 44): the champions of every search against every companion, on fight seeds the
/// search never used, so that no build keeps the luck it was picked for.
/// </summary>
public sealed class Leaderboards
{
    private readonly GameData _data;
    private readonly Func<string, IReadOnlyList<Job>, IReadOnlyList<SavedScore>> _measure;

    /// <summary>Measure takes a step's name and its jobs and gives their scores in the same order.</summary>
    public Leaderboards(GameData data, Func<string, IReadOnlyList<Job>, IReadOnlyList<SavedScore>> measure)
    {
        _data = data;
        _measure = measure;
    }

    /// <summary>
    /// About how many measurements the final round of these searches takes. The progress of a run and the time
    /// said before it both count from this.
    /// </summary>
    public static long Expected(GameData data, SearchOptions options)
    {
        var presets = (long)(options.Presets?.Count ?? data.Stage.Presets.Count);
        var types = BuildSearch.TypesOf(data, options);
        var companions = Choices(data, options).Count;
        var positions = Wearing.Positions(data.Items).Count();
        return BuildSearch.LevelsOf(options).Sum(level =>
        {
            var lines = (long)BuildSearch.LinesAt(data, options, level).Count;
            var champions = presets * lines;
            return (presets * companions * ((lines * types.Count) + (presets - 1)))
                + (options.MinAvgMax ? champions * options.Size.RollThrows : 0)
                + (champions * positions * 2)
                + (presets * presets) + (champions * presets)
                + (options.Removal ? champions * (positions + data.Combat.MaxActiveSlots + 2) : 0);
        });
    }

    // No companion, and every set of skills of the types the run takes along.
    private static IReadOnlyList<CompanionChoice?> Choices(GameData data, SearchOptions options)
    {
        var types = BuildSearch.TypesOf(data, options);
        return BuildGenerator.Companions(data.Companions)
            .Where(c => c is null || types.Contains(c.Type) || types.Contains(BuildSearch.AnyType))
            .ToList();
    }

    private sealed record Candidate(int Level, string Preset, string Line, Found Found);

    private sealed record Placed(
        int Level, string Preset, string Companion, string Line, CharacterBuild Build, SavedScore Score);

    public LeaderboardResults Build(SearchResult searched)
    {
        var options = searched.Options;
        var levels = searched.Searches.Select(s => s.Level).Distinct().ToList();
        var presets = searched.Searches.Select(s => s.Preset).Distinct().ToList();
        var groups = levels.SelectMany(l => presets.Select(p => (Level: l, Preset: p))).ToList();
        var companions = Choices(_data, options);
        var candidates = searched.Searches
            .SelectMany(s => s.Kept.Select(k => new Candidate(s.Level, s.Preset, k.Key, k.Value[0])))
            .ToList();

        // Before any ranking the first of each group also stands for every other group of its level.
        var firsts = groups
            .Select(g => Score.Rank(
                candidates.Where(c => c.Level == g.Level && c.Preset == g.Preset), c => c.Found.Score,
                c => c.Found.Build.Name).FirstOrDefault())
            .OfType<Candidate>()
            .ToList();
        var visitors = groups.SelectMany(g => firsts
            .Where(f => f.Level == g.Level && f.Preset != g.Preset)
            .DistinctBy(f => f.Found.Build.Name)
            .Where(f => !candidates.Any(c => c.Level == g.Level && c.Preset == g.Preset
                && c.Found.Build.Name == f.Found.Build.Name))
            .Select(f => f with { Preset = g.Preset }))
            .ToList();
        var entrants = candidates.Concat(visitors).ToList();

        // Every champion of a group, with every companion the run takes.
        var boardJobs = groups
            .SelectMany(g => companions.SelectMany(c => entrants
                .Where(x => x.Level == g.Level && x.Preset == g.Preset)
                .Select(x => (Companion: c, Candidate: x, Build: With(x.Found.Build, c)))))
            .ToList();
        var boardScores = _measure("boards", boardJobs.Select(j => new Job(j.Build, j.Candidate.Preset)).ToList());
        var placed = boardJobs
            .Zip(boardScores, (j, s) => new Placed(
                j.Candidate.Level, j.Candidate.Preset, BuildScorer.Label(j.Companion), j.Candidate.Line,
                j.Candidate.Found.Build, s))
            .ToList();

        // The best of each line on each board, best first.
        var boards = placed.GroupBy(p => (p.Level, p.Preset, p.Companion))
            .Select(g => (g.Key.Level, g.Key.Preset, g.Key.Companion, Entries: Ranked(
                g.GroupBy(p => p.Line).Select(line => Ranked(line).First()).ToList())))
            .ToList();

        // Only the champions are measured over many item values (task 53).
        var best = placed.GroupBy(p => (p.Level, p.Preset, p.Line)).Select(g => Ranked(g)[0]).ToList();
        var spreads = options.MinAvgMax ? Spreads(options, best) : new Dictionary<string, RollSpread>();

        // Ranked by the score at the middle item values; not every build has more than that.
        List<BoardEntry> Numbered(IReadOnlyList<Placed> on) => on
            .Select((e, i) => Entry(e, i < options.Size.Ranked ? i + 1 : null, spreads.GetValueOrDefault(Id(e))))
            .ToList();
        var made = boards.Select(b => new Board(b.Preset, b.Companion, Numbered(b.Entries), b.Level)).ToList();
        var overall = groups
            .Select(g => new Board(g.Preset, AnyCompanion, Numbered(Ranked(best.Where(
                    x => x.Level == g.Level && x.Preset == g.Preset)))
                .Select(e => e with
                {
                    Companion = best.First(x => x.Level == g.Level && x.Preset == g.Preset
                        && x.Build.Name == e.Build && x.Line == e.Line).Companion,
                })
                .ToList(), g.Level))
            .ToList();

        var champions = Champions(options, best, spreads);
        if (options.Removal)
        {
            champions = WithRemovals(champions, best);
        }
        var files = entrants.Select(c => c.Found.Build).DistinctBy(b => b.Name)
            .ToDictionary(b => b.Name, StringComparer.Ordinal);
        var cross = Cross(groups, presets, champions, files);
        // Use and warnings are of one level, the highest: levels are never added together.
        var watched = levels.Max();
        var top = champions.Where(c => c.Level == watched).ToList();
        var uses = WatchList.Uses(_data, top.Select(c => (c.Line, files[c.Build], c.Companion)).ToList());
        var rules = WatchRules.Default;
        var profiles = Against(presets, champions.DistinctBy(c => (c.Level, c.Build, c.Companion)).ToList(), files);

        // What the search said of the builds it picked, beside what fresh seeds say.
        var drops = candidates
            .Select(c => new Drop(
                c.Preset, c.Found.Build.Name, c.Found.Stage,
                placed.First(p => p.Level == c.Level && p.Preset == c.Preset && p.Build.Name == c.Found.Build.Name
                    && p.Companion == BuildScorer.Label(c.Found.Build.Companion)).Score.Stage,
                c.Level))
            .ToList();

        var loops = Loops(options, top, files);

        return new LeaderboardResults(
            LeaderboardResults.CurrentFormat, "The strongest found, not the strongest there is.",
            searched.ContentVersion, searched.CodeVersion, options.Size.Name, options.Seed, options.SearchFightSeed,
            options.FinalFightSeed, options.FinalFights, options.MaxStage, searched.ElapsedMs, options.Threads,
            presets, companions.Select(BuildScorer.Label).ToList(),
            levels.SelectMany(l => BuildSearch.LinesAt(_data, options, l)).Distinct().ToList(),
            searched.Searches.Select(s => new SearchDone(
                s.Preset, true, s.Used, s.Generation, s.Companion, s.Level)).ToList(),
            made, champions, cross, drops, uses,
            WatchList.Find(_data, rules, uses, top, cross.Where(c => c.Level == watched).ToList(), options.MaxStage, loops),
            rules, boardScores.Count(s => s.Stage >= options.MaxStage))
        {
            Overall = overall,
            Builds = files.Values.OrderBy(b => b.Name, StringComparer.Ordinal).Select(Card).ToList(),
            Profiles = profiles,
            Gains = Gains(champions, made),
            FewChoiceItems = WatchList.FewChoiceItems(_data, rules).Order(StringComparer.Ordinal).ToList(),
            Plan = options.Plan,
            Levels = levels,
            LevelSteps = levels.Select(LevelStep.Of).ToList(),
            WatchLevel = watched,
        };
    }

    public const string AnyCompanion = "any";

    // One fight of each champion at the stage it reached, read for a skill cast far sooner than it should be.
    private IReadOnlyList<Loop> Loops(
        SearchOptions options, IReadOnlyList<Champion> champions, IReadOnlyDictionary<string, CharacterBuild> builds)
    {
        var scorer = new BuildScorer(_data);
        var companions = BuildGenerator.Companions(_data.Companions)
            .ToDictionary(BuildScorer.Label, c => c, StringComparer.Ordinal);
        return champions.Where(c => c.Stage > 0)
            .SelectMany(c =>
            {
                var party = scorer.Party(With(builds[c.Build], companions[c.Companion]));
                var fight = scorer.Fight(party, c.Preset, c.Stage, options.FinalFightSeed);
                return WatchList.Loops(WatchRules.Default, party[0], fight.Events, c.Build, c.Preset);
            })
            .ToList();
    }

    private BuildCard Card(CharacterBuild build)
    {
        var passives = build.LearnedSkillIds()
            .Where(id => build.LevelOf(id) > 0 && _data.Skills.First(s => s.Id == id).Kind == SkillKind.Passive)
            .Order(StringComparer.Ordinal)
            .ToList();
        var classes = string.Join(
            " / ", build.ClassLevels.GroupBy(c => c).Select(g => $"{g.Key} {g.Count()}"));
        return new BuildCard(
            build.Name, BuildLines.Of(_data.ClassStats.Order, build.ClassLevels), classes, BuildLines.Weapon(_data, build),
            build.Loadout.Select(l => l.SkillId).ToList(), passives,
            new SortedDictionary<string, int>(
                Enum.GetValues<StatId>().ToDictionary(s => s.ToString().ToLowerInvariant(), s => build.Stats.Of(s)),
                StringComparer.Ordinal),
            new SortedDictionary<string, string>(
                build.Equipment.ToDictionary(p => p.Key, p => p.Value.DefId), StringComparer.Ordinal),
            build.CharacterLevel)
        {
            ClassLevels = new SortedDictionary<string, int>(
                build.ClassLevels.GroupBy(c => c).ToDictionary(g => g.Key.ToString(), g => g.Count()),
                StringComparer.Ordinal),
        };
    }

    private static List<Gain> Gains(IReadOnlyList<Champion> champions, IReadOnlyList<Board> boards) => champions
        .Select(c => (
            Champion: c,
            Alone: boards.First(b => b.Level == c.Level && b.Preset == c.Preset && b.Companion == "none").Entries
                .FirstOrDefault(e => e.Line == c.Line)))
        .Where(x => x.Alone is not null)
        .Select(x => new Gain(
            x.Champion.Preset, x.Champion.Line, x.Alone!.Stage, x.Champion.Stage, x.Champion.Companion,
            x.Champion.Stage - x.Alone.Stage, x.Champion.Level))
        .ToList();

    private static CharacterBuild With(CharacterBuild build, CompanionChoice? companion) =>
        build with { Companion = companion };

    private static BoardEntry Entry(Placed p, int? rank, RollSpread? rolls) =>
        new(p.Line, p.Build.Name, p.Score.Stage, p.Score.ClearMs, rank, rolls);

    private static string Id(Placed p) => $"{p.Level}|{p.Preset}|{p.Companion}|{p.Build.Name}";

    private static List<Placed> Ranked(IEnumerable<Placed> placed) =>
        Score.Rank(placed, p => new Score(p.Score.Stage, p.Score.ClearMs), p => p.Build.Name + "|" + p.Companion)
            .ToList();

    // The same throws the score command makes with the final seed, so that a board can be checked with it.
    private Dictionary<string, RollSpread> Spreads(SearchOptions options, IReadOnlyList<Placed> placed)
    {
        var throws = options.Size.RollThrows;
        var companions = BuildGenerator.Companions(_data.Companions)
            .ToDictionary(BuildScorer.Label, c => c, StringComparer.Ordinal);
        var jobs = placed
            .SelectMany(p => Enumerable.Range(0, throws).Select(i => new Job(
                ItemRolls.With(
                    _data.Items, With(p.Build, companions[p.Companion]), RollMode.Seeded,
                    options.FinalFightSeed + (ulong)i),
                p.Preset)))
            .ToList();
        var scores = _measure("item values", jobs);
        var spreads = new Dictionary<string, RollSpread>(StringComparer.Ordinal);
        for (var i = 0; i < placed.Count; i++)
        {
            var stages = scores.Skip(i * throws).Take(throws).Select(s => s.Stage).Order().ToList();
            // Nearest rank.
            int Percentile(int percent) => stages[Math.Max(0, ((percent * stages.Count) + 99) / 100 - 1)];
            spreads[Id(placed[i])] = new RollSpread(
                throws, stages[0], decimal.Round((decimal)stages.Sum() / stages.Count, 1), stages[^1],
                Percentile(10), Percentile(90));
        }

        return spreads;
    }

    // The best of each line against each group with any companion, and the item that sways it most.
    private IReadOnlyList<Champion> Champions(
        SearchOptions options, IReadOnlyList<Placed> best, IReadOnlyDictionary<string, RollSpread> spreads)
    {
        var companions = BuildGenerator.Companions(_data.Companions)
            .ToDictionary(BuildScorer.Label, c => c, StringComparer.Ordinal);

        var tried = best.SelectMany((p, at) =>
        {
            var build = With(p.Build, companions[p.Companion]);
            return build.Equipment.Keys.OrderBy(k => k, StringComparer.Ordinal).SelectMany(key =>
            {
                CharacterBuild One(RollMode mode)
                {
                    var alone = build with
                    {
                        Equipment = new Dictionary<string, ItemInstance> { [key] = build.Equipment[key] },
                    };
                    var changed = new Dictionary<string, ItemInstance>(build.Equipment, StringComparer.Ordinal)
                    {
                        [key] = ItemRolls.With(_data.Items, alone, mode).Equipment[key],
                    };
                    return build with { Equipment = changed };
                }

                return new[]
                {
                    (At: at, Key: key, Mode: RollMode.Low, Job: new Job(One(RollMode.Low), p.Preset)),
                    (At: at, Key: key, Mode: RollMode.High, Job: new Job(One(RollMode.High), p.Preset)),
                };
            });
        }).ToList();
        var scores = _measure("item swing", tried.Select(t => t.Job).ToList());
        var swings = tried.Zip(scores, (t, s) => (t.At, t.Key, t.Mode, s.Stage))
            .GroupBy(t => (t.At, t.Key))
            .Select(g => (
                g.Key.At, g.Key.Key,
                Low: g.First(t => t.Mode == RollMode.Low).Stage,
                High: g.First(t => t.Mode == RollMode.High).Stage))
            .GroupBy(s => s.At)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(s => Math.Abs(s.High - s.Low))
                .ThenBy(s => s.Key, StringComparer.Ordinal)
                .First());

        return best.Select((p, at) =>
        {
            var has = swings.TryGetValue(at, out var swing);
            return new Champion(
                p.Preset, p.Line, p.Build.Name, p.Companion, p.Score.Stage, p.Score.ClearMs,
                spreads.GetValueOrDefault(Id(p)),
                has ? p.Build.Equipment[swing.Key].DefId : null, has ? swing.Low : null, has ? swing.High : null,
                p.Level);
        }).ToList();
    }

    // Each champion without one thing at a time, at the middle item values, on the seeds of the final round.
    private IReadOnlyList<Champion> WithRemovals(IReadOnlyList<Champion> champions, IReadOnlyList<Placed> best)
    {
        var companions = BuildGenerator.Companions(_data.Companions)
            .ToDictionary(BuildScorer.Label, c => c, StringComparer.Ordinal);
        var generator = new BuildGenerator(_data);
        var scorer = new BuildScorer(_data);
        var tried = best.SelectMany((p, at) =>
            Removals.Of(_data, With(p.Build, companions[p.Companion])).Select(w =>
            {
                var problems = generator.Problems(w.Build);
                string? broken = null;
                try
                {
                    scorer.Party(w.Build);
                }
                catch (Exception e) when (e is InvalidOperationException or ArgumentException
                    or KeyNotFoundException or GameDataException)
                {
                    broken = e.Message;
                }

                return (At: at, What: w, Illegal: problems.Count > 0,
                    Note: broken ?? (problems.Count > 0 ? string.Join("; ", problems) : null),
                    Job: broken is null ? new Job(w.Build, p.Preset) : (Job?)null);
            })).ToList();
        var scores = _measure("removals", tried.Where(t => t.Job is not null).Select(t => t.Job!.Value).ToList());
        var next = 0;
        var found = champions.Select(_ => new List<Removal>()).ToList();
        foreach (var t in tried)
        {
            var stage = t.Job is null ? (int?)null : scores[next++].Stage;
            found[t.At].Add(new Removal(
                t.What.Kind, t.What.Id, stage, champions[t.At].Stage - stage, t.Illegal, t.Note));
        }

        return champions.Select((c, i) => c with { Removals = found[i] }).ToList();
    }

    // The first of each group against all the others of its level.
    private IReadOnlyList<CrossScore> Cross(
        IReadOnlyList<(int Level, string Preset)> groups, IReadOnlyList<string> presets,
        IReadOnlyList<Champion> champions, IReadOnlyDictionary<string, CharacterBuild> builds)
    {
        var firsts = groups
            .SelectMany(g => Score.Rank(
                champions.Where(c => c.Level == g.Level && c.Preset == g.Preset),
                c => new Score(c.Stage, c.ClearMs), c => c.Build).Take(1))
            .ToList();
        return Against(presets, firsts, builds);
    }

    private IReadOnlyList<CrossScore> Against(
        IReadOnlyList<string> presets, IReadOnlyList<Champion> some,
        IReadOnlyDictionary<string, CharacterBuild> builds)
    {
        var companions = BuildGenerator.Companions(_data.Companions)
            .ToDictionary(BuildScorer.Label, c => c, StringComparer.Ordinal);
        var jobs = some
            .SelectMany(f => presets.Select(p => new Job(With(builds[f.Build], companions[f.Companion]), p)))
            .ToList();
        var scores = _measure("other groups", jobs);
        return some.Select((f, i) => new CrossScore(
            f.Build, f.Preset, f.Companion,
            new SortedDictionary<string, int>(
                presets.Select((p, j) => (p, scores[(i * presets.Count) + j].Stage))
                    .ToDictionary(x => x.p, x => x.Stage),
                StringComparer.Ordinal),
            f.Level)).ToList();
    }
}
