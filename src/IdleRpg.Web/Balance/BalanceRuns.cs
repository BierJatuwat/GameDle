using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace IdleRpg.Web;

public static class RunStatus
{
    public const string Queued = "queued";
    public const string Running = "running";
    public const string Done = "done";
    public const string Failed = "failed";
    public const string Cancelled = "cancelled";
    public const string Interrupted = "interrupted";
}

public static class RunKind
{
    public const string Search = "search";
    public const string WhatIf = "whatif";
    public const string Impact = "impact";
}

/// <summary>A drafted item a what-if tried, with what it was when asked.</summary>
public sealed record TriedItem(string Id, string Name, string Hash);

/// <summary>One asked-for run, as job.json in its folder says it.</summary>
public sealed record BalanceRun
{
    public required string Id { get; init; }

    public required string Size { get; init; }

    public required int Seed { get; init; }

    public required string By { get; init; }

    public required string ByEmail { get; init; }

    public required string At { get; init; }

    /// <summary>Where it stands in line: a run taken up again goes to the back.</summary>
    public required long Order { get; init; }

    public required string Status { get; init; }

    /// <summary>The version of the data copied for it.</summary>
    public required string DataVersion { get; init; }

    public string? Started { get; init; }

    public string? Finished { get; init; }

    public string? Message { get; init; }

    public bool Pinned { get; init; }

    /// <summary>The whole plan of a search, as the simulator is given it (task 53).</summary>
    public string? Plan { get; init; }

    /// <summary>The seconds it was expected to take when it was asked.</summary>
    public int? Estimate { get; init; }

    /// <summary>How many times it has been started; one that was taken up again says nothing of speed.</summary>
    public int Sittings { get; init; }

    /// <summary>A teammate's browser measured some of it.</summary>
    public bool Helped { get; init; }

    public RunTiming? Timing { get; init; }

    public RunProgress? Progress { get; init; }

    public string Kind { get; init; } = RunKind.Search;

    /// <summary>The search a what-if starts from.</summary>
    public string? Base { get; init; }

    public IReadOnlyList<TriedItem> Items { get; init; } = Array.Empty<TriedItem>();

    /// <summary>Who brought in the result; null for a run made here. By is then who asked for it where it was made.</summary>
    public string? ImportedBy { get; init; }

    /// <summary>A quick check goes ahead of everything that has not begun, and pauses what has.</summary>
    public bool Urgent => Kind == RunKind.WhatIf && Size == "quick";
}

/// <summary>
/// The search runs of the team: one at a time, in the order asked, each in a folder of its own with the data it
/// was asked with. The folder is outside the repository.
/// </summary>
public sealed class BalanceRuns : IDisposable
{
    public const int LongestLine = 10;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private readonly string _folder;
    private readonly StartSearch _start;
    private readonly int _keep;
    private readonly long _maxBytes;
    private readonly TimeSpan _patience;
    private readonly object _gate = new();
    private readonly SortedDictionary<string, BalanceRun> _runs = new(StringComparer.Ordinal);

    private FileStream? _lock;
    private IRunningSearch? _running;
    private Task _settled = Task.CompletedTask;
    private string? _runningId;
    private bool _cancelled;
    private bool _paused;
    private bool _closing;
    private long _order;

    /// <param name="patience">How long a stopped search has to save and leave before it is killed.</param>
    public BalanceRuns(
        string folder, StartSearch start, int threads, int keep, long maxBytes, TimeSpan? patience = null)
    {
        _folder = Path.GetFullPath(folder);
        _start = start;
        Threads = threads;
        _keep = keep;
        _maxBytes = maxBytes;
        _patience = patience ?? TimeSpan.FromSeconds(20);
    }

    public int Threads { get; }

    /// <summary>All the machine's cores but two, and never none.</summary>
    public static int MostThreads(int cores) => Math.Max(1, cores - 2);

    /// <summary>False when another web holds the folder.</summary>
    public bool Ours
    {
        get
        {
            lock (_gate)
            {
                Open();
                return _lock != null;
            }
        }
    }

