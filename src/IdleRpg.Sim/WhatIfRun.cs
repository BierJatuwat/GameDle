using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Sim;

/// <summary>How one what-if is made. Quick takes the best build of each line, full takes all four groups.</summary>
public sealed record WhatIfOptions(bool Full, ulong Seed, int Threads)
{
    public int Fights { get; init; } = 8;

    public int Blocks { get; init; } = 3;

    /// <summary>A difference that is not yet clear is measured on more blocks, up to this many.</summary>
    public int MostBlocks { get; init; } = 8;

    public int MaxStage { get; init; } = 100;

    public SearchSize Search { get; init; } = new("whatif", 500, 120, 2, 3, 5, 3, 8);

    public IReadOnlyList<string>? Presets { get; init; }

    public IReadOnlyList<string>? Lines { get; init; }

    public WhatIfRules Rules { get; init; } = WhatIfRules.Default;
}

/// <summary>Where a what-if has got to: what was measured and how far each search is.</summary>
public sealed record WhatIfCheckpoint(
    string Fingerprint, long ElapsedMs, SortedDictionary<string, SavedScore> Measured,
    List<SavedState>? After, List<SavedState>? Control)
{
    public const string FileName = "whatif-checkpoint.json";
}

/// <summary>
/// What drafted items would do (task 46): the best builds of an earlier search measured with the data as it is and
/// with the drafts over it, on the same fight seeds, and a search of each built around the items. Nothing of the
/// game's data is written.
/// </summary>
public sealed class WhatIfRun
{
    private const int SaveEveryMs = 20_000;

    private const ulong BlockStride = 100;

    private const int Chunk = 120;

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        WriteIndented = true,
        // Thai text reads as it is.
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly FileContentSource _source;
    private readonly GameData _before;
    private readonly string _folder;

    public WhatIfRun(string dataFolder, string outFolder)
    {
        _source = new FileContentSource(dataFolder);
        _before = GameData.Load(dataFolder);
        _folder = outFolder;
    }

    /// <summary>The drafts of a file: a list of { definition, numbers }.</summary>
    public static IReadOnlyList<ItemDraft> ReadDrafts(string json)
    {
        var drafts = JsonSerializer.Deserialize<List<ItemDraft>>(json, Json);
        return drafts is { Count: >= 1 and <= 5 }
            && drafts.All(d => d?.Definition is not null && d.Numbers is not null)
            ? drafts
            : throw new ArgumentException("A what-if takes 1 to 5 drafts, each with a definition and numbers.");
    }

    public static string DraftsHash(IReadOnlyList<ItemDraft> drafts) => Short(JsonSerializer.Serialize(drafts, Json));

    // ---- one side: a data and everything built from it ----

    private sealed class Side
    {
        public Side(GameData data, string tag)
        {
            Data = data;
            Tag = tag;
            Generator = new BuildGenerator(data);
            Scorer = new BuildScorer(data);
        }

        public GameData Data { get; }

        public string Tag { get; }

        public BuildGenerator Generator { get; }

        public BuildScorer Scorer { get; }
    }

    /// <summary>A build as one side takes it.</summary>
    private sealed record Arrangement(Side Side, CharacterBuild Build, string Preset);

    /// <summary>One line against one group, with every arrangement it has on each side.</summary>
    private sealed class Subject
    {
        public required string Line { get; init; }

        public required string Preset { get; init; }

        public required CharacterBuild Champion { get; init; }

        public required bool Wore { get; init; }

        public required IReadOnlyList<string> Items { get; init; }

        public List<Arrangement> Before { get; } = new();

        public List<Arrangement> After { get; } = new();

        public Arrangement? PutOnBefore { get; set; }

        public Arrangement? PutOn { get; set; }

        /// <summary>The ways there are of doing without the item, on the draft's side.</summary>
        public List<Arrangement> Without { get; } = new();

        public Arrangement? Found { get; set; }

        public Arrangement? Control { get; set; }

        public string? Note { get; set; }
    }

