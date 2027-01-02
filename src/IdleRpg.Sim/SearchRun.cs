using System.Diagnostics;
using IdleRpg.Data;

namespace IdleRpg.Sim;

/// <summary>
/// How far a run is. The seconds left are a guess from the time taken so far. Builds counts the measurements made
/// in this sitting, one build against one enemy group each; Done is the whole run, in units of work.
/// </summary>
public sealed record SearchProgress(string Step, long Done, long Total, int? SecondsLeft, long Builds = 0, int Rejected = 0);

/// <summary>What a run came to. ElapsedMs adds up every sitting of a resumed run.</summary>
public sealed record SearchResult(
    string ContentVersion, string CodeVersion, SearchOptions Options, IReadOnlyList<SearchState> Searches,
    long ElapsedMs)
{
    /// <summary>The boards, once the run has been through its final round.</summary>
    public LeaderboardResults? Boards { get; init; }
}

/// <summary>
/// One run of the search from a data folder to a result folder: takes up a checkpoint, saves as it goes, and
/// saves again before leaving when it is stopped.
/// </summary>
public sealed class SearchRun
{
    public const string StopFile = "stop";

    private const int SaveEveryMs = 20_000;

    // Told at least once a second (task 51): the dashboard's light follows the count.
    private const int TellEveryMs = 800;

    // The final round saves and looks for a stop after this many measurements.
    private const int Chunk = 240;

    // A final measurement takes about as long as two of the search.
    private const int FinalWeight = 2;

    private readonly GameData _data;
    private readonly string _contentVersion;
    private readonly string _folder;

    public SearchRun(string dataFolder, string outFolder)
    {
        _data = GameData.Load(dataFolder);
        _names = ResultNames.Of(_data, dataFolder);
        _contentVersion = ContentVersion.Of(new FileContentSource(dataFolder));
        _folder = outFolder;
    }

    public GameData Data => _data;

    /// <summary>The units of work a run of these options counts, as its progress says them.</summary>
    public static long Units(GameData data, SearchOptions options) =>
        Searching(data, options) + (FinalWeight * Leaderboards.Expected(data, options));

    /// <summary>The measurements such a run may make, one build against one enemy group each.</summary>
    public static long Builds(GameData data, SearchOptions options) =>
        Searching(data, options) + Leaderboards.Expected(data, options);

    private static long Searching(GameData data, SearchOptions options) =>
        (long)(options.Presets?.Count ?? data.Stage.Presets.Count) * BuildSearch.TypesOf(data, options).Count
        * BuildSearch.LevelsOf(options).Sum(l => (long)BuildSearch.Budget(data, options, l));

    private readonly ResultNames _names;