    // Takes the folder the first time it is asked about, so that --check and a web nobody asks leave it alone.
    // What was running or waiting when the last web left is marked interrupted: nothing starts on its own.
    // Called under the gate.
    private void Open()
    {
        if (_lock != null || _closing)
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(Path.Combine(_folder, "runs"));
            _lock = new FileStream(Path.Combine(_folder, "lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return;
        }

        foreach (var folder in Directory.GetDirectories(Path.Combine(_folder, "runs")))
        {
            if (Read(folder) is { } run && IsId(run.Id) && run.Id == Path.GetFileName(folder))
            {
                _order = Math.Max(_order, run.Order);
                if (run.Status is RunStatus.Queued or RunStatus.Running)
                {
                    run = run with { Status = RunStatus.Interrupted, Message = "เว็บปิดหรือรีสตาร์ตระหว่างนั้น กดทำต่อได้" };
                    Write(run);
                }

                _runs[run.Id] = run;
            }
        }
    }

    /// <summary>Newest first.</summary>
    public IReadOnlyList<BalanceRun> List()
    {
        lock (_gate)
        {
            Open();
            return _runs.Values.OrderByDescending(r => r.Order).ToList();
        }
    }

    public BalanceRun? Get(string id)
    {
        lock (_gate)
        {
            Open();
            return _runs.GetValueOrDefault(id);
        }
    }

    /// <summary>1 is next to start; null when it is not waiting.</summary>
    public int? Position(string id)
    {
        lock (_gate)
        {
            var at = Waiting().ToList().FindIndex(r => r.Id == id);
            return at < 0 ? null : at + 1;
        }
    }

    /// <summary>The folder of a run that is known; its results are under out/.</summary>
    public string? FolderOf(string id) => Get(id) is null ? null : Path.Combine(_folder, "runs", id);

    /// <summary>The run's results.json, null while it has none.</summary>
    public string? ResultsFileOf(string id) => FileOf(id, "results.json");

    /// <summary>A build the run wrote, as text. Names are made by the search: a b and a hash.</summary>
    public string? BuildOf(string id, string name) =>
        RunArchive.IsBuildName(name)
            && FileOf(id, Path.Combine("builds", name + ".json")) is { } path
            ? File.ReadAllText(path)
            : null;

    private string? FileOf(string id, string file) =>
        FolderOf(id) is { } folder && Path.Combine(folder, "out", file) is var path && File.Exists(path) ? path : null;

    /// <summary>The what-if's whatif.json, null while it has none.</summary>
    public string? WhatIfFileOf(string id) => FileOf(id, "whatif.json");

    /// <summary>A build a what-if wrote, as text, named after a line and an enemy group.</summary>
    public string? WhatIfBuildOf(string id, string name) =>
        name.Length is > 0 and <= 60 && name.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')
            && FileOf(id, Path.Combine("builds", name + ".json")) is { } path
            ? File.ReadAllText(path)
            : null;

    /// <summary>The data and the drafts a what-if was asked with, to fight one of its builds in.</summary>
    public (string Data, string Drafts)? AskedWith(string id) =>
        FolderOf(id) is { } folder && Path.Combine(folder, "drafts.json") is var drafts && File.Exists(drafts)
            ? (Path.Combine(folder, "data"), File.ReadAllText(drafts))
            : null;

    /// <summary>
    /// A what-if over a finished search. What it starts from is copied, so that the search may be deleted later.
    /// </summary>
    public BalanceRun? AddWhatIf(
        string size, string drafts, IReadOnlyList<TriedItem> items, string baseId, string by, string email,
        string at, string dataFolder, string dataVersion, out string? problem)
    {
        lock (_gate)
        {
            Open();
            var from = Path.Combine(_folder, "runs", baseId, "out");
            var results = ResultsFileOf(baseId);
            problem = results is null ? "รอบค้นหาที่เลือกยังไม่มีผล" : null;
            if (problem != null)
            {
                return null;
            }

            var run = Ask(RunKind.WhatIf, size, 1, by, email, at, dataVersion, out problem);
            if (run is null)
            {
                return null;
            }

            run = run with { Base = baseId, Items = items };
            var folder = Path.Combine(_folder, "runs", run.Id);
            Copy(dataFolder, Path.Combine(folder, "data"));
            Directory.CreateDirectory(Path.Combine(folder, "base"));
            File.Copy(results!, Path.Combine(folder, "base", "results.json"));
            Copy(Path.Combine(from, "builds"), Path.Combine(folder, "base", "builds"));
            File.WriteAllText(Path.Combine(folder, "drafts.json"), drafts);
            return Line(run);
        }
    }

    /// <summary>The champions of a finished search measured again with the data as it is now (task 53).</summary>
    public BalanceRun? AddImpact(
        string baseId, string by, string email, string at, string dataFolder, string dataVersion, out string? problem)
    {
        lock (_gate)
        {
            Open();
            var results = ResultsFileOf(baseId);
            problem = results is null || Get(baseId) is not { Kind: RunKind.Search, Status: RunStatus.Done }
                ? "รอบฐานที่เลือกยังไม่มีผล"
                : null;
            if (problem != null)
            {
                return null;
            }

            if (Ask(RunKind.Impact, RunKind.Impact, _runs[baseId].Seed, by, email, at, dataVersion, out problem)
                is not { } run)
            {
                return null;
            }

            var folder = Path.Combine(_folder, "runs", run.Id);
            Copy(dataFolder, Path.Combine(folder, "data"));
            Directory.CreateDirectory(Path.Combine(folder, "base"));
            File.Copy(results!, Path.Combine(folder, "base", "results.json"));
            Copy(Path.Combine(_folder, "runs", baseId, "out", "builds"), Path.Combine(folder, "base", "builds"));
            return Line(run with { Base = baseId });
        }
    }

    /// <summary>What an impact check of a finished search would measure: its champions against its groups.</summary>
    public int ImpactSizeOf(string id)
    {
        try
        {
            if (ResultsFileOf(id) is not { } path)
            {
                return 0;
            }

            using var stream = File.OpenRead(path);
            using var document = JsonDocument.Parse(stream);
            var champions = document.RootElement.GetProperty("champions").EnumerateArray()
                .Select(c => (
                    Level: c.TryGetProperty("level", out var level) ? level.GetInt32() : 100,
                    Build: c.GetProperty("build").GetString(), With: c.GetProperty("companion").GetString()))
                .Distinct().Count();
            return champions * document.RootElement.GetProperty("presets").GetArrayLength();
        }
        catch (Exception e) when (e is IOException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return 0;
        }
    }

    /// <summary>The impact check's impact.json, null while it has none.</summary>
    public string? ImpactFileOf(string id) => FileOf(id, "impact.json");

    public BalanceRun? Add(
        string size, int seed, string by, string email, string at, string dataFolder, string dataVersion,
        out string? problem, string? plan = null, int? estimate = null)
    {
        lock (_gate)
        {
            Open();
            if (Ask(RunKind.Search, size, seed, by, email, at, dataVersion, out problem) is not { } run)
            {
                return null;
            }

            Copy(dataFolder, Path.Combine(_folder, "runs", run.Id, "data"));
            return Line(run with { Plan = plan, Estimate = estimate });
        }
    }

    // Called under the gate.
    private BalanceRun? Ask(
        string kind, string size, int seed, string by, string email, string at, string dataVersion,
        out string? problem)
    {
        problem = _lock is null ? "มีเว็บอีกตัวใช้โฟลเดอร์ผลนี้อยู่"
            : Waiting().Count() >= LongestLine ? $"คิวยาวเกิน {LongestLine} งานแล้ว"
            : null;
        return problem != null
            ? null
            : new BalanceRun
            {
                Id = NewId(),
                Kind = kind,
                Size = size,
                Seed = seed,
                By = by,
                ByEmail = email,
                At = at,
                Order = ++_order,
                Status = RunStatus.Queued,
                DataVersion = dataVersion,
            };
    }

    // Puts it in line and starts what is next. A quick check pauses a longer run, which goes on afterwards.
    private BalanceRun Line(BalanceRun run)
    {
        _runs[run.Id] = run;
        Write(run);
        Prune();
        if (run.Urgent && _running != null && !_paused && !_cancelled && !_runs[_runningId!].Urgent)
        {
            _paused = true;
            StopRunning();
        }

        Next();
        return _runs[run.Id];
    }

    /// <summary>The finished search as a zip with its file name, null when there is none.</summary>
    public (string Name, byte[] Bytes)? Export(string id)
    {
        lock (_gate)
        {
            Open();
            return _runs.TryGetValue(id, out var run) && run is { Kind: RunKind.Search, Status: RunStatus.Done }
                && ResultsFileOf(id) is not null
                ? (RunArchive.FileName(run), RunArchive.Pack(run, Path.Combine(_folder, "runs", id, "out")))
                : null;
        }
    }

    /// <summary>
    /// Keeps a result that was checked as a finished run of its own. The same result again is not kept twice:
    /// the run that has it is given back. Null with a reason when it cannot be kept.
    /// </summary>
    public BalanceRun? Import(RunUpload upload, string by, string email, out bool already, out string? problem)
    {
        lock (_gate)
        {
            Open();
            already = false;
            problem = _lock is null ? "มีเว็บอีกตัวใช้โฟลเดอร์ผลนี้อยู่" : null;
            if (problem != null)
            {
                return null;
            }

            foreach (var known in _runs.Values.Where(r => r is { Kind: RunKind.Search, Status: RunStatus.Done }))
            {
                if (ResultsFileOf(known.Id) is { } file && RunArchive.IdentityOf(File.ReadAllBytes(file)) == upload.Identity)
                {
                    already = true;
                    return known;
                }
            }

            var run = new BalanceRun
            {
                Id = NewId(),
                Size = upload.Run.Size,
                Seed = upload.Run.Seed,
                By = upload.Run.By,
                ByEmail = email,
                ImportedBy = by,
                At = upload.Run.At,
                Finished = Now(),
                Order = ++_order,
                Status = RunStatus.Done,
                DataVersion = upload.Run.DataVersion,
            };

            // Written aside and moved into place whole, so that nothing half kept is ever a run.
            var aside = Path.Combine(_folder, "import-" + run.Id);
            try
            {
                Directory.CreateDirectory(Path.Combine(aside, "out", "builds"));
                foreach (var (name, bytes) in upload.Files)
                {
                    File.WriteAllBytes(Path.Combine(aside, "out", name), bytes);
                }

                File.WriteAllText(Path.Combine(aside, "job.json"), JsonSerializer.Serialize(run, Json));
                Directory.Move(aside, Path.Combine(_folder, "runs", run.Id));
            }
            finally
            {
                if (Directory.Exists(aside))
                {
                    Directory.Delete(aside, true);
                }
            }

            _runs[run.Id] = run;
            Prune();
            return run;
        }
    }

    private static string NewId() => DateTimeOffset.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)
        + "-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(3)).ToLowerInvariant();