    /// <summary>
    /// Throws ArgumentException or GameDataException for drafts that cannot be tried, and
    /// OperationCanceledException when stopped, with its place saved.
    /// </summary>
    public WhatIfResults Execute(
        string baseFolder, IReadOnlyList<ItemDraft> drafts, WhatIfOptions options,
        Action<SearchProgress>? progress = null, CancellationToken cancel = default)
    {
        var clock = Stopwatch.StartNew();
        var found = ReadBase(baseFolder);
        var contentVersion = ContentVersion.Of(_source);
        var codeVersion = SearchCheckpoint.CodeVersion();
        var draftsHash = DraftsHash(drafts);
        var after = new Side(GameData.Load(new ItemDraftContent(_source, drafts)), "after");
        var before = new Side(_before, "before");
        var items = drafts.Select(d => d.Definition["id"]!.ToString()).Distinct(StringComparer.Ordinal)
            .Select(id => new WhatIfItem(id, after.Data.Items.Find(id)!.Name, _before.Items.Find(id) is null))
            .ToList();

        Directory.CreateDirectory(_folder);
        var stopFile = Path.Combine(_folder, SearchRun.StopFile);
        File.Delete(stopFile);
        var fingerprint = Short(JsonSerializer.Serialize(
            new
            {
                contentVersion, codeVersion, draftsHash, options.Full, options.Seed, options.Fights, options.Blocks,
                options.MostBlocks, options.MaxStage, options.Search, options.Presets, options.Lines,
                Base = found.Results.ContentVersion + found.Results.Seed,
            },
            Json));
        var saved = ReadCheckpoint();
        if (saved is not null && saved.Fingerprint != fingerprint)
        {
            saved = null;
        }

        var measured = new SortedDictionary<string, SavedScore>(
            saved?.Measured ?? new SortedDictionary<string, SavedScore>(), StringComparer.Ordinal);
        var earlier = saved?.ElapsedMs ?? 0;
        var afterSaved = saved?.After;
        var controlSaved = saved?.Control;
        var wrote = 0L;

        void Save(bool now = false)
        {
            if (!now && clock.ElapsedMilliseconds - wrote < SaveEveryMs)
            {
                return;
            }

            var path = Path.Combine(_folder, WhatIfCheckpoint.FileName);
            File.WriteAllText(path + ".new", JsonSerializer.Serialize(
                new WhatIfCheckpoint(
                    fingerprint, earlier + clock.ElapsedMilliseconds, measured, afterSaved, controlSaved),
                Json));
            File.Move(path + ".new", path, overwrite: true);
            wrote = clock.ElapsedMilliseconds;
        }

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        using var watch = new Timer(
            _ =>
            {
                if (File.Exists(stopFile))
                {
                    stop.Cancel();
                }
            },
            null, 300, 300);
        var queue = new WorkQueue(options.Threads, stop.Token);

        // Measured in this sitting or an earlier one is not measured again.
        void Measure(IReadOnlyList<(Arrangement What, int Block)> wanted)
        {
            var missing = wanted.DistinctBy(w => Key(w.What, w.Block))
                .Where(w => !measured.ContainsKey(Key(w.What, w.Block)))
                .ToList();
            foreach (var chunk in missing.Chunk(Chunk))
            {
                var scores = queue.Add(chunk.Length, i =>
                {
                    var (what, block) = chunk[i];
                    var fights = new BalanceOptions(
                        FightSeed(options, block), 1, options.Fights, options.Threads)
                    {
                        Quick = true,
                        MaxStage = options.MaxStage,
                        Queue = queue,
                    };
                    var score = what.Side.Scorer.Measure(fights, what.Side.Scorer.Party(what.Build), what.Preset);
                    return new SavedScore(score.Stage, score.ClearMs);
                }).GetAwaiter().GetResult();
                for (var i = 0; i < chunk.Length; i++)
                {
                    measured[Key(chunk[i].What, chunk[i].Block)] = scores[i];
                }

                Save();
                stop.Token.ThrowIfCancellationRequested();
            }
        }

        void Tell(string step, long done, long total) =>
            progress?.Invoke(new SearchProgress(step, Math.Min(done, total), total, null));

        try
        {
            var skipped = new List<string>();
            var ids = items.Select(i => i.Id).ToList();
            var subjects = Subjects(found, options, before, after, ids, skipped);
            var steps = options.Full ? 5 : 3;
            Tell("builds", 0, steps);

            // The arrangements there are without any search.
            Measure(Blocks(subjects.SelectMany(s => s.Before.Concat(s.After).Concat(s.Without)), options.Blocks));
            Tell("builds", 1, steps);

            if (options.Full)
            {
                var existing = items.Where(i => !i.New).Select(i => i.Id).ToList();
                var presets = subjects.Select(s => s.Preset).Distinct().ToList();
                var lines = subjects.Select(s => s.Line).Distinct().ToList();

                List<Subject> searched = subjects;
                var afterStates = Search(
                    after, ids, searched.Select(s => (s.Preset, (s.PutOn ?? s.After[0]).Build)).ToList(),
                    presets, lines, options, queue, afterSaved, states =>
                    {
                        afterSaved = states;
                        Save();
                        stop.Token.ThrowIfCancellationRequested();
                    });
                Tell("search", 2, steps);
                var controlStates = Search(
                    before, existing, searched.Select(s => (s.Preset, (s.PutOnBefore ?? s.Before[0]).Build)).ToList(),
                    presets, lines, options, queue, controlSaved, states =>
                    {
                        controlSaved = states;
                        Save();
                        stop.Token.ThrowIfCancellationRequested();
                    });
                Tell("control", 3, steps);
                Save(now: true);

                foreach (var subject in subjects)
                {
                    if (Best(afterStates, subject) is { } best)
                    {
                        subject.Found = new Arrangement(after, best, subject.Preset);
                        subject.After.Add(subject.Found);
                    }

                    if (Best(controlStates, subject) is { } control)
                    {
                        subject.Control = new Arrangement(before, control, subject.Preset);
                        subject.Before.Add(subject.Control);
                        // What there was to be had before is still to be had: without this a free search on one
                        // side only would make the item look like a loss.
                        if (Fit(after, control) is { } kept)
                        {
                            var same = new Arrangement(after, kept, subject.Preset);
                            subject.After.Add(same);
                            if (!kept.Equipment.Values.Any(p => ids.Contains(p.DefId)))
                            {
                                subject.Without.Add(same);
                            }
                        }
                    }
                }

                Measure(Blocks(subjects.SelectMany(s => s.Before.Concat(s.After)), options.Blocks));
                Tell("compare", 4, steps);
            }

            // A difference the first blocks cannot call gets more of them.
            var used = subjects.ToDictionary(s => s, _ => options.Blocks);
            while (subjects.Where(s => used[s] < options.MostBlocks
                && Change(s, used[s], measured).Verdict == WhatIfMath.Unsure).ToList() is { Count: > 0 } unclear)
            {
                foreach (var subject in unclear)
                {
                    used[subject]++;
                }

                Measure(unclear
                    .SelectMany(s => s.Before.Concat(s.After).Select(a => (What: a, Block: used[s] - 1)))
                    .ToList());
            }

            // Whether a line wants the item asks for the same blocks of the builds without it.
            Measure(subjects
                .SelectMany(s => s.Without.SelectMany(w => Enumerable.Range(0, used[s]).Select(b => (What: w, Block: b))))
                .ToList());

            var rows = subjects.Select(s => Row(s, used[s], measured)).ToList();
            var newBuilds = NewBuilds(subjects, used, measured, options, queue);
            var parts = items.Count > 1
                ? Parts(found, options, before, items, drafts, Measure, measured)
                : new List<WhatIfPart>();

            var result = Summarise(
                options, items, draftsHash, contentVersion, codeVersion, found.Results.ContentVersion, rows,
                newBuilds, parts, skipped, subjects, used, measured, earlier + clock.ElapsedMilliseconds);
            var path = Path.Combine(_folder, WhatIfResults.FileName);
            File.WriteAllText(path + ".new", JsonSerializer.Serialize(result, Json));
            File.Move(path + ".new", path, overwrite: true);
            WriteBuilds(subjects, newBuilds);
            Save(now: true);
            Tell("done", steps, steps);
            return result;
        }
        catch (Exception e) when (e is OperationCanceledException
            || (e is AggregateException all && all.Flatten().InnerExceptions.All(i => i is OperationCanceledException)))
        {
            Save(now: true);
            throw new OperationCanceledException();
        }
    }

