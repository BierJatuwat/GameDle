namespace IdleRpg.Sim;

/// <summary>How far a report is. Total grows while studies that wait for others are still to be queued.</summary>
public readonly record struct BalanceProgress(int Done, int Total, string? Finished);

/// <summary>
/// The one queue every study's work goes through, so no core waits while there is anything to do.
/// Results come back in the order asked for, so the thread count cannot change them.
/// </summary>
internal sealed class WorkQueue
{
    private readonly TaskScheduler _scheduler;
    private readonly Action<BalanceProgress>? _progress;
    private readonly object _gate = new();
    private int _done;
    private int _total;

    public WorkQueue(int threads, CancellationToken cancel = default, Action<BalanceProgress>? progress = null)
    {
        _scheduler = new ConcurrentExclusiveSchedulerPair(TaskScheduler.Default, Math.Max(1, threads)).ConcurrentScheduler;
        _progress = progress;
        Cancel = cancel;
    }

    public CancellationToken Cancel { get; }

    /// <summary>Queues make(0) to make(count - 1). Nothing here waits.</summary>
    public Task<T[]> Add<T>(int count, Func<int, T> make)
    {
        lock (_gate)
        {
            _total += count;
        }

        var items = new Task<T>[count];
        for (var i = 0; i < count; i++)
        {
            var index = i;
            items[i] = Task.Factory.StartNew(
                () =>
                {
                    Cancel.ThrowIfCancellationRequested();
                    var made = make(index);
                    Report(1, null);
                    return made;
                },
                Cancel, TaskCreationOptions.None, _scheduler);
        }

        return Task.WhenAll(items);
    }

    public void Finished(string study) => Report(0, study);

    private void Report(int done, string? finished)
    {
        // One report at a time, so whoever listens sees the count only go up.
        lock (_gate)
        {
            _done += done;
            _progress?.Invoke(new BalanceProgress(_done, _total, finished));
        }
    }
}