    /// <summary>False when there is nothing to stop.</summary>
    /// <summary>A helper's request to the search that is running; null when this one is not.</summary>
    public Task<JsonObject?> Help(string id, JsonObject request)
    {
        IRunningSearch? running;
        lock (_gate)
        {
            running = id == _runningId ? _running : null;
            if (running != null && (int?)request["workers"] > 0 && _runs.TryGetValue(id, out var helped) && !helped.Helped)
            {
                Save(helped with { Helped = true });
            }
        }

        return running?.Ask(request) ?? Task.FromResult<JsonObject?>(null);
    }

    public string? RunningSearch
    {
        get
        {
            lock (_gate)
            {
                return _runningId is { } id && _runs.TryGetValue(id, out var run) && run.Kind == RunKind.Search
                    ? id
                    : null;
            }
        }
    }

    /// <summary>The folder of the data a run was asked with; null for a run that has none.</summary>
    public string? DataFolderOf(string id) =>
        FolderOf(id) is { } folder && Path.Combine(folder, "data") is var data && Directory.Exists(data) ? data : null;

    /// <summary>The run's copy of the data, by path under its folder, for a browser that helps to measure.</summary>
    public IReadOnlyDictionary<string, string>? DataOf(string id)
    {
        if (FolderOf(id) is not { } folder)
        {
            return null;
        }

        var data = Path.Combine(folder, "data");
        return Directory.Exists(data)
            ? Directory.GetFiles(data, "*", SearchOption.AllDirectories).ToDictionary(
                file => Path.GetRelativePath(data, file).Replace('\\', '/'), File.ReadAllText, StringComparer.Ordinal)
            : null;
    }