    /// <summary>
    /// Throws OperationCanceledException when stopped, with everything up to the last whole step saved. A file
    /// named "stop" in the result folder stops it as the token does.
    /// </summary>
    public SearchResult Execute(
        SearchOptions options, bool restart = false, Action<SearchProgress>? progress = null,
        CancellationToken cancel = default, Action<IReadOnlyList<SearchState>>? after = null,
        HelpBroker? broker = null)
    {
        if (options.Seed is 0 or > SearchOptions.MaxSeed)
        {
            throw new ArgumentException($"A search seed is 1 to {SearchOptions.MaxSeed}.");
        }

        Directory.CreateDirectory(_folder);
        var stopFile = Path.Combine(_folder, StopFile);
        File.Delete(stopFile);

        var codeVersion = SearchCheckpoint.CodeVersion();
        var fingerprint = SearchCheckpoint.FingerprintOf(options, _contentVersion, codeVersion);
        var saved = restart ? null : SearchCheckpoint.Read(_folder);
        if (saved is not null && saved.Fingerprint != fingerprint)
        {
            throw new ArgumentException(
                $"The run saved in {_folder} was made with other data, code or settings ({saved.Fingerprint}; now "
                + $"{fingerprint}). Nothing was changed. Run again with --restart to start over.");
        }

        var search = new BuildSearch(_data) { Broker = broker };
        var states = saved is null ? search.States(options) : saved.States.Select(SearchCheckpoint.Restore).ToList();
        var before = saved?.ElapsedMs ?? 0;
        var clock = Stopwatch.StartNew();
        var wrote = 0L;
        var measured = new SortedDictionary<string, SavedScore>(
            saved?.Measured ?? new SortedDictionary<string, SavedScore>(), StringComparer.Ordinal);
        // What is saved of the search is only ever the last whole generation.
        var whole = Checkpoint();

        SearchCheckpoint Checkpoint() => new(
            SearchCheckpoint.CurrentFormat, fingerprint, before + clock.ElapsedMilliseconds,
            states.Select(SearchCheckpoint.Save).ToList(), measured);

        void SaveNow()
        {
            (whole with { ElapsedMs = before + clock.ElapsedMilliseconds }).Write(_folder);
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
            null, 500, 500);

        long Budget(SearchState s) => BuildSearch.Budget(_data, options, s.Level);
        var searching = states.Sum(Budget);
        var total = searching + (FinalWeight * Leaderboards.Expected(_data, options));
        var already = states.Sum(s => (long)s.Used) + (FinalWeight * (long)measured.Count);
        // Inside a generation the jobs done stand for its measurements, told every few seconds.
        var searched = states.Sum(s => (long)s.Used);
        var jobsAtGeneration = 0;
        var jobs = 0;
        var inSearch = true;
        // Measurements of this sitting, counted as each is made.
        long made = 0, madeFinal = 0;
        var finalAtStart = (long)measured.Count;
        var telling = new object();
        var told = 0L;
        var toldStep = "search";
        var toldDone = already;
        var queue = new WorkQueue(options.Threads, stop.Token, p => jobs = p.Done);

        // One at a time, and never less than was said before, whichever thread says it.
        void Tell(string step, long done)
        {
            lock (telling)
            {
                told = clock.ElapsedMilliseconds;
                toldStep = step;
                toldDone = Math.Max(toldDone, Math.Min(done, total));
                progress?.Invoke(Estimate(step, toldDone, total, toldDone - already, clock.Elapsed)
                    with { Builds = Interlocked.Read(ref made), Rejected = broker?.Rejected ?? 0 });
            }
        }

        using var beat = new Timer(
            _ =>
            {
                lock (telling)
                {
                    if (progress is null || toldStep == "done" || clock.ElapsedMilliseconds - told < TellEveryMs)
                    {
                        return;
                    }

                    Tell(toldStep, inSearch
                        ? Math.Min(searching, searched + jobs - jobsAtGeneration)
                        : searching + (FinalWeight * (finalAtStart + Interlocked.Read(ref madeFinal))));
                }
            },
            null, 200, 200);
        search.Measured = () => Interlocked.Increment(ref made);

        var scorer = new BuildScorer(_data);
        var final = new BalanceOptions(options.FinalFightSeed, 1, options.FinalFights, options.Threads)
        {
            MaxStage = options.MaxStage,
            Queue = queue,
        };

        // Measured before, in this sitting or an earlier one, is not measured again.
        IReadOnlyList<SavedScore> Measure(string step, IReadOnlyList<Job> jobs)
        {
            var keys = jobs.Select(j => $"{BuildGenerator.Key(j.Build)}|{j.Preset}").ToList();
            var missing = keys.Zip(jobs).DistinctBy(j => j.First).Where(j => !measured.ContainsKey(j.First)).ToList();
            foreach (var chunk in missing.Chunk(Chunk))
            {
                var scores = BuildSearch.MeasureAll(
                        scorer, final, chunk.Select(j => new HelpJob(j.Second.Build, j.Second.Preset)).ToList(), queue,
                        broker, () =>
                        {
                            Interlocked.Increment(ref made);
                            Interlocked.Increment(ref madeFinal);
                        })
                    .Select(s => new SavedScore(s.Stage, s.ClearMs))
                    .ToList();
                for (var i = 0; i < chunk.Length; i++)
                {
                    measured[chunk[i].First] = scores[i];
                }

                if (clock.ElapsedMilliseconds - wrote >= SaveEveryMs)
                {
                    SaveNow();
                }

                Tell(step, searching + (FinalWeight * (long)measured.Count));
                stop.Token.ThrowIfCancellationRequested();
            }

            return keys.Select(k => measured[k]).ToList();
        }

        try
        {
            Tell("search", already);
            search.Run(options, states, queue, all =>
            {
                whole = Checkpoint();
                if (clock.ElapsedMilliseconds - wrote >= SaveEveryMs)
                {
                    SaveNow();
                }

                // A search that stopped early counts in full.
                searched = all.Sum(s => s.Done ? Budget(s) : s.Used);
                jobsAtGeneration = jobs;
                Tell("search", searched);
                after?.Invoke(all);
                stop.Token.ThrowIfCancellationRequested();
            });
            inSearch = false;
            whole = Checkpoint();
            SaveNow();

            var result = new SearchResult(
                _contentVersion, codeVersion, options, states, before + clock.ElapsedMilliseconds);
            var boards = new Leaderboards(_data, Measure).Build(result) with { Names = _names };
            SaveNow();
            Tell("done", total);
            var elapsed = before + clock.ElapsedMilliseconds;
            return result with { ElapsedMs = elapsed, Boards = boards with { ElapsedMs = elapsed } };
        }
        catch (Exception e) when (Cancelled(e))
        {
            SaveNow();
            throw new OperationCanceledException();
        }
    }

    private static bool Cancelled(Exception e) => e is OperationCanceledException
        || (e is AggregateException all && all.Flatten().InnerExceptions.All(i => i is OperationCanceledException));

    private static SearchProgress Estimate(string step, long done, long total, long sinceStart, TimeSpan elapsed) =>
        new(step, done, total,
            // The first few say little: a guess made from them was out by hundreds of times.
            sinceStart <= 0 || done * 50 < total ? null : (int)(elapsed.TotalSeconds * (total - done) / sinceStart));
}
