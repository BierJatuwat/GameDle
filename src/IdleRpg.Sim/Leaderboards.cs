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

    /// <summary>About how many measurements the final round of these searches takes.</summary>
    public static long Expected(GameData data, SearchOptions options, int presets)
    {
        var lines = (options.Lines ?? BuildLines.All(data.ClassStats.Order)).Count;
        var companions = BuildGenerator.Companions(data.Companions).Count;
        var positions = Wearing.Positions(data.Items).Count();
        return presets * ((long)companions * ((lines * 2) + (presets - 1) + (options.Size.Ranked * options.Size.RollThrows))
            + (lines * positions * 2) + presets + ((long)lines * presets));
    }

    private sealed record Candidate(string Preset, string Line, Found Found);

    private sealed record Placed(string Preset, string Companion, string Line, CharacterBuild Build, SavedScore Score);

    public LeaderboardResults Build(SearchResult searched)
    {
        var options = searched.Options;
        var presets = searched.Searches.Select(s => s.Preset).Distinct().ToList();
        var companions = BuildGenerator.Companions(_data.Companions);
        var candidates = searched.Searches
            .SelectMany(s => s.Kept.Select(k => new Candidate(s.Preset, k.Key, k.Value[0])))
            .ToList();

        // Before any ranking the first of each group also stands for every other group.
        var firsts = presets
            .Select(p => Score.Rank(
                candidates.Where(c => c.Preset == p), c => c.Found.Score, c => c.Found.Build.Name).FirstOrDefault())
            .OfType<Candidate>()
            .ToList();
        var visitors = presets.SelectMany(p => firsts
            .Where(f => f.Preset != p)
            .DistinctBy(f => f.Found.Build.Name)
            .Where(f => !candidates.Any(c => c.Preset == p && c.Found.Build.Name == f.Found.Build.Name))
            .Select(f => f with { Preset = p }))
            .ToList();
        var entrants = candidates.Concat(visitors).ToList();

        // Every champion of a group, with every companion there is.
        var boardJobs = presets
            .SelectMany(p => companions.SelectMany(c => entrants.Where(x => x.Preset == p)
                .Select(x => (Companion: c, Candidate: x, Build: With(x.Found.Build, c)))))
            .ToList();
        var boardScores = _measure("boards", boardJobs.Select(j => new Job(j.Build, j.Candidate.Preset)).ToList());
        var placed = boardJobs
            .Zip(boardScores, (j, s) => new Placed(
                j.Candidate.Preset, BuildScorer.Label(j.Companion), j.Candidate.Line, j.Candidate.Found.Build, s))
            .ToList();

        // The best of each line on each board, best first.
        var boards = placed.GroupBy(p => (p.Preset, p.Companion))
            .Select(g => (g.Key.Preset, g.Key.Companion, Entries: Ranked(
                g.GroupBy(p => p.Line).Select(line => Ranked(line).First()).ToList())))
            .ToList();

        // The first few of each board at many item values, and the best of each line against each group.
        var best = placed.GroupBy(p => (p.Preset, p.Line)).Select(g => Ranked(g)[0]).ToList();
        var top = boards.SelectMany(b => b.Entries.Take(options.Size.Ranked)).Concat(best)
            .DistinctBy(Id)
            .ToList();
        var spreads = Spreads(options, top);

        var made = boards.Select(b =>
        {
            var ranked = ByItemValues(b.Entries.Take(options.Size.Ranked).ToList(), spreads);
            var rest = b.Entries.Skip(options.Size.Ranked).Select(e => Entry(e, null, null));
            return new Board(b.Preset, b.Companion, ranked.Concat(rest).ToList());
        }).ToList();
        var overall = presets
            .Select(p => new Board(p, AnyCompanion, ByItemValues(Ranked(best.Where(x => x.Preset == p)), spreads)
                .Select(e => e with
                {
                    Companion = best.First(x => x.Preset == p && x.Build.Name == e.Build && x.Line == e.Line).Companion,
                })
                .ToList()))
            .ToList();

        var champions = Champions(best, spreads);
        var files = entrants.Select(c => c.Found.Build).DistinctBy(b => b.Name)
            .ToDictionary(b => b.Name, StringComparer.Ordinal);
        var cross = Cross(presets, champions, files);
        var uses = WatchList.Uses(
            _data, champions.Select(c => (c.Line, files[c.Build], c.Companion)).ToList());
        var rules = WatchRules.Default;
        var profiles = Against(presets, champions.DistinctBy(c => (c.Build, c.Companion)).ToList(), files);

        // What the search said of the builds it picked, beside what fresh seeds say.
        var drops = candidates
            .Select(c => new Drop(
                c.Preset, c.Found.Build.Name, c.Found.Stage,
                placed.First(p => p.Preset == c.Preset && p.Build.Name == c.Found.Build.Name
                    && p.Companion == BuildScorer.Label(c.Found.Build.Companion)).Score.Stage))
            .ToList();

        var loops = Loops(options, champions, files);

        return new LeaderboardResults(
            LeaderboardResults.CurrentFormat, "The strongest found, not the strongest there is.",
            searched.ContentVersion, searched.CodeVersion, options.Size.Name, options.Seed, options.SearchFightSeed,
            options.FinalFightSeed, options.FinalFights, options.MaxStage, searched.ElapsedMs, options.Threads,
            presets, companions.Select(BuildScorer.Label).ToList(), (options.Lines ?? BuildLines.All(_data.ClassStats.Order)).ToList(),
            searched.Searches.Select(s => new SearchDone(s.Preset, s.WithCompanion, s.Used, s.Generation)).ToList(),
            made, champions, cross, drops, uses,
            WatchList.Find(_data, rules, uses, champions, cross, options.MaxStage, loops), rules,
            boardScores.Count(s => s.Stage >= options.MaxStage))
        {
            Overall = overall,
            Builds = files.Values.OrderBy(b => b.Name, StringComparer.Ordinal).Select(Card).ToList(),
            Profiles = profiles,
            Gains = Gains(champions, made),
            FewChoiceItems = WatchList.FewChoiceItems(_data, rules).Order(StringComparer.Ordinal).ToList(),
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

    // Ranked by the average over item values, and numbered by the worst and the best throw as well.
    private static List<BoardEntry> ByItemValues(
        IReadOnlyList<Placed> placed, IReadOnlyDictionary<string, RollSpread> spreads)
    {
        List<Placed> By(Func<RollSpread, decimal> value) => placed
            .OrderByDescending(e => value(spreads[Id(e)]))
            .ThenBy(e => new Score(e.Score.Stage, e.Score.ClearMs), Comparer<Score>.Create(Score.Compare))
            .ThenBy(e => e.Build.Name, StringComparer.Ordinal)
            .ToList();
        var min = By(s => s.Min);
        var max = By(s => s.Max);
        return By(s => s.Avg)
            .Select((e, i) => Entry(e, i + 1, spreads[Id(e)]) with
            {
                RankMin = min.IndexOf(e) + 1,
                RankMax = max.IndexOf(e) + 1,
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
                build.Equipment.ToDictionary(p => p.Key, p => p.Value.DefId), StringComparer.Ordinal));
    }

    private static List<Gain> Gains(IReadOnlyList<Champion> champions, IReadOnlyList<Board> boards) => champions
        .Select(c => (
            Champion: c,
            Alone: boards.First(b => b.Preset == c.Preset && b.Companion == "none").Entries
                .FirstOrDefault(e => e.Line == c.Line)))
        .Where(x => x.Alone is not null)
        .Select(x => new Gain(
            x.Champion.Preset, x.Champion.Line, x.Alone!.Stage, x.Champion.Stage, x.Champion.Companion,
            x.Champion.Stage - x.Alone.Stage))
        .ToList();

    private static CharacterBuild With(CharacterBuild build, CompanionChoice? companion) =>
        build with { Companion = companion };

    private static BoardEntry Entry(Placed p, int? rank, RollSpread? rolls) =>
        new(p.Line, p.Build.Name, p.Score.Stage, p.Score.ClearMs, rank, rolls);

    private static string Id(Placed p) => $"{p.Preset}|{p.Companion}|{p.Build.Name}";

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
        IReadOnlyList<Placed> best, IReadOnlyDictionary<string, RollSpread> spreads)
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
                has ? p.Build.Equipment[swing.Key].DefId : null, has ? swing.Low : null, has ? swing.High : null);
        }).ToList();
    }

    // The first of each group against all the others.
    private IReadOnlyList<CrossScore> Cross(
        IReadOnlyList<string> presets, IReadOnlyList<Champion> champions,
        IReadOnlyDictionary<string, CharacterBuild> builds)
    {
        var firsts = presets
            .Select(p => Score.Rank(
                champions.Where(c => c.Preset == p), c => new Score(c.Stage, c.ClearMs), c => c.Build)[0])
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
                StringComparer.Ordinal))).ToList();
    }
}