    public bool Cancel(string id)
    {
        lock (_gate)
        {
            Open();
            if (!_runs.TryGetValue(id, out var run))
            {
                return false;
            }

            if (run.Status == RunStatus.Queued)
            {
                Save(run with { Status = RunStatus.Cancelled });
                return true;
            }

            if (id != _runningId || _cancelled)
            {
                return false;
            }

            _cancelled = true;
            StopRunning();
            return true;
        }
    }

    /// <summary>Puts a run that did not finish back in line. It goes on from what it saved.</summary>
    public bool Resume(string id)
    {
        lock (_gate)
        {
            Open();
            if (_lock is null || !_runs.TryGetValue(id, out var run)
                || run.Status is not (RunStatus.Cancelled or RunStatus.Interrupted or RunStatus.Failed))
            {
                return false;
            }

            Save(run with { Status = RunStatus.Queued, Order = ++_order, Message = null, Finished = null });
            Next();
            return true;
        }
    }

    public bool Pin(string id, bool pinned)
    {
        lock (_gate)
        {
            Open();
            if (!_runs.TryGetValue(id, out var run))
            {
                return false;
            }

            Save(run with { Pinned = pinned });
            return true;
        }
    }

    /// <summary>A pinned, waiting or running one is not deleted.</summary>
    public bool Delete(string id)
    {
        lock (_gate)
        {
            Open();
            if (!_runs.TryGetValue(id, out var run) || run.Pinned || id == _runningId || run.Status == RunStatus.Queued)
            {
                return false;
            }

            Remove(id);
            return true;
        }
    }

