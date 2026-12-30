using System.Diagnostics;
using IdleRpg.Data;

namespace IdleRpg.Sim;

/// <summary>How far a run is. The seconds left are a guess from the time taken so far.</summary>
public sealed record SearchProgress(string Step, long Done, long Total, int? SecondsLeft);

/// <summary>What a run came to. ElapsedMs adds up every sitting of a resumed run.</summary>
public sealed record SearchResult(
    string ContentVersion, string CodeVersion, SearchOptions Options, IReadOnlyList<SearchState> Searches,
    long ElapsedMs);

/// <summary>
/// One run of the search from a data folder to a result folder: takes up a checkpoint, saves as it goes, and
/// saves again before leaving when it is stopped.
/// </summary>
public sealed class SearchRun
{
    public const string StopFile = "stop";

    private const int SaveEveryMs = 20_000;

    private readonly GameData _data;
    private readonly string _contentVersion;
    private readonly string _folder;

    public SearchRun(string dataFolder, string outFolder)
    {
        _data = GameData.Load(dataFolder);
        _contentVersion = ContentVersion.Of(new FileContentSource(dataFolder));
        _folder = outFolder;
    }

    public GameData Data => _data;

    /// <summary>
    /// Throws OperationCanceledException when stopped, with everything up to the last whole step saved. A file
    /// named "stop" in the result folder stops it as the token does.
    /// </summary>
    public SearchResult Execute(
        SearchOptions options, bool restart = false, Action<SearchProgress>? progress = null,
        CancellationToken cancel = default, Action<IReadOnlyList<SearchState>>? after = null)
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

        var search = new BuildSearch(_data);
        var states = saved is null ? search.States(options) : saved.States.Select(SearchCheckpoint.Restore).ToList();
        var before = saved?.ElapsedMs ?? 0;
        var clock = Stopwatch.StartNew();
        var wrote = 0L;
        // What is saved is only ever the last whole step.
        var whole = Checkpoint();

        SearchCheckpoint Checkpoint() => new(
            SearchCheckpoint.CurrentFormat, fingerprint, before + clock.ElapsedMilliseconds,
            states.Select(SearchCheckpoint.Save).ToList(), new SortedDictionary<string, SavedScore>(StringComparer.Ordinal));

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

        var total = (long)options.Size.Budget * states.Count;
        var already = states.Sum(s => (long)s.Used);
        var queue = new WorkQueue(options.Threads, stop.Token);
        try
        {
            search.Run(options, states, queue, all =>
            {
                whole = Checkpoint();
                if (clock.ElapsedMilliseconds - wrote >= SaveEveryMs)
                {
                    whole.Write(_folder);
                    wrote = clock.ElapsedMilliseconds;
                }

                // A search that stopped early counts in full.
                var done = all.Sum(s => (long)(s.Done ? options.Size.Budget : s.Used));
                progress?.Invoke(Estimate("search", done, total, done - already, clock.Elapsed));
                after?.Invoke(all);
                stop.Token.ThrowIfCancellationRequested();
            });
        }
        catch (Exception e) when (Cancelled(e))
        {
            whole.Write(_folder);
            throw new OperationCanceledException();
        }

        whole.Write(_folder);
        return new SearchResult(
            _contentVersion, codeVersion, options, states, before + clock.ElapsedMilliseconds);
    }

    private static bool Cancelled(Exception e) => e is OperationCanceledException
        || (e is AggregateException all && all.Flatten().InnerExceptions.All(i => i is OperationCanceledException));

    private static SearchProgress Estimate(string step, long done, long total, long sinceStart, TimeSpan elapsed) =>
        new(step, done, total,
            sinceStart <= 0 ? null : (int)(elapsed.TotalSeconds * (total - done) / sinceStart));
}