    private static ulong FightSeed(WhatIfOptions options, int block) =>
        new SearchOptions(options.Search, options.Seed, 1).FinalFightSeed + ((ulong)block * BlockStride);

    private static string Key(Arrangement what, int block) =>
        $"{what.Side.Tag}|{BuildGenerator.Key(what.Build)}|{what.Preset}|{block}";

    private static List<(Arrangement, int)> Blocks(IEnumerable<Arrangement?> of, int blocks) => of
        .OfType<Arrangement>()
        .SelectMany(a => Enumerable.Range(0, blocks).Select(b => (a, b)))
        .ToList();

    private static string Short(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant()[..12];

    private WhatIfCheckpoint? ReadCheckpoint()
    {
        var path = Path.Combine(_folder, WhatIfCheckpoint.FileName);
        try
        {
            return File.Exists(path)
                ? JsonSerializer.Deserialize<WhatIfCheckpoint>(File.ReadAllText(path), Json)
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed record Base(LeaderboardResults Results, IReadOnlyDictionary<string, CharacterBuild> Builds);

    private static Base ReadBase(string folder)
    {
        var path = Path.Combine(folder, LeaderboardReport.ResultsFile);
        if (!File.Exists(path))
        {
            throw new ArgumentException($"There is no search result in {folder}. Run a search first.");
        }

        LeaderboardResults? results;
        try
        {
            results = JsonSerializer.Deserialize<LeaderboardResults>(
                File.ReadAllText(path), new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        }
        catch (JsonException e)
        {
            throw new ArgumentException($"{path} cannot be read: {e.Message}");
        }

        if (results is null || !LeaderboardResults.Readable(results.Format))
        {
            throw new ArgumentException($"{path} is of another format. Run a new search.");
        }

        var builds = results.Champions.Select(c => c.Build).Distinct(StringComparer.Ordinal).ToDictionary(
            name => name,
            name => BuildJson.Read(File.ReadAllText(Path.Combine(folder, "builds", Path.GetFileName(name) + ".json"))),
            StringComparer.Ordinal);
        return new Base(results, builds);
    }

    // The best build of each line: against every group for a full run, against its best group for a quick one.
    private List<Subject> Subjects(
        Base found, WhatIfOptions options, Side before, Side after, IReadOnlyList<string> ids, List<string> skipped)
    {
        var companions = BuildGenerator.Companions(_before.Companions)
            .ToDictionary(BuildScorer.Label, c => c, StringComparer.Ordinal);
        // Of a run over several levels, the champions of the highest level there is.
        var champions = found.Results.Champions
            .Where(c => c.Level == LevelStep.Top.CharacterLevel)
            .Where(c => options.Presets?.Contains(c.Preset) != false)
            .Where(c => options.Lines?.Contains(c.Line) != false)
            .ToList();
        if (!options.Full)
        {
            champions = champions.GroupBy(c => c.Line)
                .Select(g => g.OrderByDescending(c => c.Stage).ThenBy(c => c.ClearMs ?? int.MaxValue)
                    .ThenBy(c => c.Preset, StringComparer.Ordinal).First())
                .ToList();
        }

        var subjects = new List<Subject>();
        foreach (var champion in champions.OrderBy(c => c.Line, StringComparer.Ordinal)
            .ThenBy(c => c.Preset, StringComparer.Ordinal))
        {
            if (!companions.TryGetValue(champion.Companion, out var companion))
            {
                skipped.Add($"{champion.Line} ({champion.Preset}): คู่หูของ build ไม่มีในเกมแล้ว");
                continue;
            }

            var build = found.Builds[champion.Build] with { Companion = companion };
            var wore = build.Equipment.Values.Any(p => ids.Contains(p.DefId));
            var subject = new Subject
            {
                // A file of format 2 names a line after two classes; the build may have more.
                Line = BuildLines.Of(_before.ClassStats.Order, build.ClassLevels),
                Preset = champion.Preset,
                Champion = build,
                Wore = wore,
                Items = ids,
            };

            if (Legal(before, build))
            {
                subject.Before.Add(new Arrangement(before, build, champion.Preset));
            }
            else
            {
                skipped.Add($"{champion.Line} ({champion.Preset}): build เดิมผิดกติกาของข้อมูลปัจจุบัน");
                continue;
            }

            // The champion as the draft leaves it, worn pieces rebuilt where the draft changed their lines.
            var drafted = wore ? Fit(after, Wear(after.Data, build, ids, onlyWorn: true)) : Fit(after, build);
            if (drafted is not null)
            {
                subject.After.Add(new Arrangement(after, drafted, champion.Preset));
            }

            if (wore)
            {
                subject.PutOnBefore = subject.Before[0];
                subject.PutOn = drafted is null ? null : subject.After[0];
                if (Fit(after, TakeOff(build, ids)) is { } bare)
                {
                    subject.Without.Add(new Arrangement(after, bare, champion.Preset));
                }

                // Another piece in its place, as other champions wear one there.
                foreach (var other in Others(found, build, ids))
                {
                    if (Fit(before, other) is { } old && Fit(after, other) is { } now)
                    {
                        var way = new Arrangement(after, now, champion.Preset);
                        subject.Before.Add(new Arrangement(before, old, champion.Preset));
                        subject.After.Add(way);
                        subject.Without.Add(way);
                    }
                }
            }
            else
            {
                subject.Without.AddRange(subject.After);
                if (Fit(after, Wear(after.Data, build, ids, onlyWorn: false)) is { } swapped
                    && swapped.Equipment.Values.Any(p => ids.Contains(p.DefId)))
                {
                    subject.PutOn = new Arrangement(after, swapped, champion.Preset);
                    subject.After.Add(subject.PutOn);
                }
                else
                {
                    subject.Note = "ใส่เลยไม่ได้ ต้องจัด build ใหม่";
                }

                // The same change of pieces at the values there were, when the item was in the game.
                var there = ids.Where(id => before.Data.Items.Find(id) is not null).ToList();
                if (there.Count > 0 && Fit(before, Wear(before.Data, build, there, onlyWorn: false)) is { } old)
                {
                    subject.PutOnBefore = new Arrangement(before, old, champion.Preset);
                    subject.Before.Add(subject.PutOnBefore);
                }
            }

            subjects.Add(subject);
        }

        return subjects;
    }

    // A build at this side's rules, its skills equipped again when what it equipped no longer fits.
    private static CharacterBuild? Fit(Side side, CharacterBuild build) => Legal(side, build)
        ? build
        : side.Generator.Settle(new Pcg32(1, 46), build, build.Loadout) is { } settled
            ? settled with { Companion = build.Companion }
            : null;

    private static bool Legal(Side side, CharacterBuild build)
    {
        try
        {
            return side.Generator.Problems(build).Count == 0
                && side.Generator.Problems(ItemRolls.With(side.Data.Items, build, RollMode.Low)).Count == 0;
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or KeyNotFoundException)
        {
            return false;
        }
    }

    // The items at their middle values: in the places that hold them, or put where they go.
    private static CharacterBuild Wear(GameData data, CharacterBuild build, IReadOnlyList<string> ids, bool onlyWorn)
    {
        var worn = new Dictionary<string, ItemInstance>(build.Equipment, StringComparer.Ordinal);
        foreach (var id in ids)
        {
            if (data.Items.Find(id) is not { } item)
            {
                continue;
            }

            var holding = worn.Where(p => p.Value.DefId == id).Select(p => p.Key).ToList();
            if (onlyWorn || holding.Count > 0)
            {
                foreach (var key in holding)
                {
                    worn[key] = Piece(data, item, key);
                }

                continue;
            }

            var position = Wearing.Positions(data.Items)
                .Where(p => p.Slot.Id == item.Slot || p.Key == item.Slot || p.Key.StartsWith(item.Slot + ":", StringComparison.Ordinal))
                .Select(p => p.Key)
                // A place taken by another of the items is left to it.
                .FirstOrDefault(k => !worn.TryGetValue(k, out var there) || !ids.Contains(there.DefId));
            if (position is not null)
            {
                worn[position] = Piece(data, item, position);
            }
        }

        return build with { Equipment = worn };
    }

    private static ItemInstance Piece(GameData data, ItemDef item, string key)
    {
        const int middle = ItemInstance.Positions / 2;
        var rolled = data.Items.Kinds.First(k => k.Id == item.Kind).RollByTier;
        var tier = rolled ? data.Items.Tiers.Max(t => t.Rows) : 0;
        var rows = rolled ? item.Rows.Take(tier) : item.Rows;
        return new ItemInstance("whatif-" + key.Replace(':', '-'), item.Id)
        {
            Tier = tier,
            Base = item.Base.Select(_ => middle).ToList(),
            Rows = rows.Select(r => new ItemRowRoll(r.Id, middle)).ToList(),
        };
    }

    private static CharacterBuild TakeOff(CharacterBuild build, IReadOnlyList<string> ids) => build with
    {
        Equipment = build.Equipment.Where(p => !ids.Contains(p.Value.DefId))
            .ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal),
    };

    private const int Alternatives = 3;

    // The build with the pieces most champions wear where it wears the item, one at a time.
    private static IEnumerable<CharacterBuild> Others(Base found, CharacterBuild build, IReadOnlyList<string> ids)
    {
        var key = build.Equipment.Where(p => ids.Contains(p.Value.DefId)).Select(p => p.Key)
            .Order(StringComparer.Ordinal).First();
        var worn = build.Equipment.Values.Select(p => p.DefId).ToHashSet(StringComparer.Ordinal);
        return found.Builds.OrderBy(b => b.Key, StringComparer.Ordinal)
            .Select(b => b.Value.Equipment.TryGetValue(key, out var piece) ? piece : null)
            .Where(p => p is not null && !ids.Contains(p.DefId) && !worn.Contains(p.DefId))
            .GroupBy(p => p!.DefId, StringComparer.Ordinal)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key, StringComparer.Ordinal)
            .Take(Alternatives)
            .Select(g => build with
            {
                Equipment = new Dictionary<string, ItemInstance>(build.Equipment, StringComparer.Ordinal)
                {
                    [key] = g.First()!,
                },
            })
            .ToList();
    }

    // A search around the given items, from the builds there are, with a companion as the champions have.
    private static List<SavedState> Search(
        Side side, IReadOnlyList<string> required, IReadOnlyList<(string Preset, CharacterBuild Build)> start,
        IReadOnlyList<string> presets, IReadOnlyList<string> lines, WhatIfOptions options, WorkQueue queue,
        List<SavedState>? saved, Action<List<SavedState>> between)
    {
        var search = new BuildSearch(side.Data);
        var settings = new SearchOptions(options.Search, options.Seed, options.Threads)
        {
            Presets = presets,
            Lines = lines,
            CompanionTypes = new[] { BuildSearch.AnyType },
            Required = required,
            Start = start.Select(s => s.Build).DistinctBy(BuildGenerator.Key).ToList(),
            MaxStage = options.MaxStage,
            ScreenFights = Math.Min(5, options.Fights),
            KeepFights = options.Fights,
        };
        var states = saved?.Select(SearchCheckpoint.Restore).ToList()
            ?? search.States(settings).ToList();
        search.Run(settings, states, queue, all => between(all.Select(SearchCheckpoint.Save).ToList()));
        return states.Select(SearchCheckpoint.Save).ToList();
    }

    private static CharacterBuild? Best(IReadOnlyList<SavedState> states, Subject subject) =>
        states.Where(s => s.Preset == subject.Preset)
            .SelectMany(s => s.Kept.TryGetValue(subject.Line, out var kept) ? kept.Take(1) : Enumerable.Empty<SavedFound>())
            .Select(f => BuildJson.Read(f.Build))
            .FirstOrDefault();

    // ---- reading the measurements ----

    private static int[] Stages(Arrangement what, int blocks, IReadOnlyDictionary<string, SavedScore> measured) =>
        Enumerable.Range(0, blocks).Select(b => measured[Key(what, b)].Stage).ToArray();

    // The arrangement with the most stages over the blocks; the first of equals.
    private static (Arrangement What, int[] Stages)? Top(
        IEnumerable<Arrangement?> of, int blocks, IReadOnlyDictionary<string, SavedScore> measured)
    {
        (Arrangement, int[])? top = null;
        foreach (var what in of.OfType<Arrangement>())
        {
            var stages = Stages(what, blocks, measured);
            if (top is null || stages.Sum() > top.Value.Item2.Sum())
            {
                top = (what, stages);
            }
        }

        return top;
    }

    private static WhatIfChange Between(int[] before, int[] after) =>
        WhatIfMath.Judge(before.Zip(after, (b, a) => a - b).ToList());

    private static decimal Mean(int[] stages) => decimal.Round((decimal)stages.Sum() / stages.Length, 1);

    private static WhatIfChange Change(
        Subject subject, int blocks, IReadOnlyDictionary<string, SavedScore> measured)
    {
        var before = Top(subject.Before, blocks, measured)!.Value;
        return Top(subject.After, blocks, measured) is { } after
            ? Between(before.Stages, after.Stages)
            : new WhatIfChange(-Mean(before.Stages), WhatIfMath.Down);
    }

    private static bool HasItem(CharacterBuild build, Subject subject) =>
        build.Equipment.Values.Any(p => subject.Items.Contains(p.DefId));

    private static WhatIfLine Row(Subject subject, int blocks, IReadOnlyDictionary<string, SavedScore> measured)
    {
        var now = Top(subject.Before, blocks, measured)!.Value;
        var after = Top(subject.After, blocks, measured);
        var putOn = subject.PutOn is { } p ? Stages(p, blocks, measured) : null;
        var putOnBefore = subject.PutOnBefore is { } pb ? Stages(pb, blocks, measured) : now.Stages;
        var rearranged = Top(new[] { subject.PutOn, subject.Found }, blocks, measured);

        // It wants the item when the best that wears it beats the best that does not. A build searched for around
        // the item counts only against one searched for without it.
        var searchedWithout = subject.Control is { } c && !HasItem(c.Build, subject);
        var with = Top(new[] { subject.PutOn, searchedWithout ? subject.Found : null }, blocks, measured);
        var without = Top(subject.Without, blocks, measured)?.Stages ?? now.Stages;
        // It also wants it when the draft lifts the line and the build that does the lifting wears the item: an
        // item that can only be had by building around it is wanted too.
        var change = Change(subject, blocks, measured);
        var lifted = change.Verdict == WhatIfMath.Up && after is { } top && HasItem(top.What.Build, subject) ? after : null;
        var wants = new[] { with, lifted }.Any(w => w is { } holding
            && Between(without, holding.Stages).Verdict == WhatIfMath.Up);

        return new WhatIfLine(
            subject.Line, subject.Preset, subject.Champion.Name, subject.Wore, Mean(now.Stages),
            putOn is null ? null : Mean(putOn),
            subject.Found is null || rearranged is null ? null : Mean(rearranged.Value.Stages),
            after is { } best ? Mean(best.Stages) : 0,
            change,
            putOn is null ? null : Between(putOnBefore, putOn),
            wants, subject.Note)
        {
            File = Shown(subject) is null ? null : BuildName(subject),
        };
    }

    // Builds around the item that beat the search made on the data before, not only the old champion.
    private static List<WhatIfBuild> NewBuilds(
        IReadOnlyList<Subject> subjects, IReadOnlyDictionary<Subject, int> used,
        IReadOnlyDictionary<string, SavedScore> measured, WhatIfOptions options, WorkQueue queue)
    {
        var winners = subjects
            .Where(s => s.Found is not null
                && BuildGenerator.Key(s.Found.Build) != BuildGenerator.Key((s.PutOn ?? s.Before[0]).Build))
            .Select(s => (
                Subject: s,
                Stages: Stages(s.Found!, used[s], measured),
                Control: Top(s.Before, used[s], measured)!.Value.Stages))
            .Where(x => Between(x.Control, x.Stages).Verdict == WhatIfMath.Up)
            .ToList();
        const int throws = 8;
        var fights = new BalanceOptions(FightSeed(options, 0), 1, options.Fights, options.Threads)
        {
            Quick = true,
            MaxStage = options.MaxStage,
            Queue = queue,
        };
        var spreads = queue.Add(winners.Count * throws, i =>
        {
            var found = winners[i / throws].Subject.Found!;
            var thrown = ItemRolls.With(
                found.Side.Data.Items, found.Build, RollMode.Seeded, FightSeed(options, 0) + (ulong)(i % throws));
            return found.Side.Scorer.Measure(fights, found.Side.Scorer.Party(thrown), found.Preset).Stage;
        }).GetAwaiter().GetResult();

        return winners.Select((x, i) =>
        {
            var stages = spreads.Skip(i * throws).Take(throws).ToList();
            return new WhatIfBuild(
                x.Subject.Line, x.Subject.Preset, x.Subject.Found!.Build.Name, Mean(x.Stages), Mean(x.Control),
                stages.Min(), decimal.Round((decimal)stages.Sum() / throws, 1), stages.Max(),
                Differences(x.Subject.Found.Side.Data.Combat.Progression, x.Subject.Champion, x.Subject.Found.Build));
        }).ToList();
    }

    private static List<string> Differences(ProgressionConfig rules, CharacterBuild old, CharacterBuild now)
    {
        var differences = new List<string>();
        string Classes(CharacterBuild b) => string.Join(" / ", b.ClassLevels.GroupBy(c => c)
            .OrderBy(g => rules.OrderOf(g.Key)).Select(g => $"{g.Key} {g.Count()}"));
        if (Classes(old) != Classes(now))
        {
            differences.Add($"เลเวลคลาส: {Classes(old)} → {Classes(now)}");
        }

        var was = old.Loadout.Select(l => l.SkillId).ToHashSet(StringComparer.Ordinal);
        var has = now.Loadout.Select(l => l.SkillId).ToHashSet(StringComparer.Ordinal);
        if (!was.SetEquals(has))
        {
            differences.Add("สกิล: "
                + string.Join(' ', has.Except(was).Order(StringComparer.Ordinal).Select(s => "+" + s)
                    .Concat(was.Except(has).Order(StringComparer.Ordinal).Select(s => "−" + s))));
        }

        var stats = Enum.GetValues<StatId>().Where(s => old.Stats.Of(s) != now.Stats.Of(s)).ToList();
        if (stats.Count > 0)
        {
            differences.Add("stat: " + string.Join(' ', stats.Select(s =>
                $"{s.ToString().ToUpperInvariant()} {old.Stats.Of(s)}→{now.Stats.Of(s)}")));
        }

        foreach (var key in old.Equipment.Keys.Union(now.Equipment.Keys).Order(StringComparer.Ordinal))
        {
            var from = old.Equipment.TryGetValue(key, out var a) ? a.DefId : "ว่าง";
            var to = now.Equipment.TryGetValue(key, out var b) ? b.DefId : "ว่าง";
            if (from != to)
            {
                differences.Add($"{key}: {from} → {to}");
            }
        }

        return differences;
    }

    // Each item alone over the builds there are, to tell which of them the change comes from.
    private List<WhatIfPart> Parts(
        Base found, WhatIfOptions options, Side before, IReadOnlyList<WhatIfItem> items,
        IReadOnlyList<ItemDraft> drafts, Action<IReadOnlyList<(Arrangement, int)>> measure,
        IReadOnlyDictionary<string, SavedScore> measured)
    {
        var quick = options with { Full = false };
        return items.Select(item =>
        {
            var alone = drafts.Where(d => d.Definition["id"]!.ToString() == item.Id).ToList();
            var side = new Side(GameData.Load(new ItemDraftContent(_source, alone)), "after:" + item.Id);
            var subjects = Subjects(found, quick, before, side, new[] { item.Id }, new List<string>());
            measure(Blocks(subjects.SelectMany(s => s.Before.Concat(s.After).Concat(s.Without)), options.Blocks));
            var rows = subjects.Select(s => Row(s, options.Blocks, measured)).ToList();
            return new WhatIfPart(
                item.Id,
                WhatIfMath.Overall(
                    rows.Count(r => r.Change.Verdict == WhatIfMath.Up),
                    rows.Count(r => r.Change.Verdict == WhatIfMath.Down)),
                rows.Count == 0 ? 0 : decimal.Round(rows.Sum(r => r.Change.Stages) / rows.Count, 1),
                rows.Count(r => r.Wants), rows.Count);
        }).ToList();
    }

    private static WhatIfResults Summarise(
        WhatIfOptions options, IReadOnlyList<WhatIfItem> items, string drafts, string contentVersion,
        string codeVersion, string baseVersion, IReadOnlyList<WhatIfLine> rows,
        IReadOnlyList<WhatIfBuild> newBuilds, IReadOnlyList<WhatIfPart> parts, IReadOnlyList<string> skipped,
        IReadOnlyList<Subject> subjects, IReadOnlyDictionary<Subject, int> used,
        IReadOnlyDictionary<string, SavedScore> measured, long elapsed)
    {
        var lines = rows.GroupBy(r => r.Line).ToList();
        var want = lines.Count(g => g.Any(r => r.Wants));
        var verdict = WhatIfMath.Overall(
            rows.Count(r => r.Change.Verdict == WhatIfMath.Up),
            rows.Count(r => r.Change.Verdict == WhatIfMath.Down));
        var ceiling = subjects.Any(s => s.Before.Concat(s.After)
            .Any(a => Stages(a, used[s], measured).Any(v => v >= options.MaxStage)));

        // The line that moves most is named.
        var most = rows.OrderByDescending(r => Math.Abs(r.Change.Stages)).ThenBy(r => r.Line, StringComparer.Ordinal)
            .FirstOrDefault(r => r.Change.Verdict is WhatIfMath.Up or WhatIfMath.Down);
        var summary = new StringBuilder();
        if (most is null)
        {
            summary.Append(rows.Any(r => r.Change.Verdict == WhatIfMath.Unsure)
                ? "ยังไม่แน่ใจว่าต่างหรือไม่"
                : "ไม่ต่างจากเดิมทุกสาย");
        }
        else
        {
            var subject = subjects.First(s => s.Line == most.Line && s.Preset == most.Preset);
            var putOn = most.PutOnChange;
            summary.Append(CultureInfo.InvariantCulture, $"สาย {most.Line} ");
            if (putOn is not null && subject.PutOn is not null)
            {
                // The two numbers as the table has them, so that the sentence adds up with it.
                var was = subject.PutOnBefore is { } pb ? Mean(Stages(pb, used[subject], measured)) : most.Now;
                summary.Append(CultureInfo.InvariantCulture,
                    $"ใส่แล้วได้ {Signed(most.PutOn!.Value - was)} ด่าน ({was:0.#} → {most.PutOn:0.#})");
                if (most.Rearranged is { } r)
                {
                    summary.Append(CultureInfo.InvariantCulture, $" ถ้าจัด build ใหม่ได้ {Signed(r - most.Now)}");
                }
            }
            else
            {
                summary.Append(CultureInfo.InvariantCulture,
                    $"ได้ {Signed(most.Change.Stages)} ด่าน ({most.Now:0.#} → {most.After:0.#})");
            }
        }

        summary.Append(CultureInfo.InvariantCulture, $" · {want} จาก {lines.Count} สายอยากใช้ชิ้นนี้");

        var clear = rows.Where(r => r.Change.Verdict is WhatIfMath.Up or WhatIfMath.Down)
            .Select(r => Math.Abs(r.Change.Stages))
            .ToList();
        return new WhatIfResults(
            WhatIfResults.CurrentFormat, "The strongest found, not the strongest there is.",
            options.Full ? "full" : "quick", items, drafts, contentVersion, codeVersion, baseVersion,
            baseVersion != contentVersion, options.Seed, options.Fights, options.Blocks, verdict, summary.ToString(),
            want, lines.Count, WhatIfMath.Warnings(options.Rules, rows, want, lines.Count, ceiling), options.Rules,
            rows,
            rows.GroupBy(r => r.Preset).Select(g => new WhatIfPreset(
                g.Key, decimal.Round(g.Sum(r => r.Change.Stages) / g.Count(), 1),
                g.Count(r => r.Change.Verdict == WhatIfMath.Up), g.Count(r => r.Change.Verdict == WhatIfMath.Down)))
                .OrderBy(p => p.Preset, StringComparer.Ordinal)
                .ToList(),
            newBuilds, parts, skipped, clear.Count == 0 ? WhatIfMath.Least : clear.Min(), elapsed, options.Threads)
        {
            Averages = lines.OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => new WhatIfAverage(
                g.Key, Average(g.Select(r => r.Now))!.Value, Average(g.Where(r => r.PutOn != null).Select(r => r.PutOn!.Value)),
                Average(g.Where(r => r.Rearranged != null).Select(r => r.Rearranged!.Value)),
                Average(g.Select(r => r.After))!.Value, g.Any(r => r.Wants))).ToList(),
        };
    }

    private static decimal? Average(IEnumerable<decimal> values) =>
        values.ToList() is { Count: > 0 } list ? decimal.Round(list.Sum() / list.Count, 1) : null;

    private static string Signed(decimal stages) =>
        stages.ToString("+0.#;-0.#;0", CultureInfo.InvariantCulture);

    // The builds a fight can be watched with, as the search writes its own.
    private void WriteBuilds(IReadOnlyList<Subject> subjects, IReadOnlyList<WhatIfBuild> newBuilds)
    {
        var folder = Path.Combine(_folder, "builds");
        Directory.CreateDirectory(folder);
        foreach (var subject in subjects)
        {
            var shown = Shown(subject)?.Build;
            if (shown is null)
            {
                continue;
            }

            File.WriteAllText(Path.Combine(folder, BuildName(subject) + ".json"), BuildJson.Write(shown));
        }
    }

    private static Arrangement? Shown(Subject subject) =>
        subject.Found ?? subject.PutOn ?? subject.After.FirstOrDefault();

    private static string BuildName(Subject subject) => new(
        $"{subject.Line}-{subject.Preset}".Select(c => char.IsAsciiLetterOrDigit(c) ? c : '-').ToArray());
}