    /// <summary>Stops the running search and waits for it to be gone, so that none is left behind the web.</summary>
    public void Dispose()
    {
        Task settled;
        lock (_gate)
        {
            _closing = true;
            foreach (var run in Waiting().ToList())
            {
                Save(run with { Status = RunStatus.Interrupted, Message = "เว็บปิดก่อนถึงคิว กดทำต่อได้" });
            }

            if (_running != null)
            {
                StopRunning();
            }

            settled = _settled;
        }

        settled.Wait(_patience + TimeSpan.FromSeconds(5));
        lock (_gate)
        {
            _lock?.Dispose();
            _lock = null;
        }
    }

    private IEnumerable<BalanceRun> Waiting() => _runs.Values
        .Where(r => r.Status == RunStatus.Queued)
        .OrderByDescending(r => r.Urgent)
        .ThenBy(r => r.Order);

    private void StopRunning()
    {
        var running = _running!;
        running.Stop();
        _ = Task.WhenAny(running.Exit, Task.Delay(_patience)).ContinueWith(
            _ =>
            {
                if (!running.Exit.IsCompleted)
                {
                    running.Kill();
                }
            },
            TaskScheduler.Default);
    }

    // Called under the gate.
    private void Next()
    {
        if (_closing || _running != null || Waiting().FirstOrDefault() is not { } run)
        {
            return;
        }

        var folder = Path.Combine(_folder, "runs", run.Id);
        var log = Path.Combine(folder, "log.txt");
        var last = "";
        var wrote = Environment.TickCount64;
        // What the sittings before this one measured: the count goes on from there, done again or not.
        var earlier = run.Progress?.Builds ?? 0;
        _cancelled = false;
        _paused = false;
        _runningId = run.Id;
        run = run with
        {
            Status = RunStatus.Running, Started = Now(), Message = null, Sittings = run.Sittings + 1,
        };
        Save(run);
        try
        {
            if (run.Kind == RunKind.Search)
            {
                File.WriteAllText(
                    Path.Combine(folder, SearchSpec.PlanFile), run.Plan ?? SearchSpec.PlanOfSize(run.Size, run.Seed));
            }

            _running = _start(
                new SearchSpec(folder, run.Size, run.Seed, Threads, run.Kind),
                progress =>
                {
                    lock (_gate)
                    {
                        if (_runningId == run.Id && _runs.TryGetValue(run.Id, out var now))
                        {
                            _runs[run.Id] = now with { Progress = NotBefore(now.Progress, progress with { Builds = earlier + progress.Builds }) };
                            // Kept on disk about once a second, so that a web that dies shows no less when it is back.
                            if (Environment.TickCount64 - wrote >= 1_000)
                            {
                                wrote = Environment.TickCount64;
                                Write(_runs[run.Id]);
                            }
                        }
                    }
                },
                line =>
                {
                    lock (log)
                    {
                        last = line;
                        File.AppendAllText(log, line + "\n");
                    }
                });
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            _runningId = null;
            Save(run with { Status = RunStatus.Failed, Finished = Now(), Message = "เปิดตัวจำลองไม่ได้: " + e.Message });
            Next();
            return;
        }

        var exit = _running.Exit;
        _settled = exit.ContinueWith(
            done =>
            {
                lock (_gate)
                {
                    Finish(run.Id, done.IsCompletedSuccessfully ? done.Result : 1, last);
                }
            },
            TaskScheduler.Default);
    }

    // A run taken up again does the part it had not saved once more; how far it is does not go back meanwhile.
    private static RunProgress NotBefore(RunProgress? old, RunProgress now) => old is null ? now : now with
    {
        Done = old.Total == now.Total ? Math.Max(old.Done, now.Done) : now.Done,
        Builds = Math.Max(old.Builds, now.Builds),
    };

    private void Finish(string id, int code, string last)
    {
        _running = null;
        _runningId = null;
        if (_runs.TryGetValue(id, out var run) && _paused && !_cancelled && !_closing && code != 0)
        {
            // It keeps its place, and goes on from what it saved.
            Save(run with { Status = RunStatus.Queued, Message = "พักไว้ให้เช็กด่วนก่อน แล้วจะทำต่อเอง" });
        }
        else if (_runs.TryGetValue(id, out run))
        {
            var (status, message) = code switch
            {
                0 => (RunStatus.Done, null),
                _ when _cancelled => (RunStatus.Cancelled, null),
                _ when _closing || code == 130 => (RunStatus.Interrupted, "เว็บปิดระหว่างรัน กดทำต่อได้"),
                // The simulator will not take up a run saved by other code or settings.
                2 => (RunStatus.Failed, "รันหรือทำต่อไม่ได้ ถ้าโปรแกรมเปลี่ยนไปหลังงานนี้เริ่ม ให้สั่งรอบใหม่: " + last),
                _ => (RunStatus.Failed, $"ตัวจำลองหยุดด้วยรหัส {code}: {last}"),
            };
            Save(run with
            {
                Status = status, Message = message, Finished = Now(),
                Timing = code == 0 && run.Kind == RunKind.Search ? TimingOf(id) : null,
            });
        }

        Prune();
        Next();
    }

    // What its results say of the time it took, the code it ran and the threads it had.
    private RunTiming? TimingOf(string id)
    {
        try
        {
            var path = Path.Combine(_folder, "runs", id, "out", "results.json");
            using var stream = File.OpenRead(path);
            using var document = JsonDocument.Parse(stream);
            var root = document.RootElement;
            return new RunTiming(
                root.GetProperty("codeVersion").GetString()!, root.GetProperty("elapsedMs").GetInt64(),
                root.GetProperty("threads").GetInt32());
        }
        catch (Exception e) when (e is IOException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return null;
        }
    }

    // The oldest go first. Pinned ones, ones not finished with and the newest result are kept.
    private void Prune()
    {
        var newest = _runs.Values.Where(r => r.Status == RunStatus.Done && r.Kind == RunKind.Search)
            .MaxBy(r => r.Order)?.Id;
        var sizes = _runs.Keys.ToDictionary(id => id, Bytes, StringComparer.Ordinal);
        var total = sizes.Values.Sum();
        foreach (var run in _runs.Values
            .Where(r => !r.Pinned && r.Id != newest && r.Id != _runningId && r.Status != RunStatus.Queued)
            .OrderBy(r => r.Order).ToList())
        {
            // Searches and what-ifs are counted apart, so that many checks do not push the searches out.
            if (_runs.Values.Count(r => r.Kind == run.Kind) <= _keep && total <= _maxBytes)
            {
                continue;
            }

            total -= sizes[run.Id];
            Remove(run.Id);
        }
    }

    private long Bytes(string id) => new DirectoryInfo(Path.Combine(_folder, "runs", id))
        .EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length);

    private void Remove(string id)
    {
        Directory.Delete(Path.Combine(_folder, "runs", id), true);
        _runs.Remove(id);
    }

    private void Save(BalanceRun run)
    {
        _runs[run.Id] = run;
        Write(run);
    }

    private void Write(BalanceRun run)
    {
        var path = Path.Combine(_folder, "runs", run.Id, "job.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path + ".new", JsonSerializer.Serialize(run, Json));
        File.Move(path + ".new", path, overwrite: true);
    }

    private static BalanceRun? Read(string folder)
    {
        try
        {
            return JsonSerializer.Deserialize<BalanceRun>(File.ReadAllText(Path.Combine(folder, "job.json")), Json);
        }
        catch (Exception e) when (e is IOException or JsonException)
        {
            return null;
        }
    }

    private static bool IsId(string id) =>
        id.Length is > 0 and <= 40 && id.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-');

    private static string Now() => DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture);

    private static void Copy(string from, string to)
    {
        foreach (var file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
    }
}
