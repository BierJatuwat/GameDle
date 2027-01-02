using System.Collections.Concurrent;
using IdleRpg.Core;
using IdleRpg.Data;
using IdleRpg.Sim;

namespace IdleRpg.Web;

public sealed record LabEnemy(string Enemy, int Count);

/// <summary>A preset of the game as it is, or enemies chosen by hand. Exactly one of the two.</summary>
public sealed record LabGroup(string? Preset, IReadOnlyList<LabEnemy>? Enemies);

public sealed record LabRow(string Group, int Stage, int? ClearMs);

public sealed record LabState(string Id, string Status, int Done, int Total, IReadOnlyList<LabRow> Rows, string? Message);

/// <summary>
/// Measures one build on the server for the dashboard (task 52): one at a time for each person, on a thread
/// that gives way to everything else, so that a search run under way is hardly slowed. It is not in the
/// queue of the search runs and writes nothing down.
/// </summary>
public sealed class Lab
{
    public const string Custom = "custom";

    // These guard the machine; they are not game numbers.
    private const int MostAtOnce = 2;
    private static readonly TimeSpan Longest = TimeSpan.FromMinutes(3);

    private sealed class Job
    {
        public required string Id { get; init; }

        public required CancellationTokenSource Cancel { get; init; }

        public required int Total { get; init; }

        public List<LabRow> Rows { get; } = new();

        public string Status { get; set; } = "running";

        public string? Message { get; set; }
    }

    // By person: a new job takes the place of the finished one before it.
    private readonly ConcurrentDictionary<string, Job> _jobs = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _starting = new();

    public LabState? Start(
        string who, GameData data, CharacterBuild build, IReadOnlyList<LabGroup> groups, int fights, ulong seed,
        out string? problem)
    {
        var scorer = new BuildScorer(data);
        IReadOnlyList<UnitSpec> party;
        var measured = new List<(string Name, Encounter? Enemies)>();
        try
        {
            party = scorer.Party(build);
            foreach (var group in groups)
            {
                if (Check(data, group) is { } wrong)
                {
                    problem = wrong;
                    return null;
                }

                measured.Add(group.Preset is { } preset ? (preset, null) : (Custom, Encounter(group.Enemies!)));
            }
        }
        catch (ArgumentException e)
        {
            problem = e.Message;
            return null;
        }

        lock (_starting)
        {
            if (_jobs.TryGetValue(who, out var old) && old.Status == "running")
            {
                problem = "มีงานของคุณกำลังวัดอยู่ ยกเลิกหรือรอให้เสร็จก่อน";
                return null;
            }

            if (_jobs.Values.Count(j => j.Status == "running") >= MostAtOnce)
            {
                problem = "เซิร์ฟเวอร์กำลังวัดงานของคนอื่นเต็มแล้ว ลองใหม่อีกครู่";
                return null;
            }

            var job = new Job
            {
                Id = Guid.NewGuid().ToString("N"), Cancel = new CancellationTokenSource(Longest), Total = measured.Count,
            };
            _jobs[who] = job;
            var options = new BalanceOptions(seed, 1, fights, 1) { Stop = job.Cancel.Token };
            new Thread(() => Run(job, scorer, options, party, measured))
            {
                IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "lab",
            }.Start();
            problem = null;
            return State(job);
        }
    }

    public LabState? Get(string who, string id) =>
        _jobs.TryGetValue(who, out var job) && job.Id == id ? State(job) : null;

    public bool Cancel(string who, string id)
    {
        if (!_jobs.TryGetValue(who, out var job) || job.Id != id)
        {
            return false;
        }

        lock (job)
        {
            if (job.Status == "running")
            {
                job.Status = "cancelled";
                job.Cancel.Cancel();
            }
        }

        return true;
    }

    /// <summary>What is wrong with a group, or null.</summary>
    public static string? Check(GameData data, LabGroup group)
    {
        if ((group.Preset is null) == (group.Enemies is null))
        {
            return "เลือกกลุ่มสำเร็จรูป หรือกำหนดมอนเอง อย่างใดอย่างหนึ่ง";
        }

        if (group.Preset is { } preset)
        {
            return data.Stage.Presets.Any(p => p.Id == preset) ? null : "ไม่รู้จักกลุ่มนี้";
        }

        var enemies = group.Enemies!;
        if (enemies.Count == 0 || enemies.Any(e => e is null || e.Count < 1
            || e.Count > ContentValidator.MaxEnemiesPerEncounter || data.Enemies.All(d => d.Id != e.Enemy)))
        {
            return "มอนหรือจำนวนไม่ถูกต้อง";
        }

        return enemies.Sum(e => (long)e.Count) > ContentValidator.MaxEnemiesPerEncounter
            ? $"รวมกันได้ไม่เกิน {ContentValidator.MaxEnemiesPerEncounter} ตัว"
            : null;
    }

    private static Encounter Encounter(IReadOnlyList<LabEnemy> enemies) => new(
        1, Custom, Custom, "",
        new[] { new EncounterWave(0, enemies.Select(e => new EncounterEnemy(e.Enemy, e.Count)).ToList()) });

    private static LabState State(Job job)
    {
        lock (job)
        {
            return new LabState(job.Id, job.Status, job.Rows.Count, job.Total, job.Rows.ToList(), job.Message);
        }
    }

    private static void Run(
        Job job, BuildScorer scorer, BalanceOptions options, IReadOnlyList<UnitSpec> party,
        IReadOnlyList<(string Name, Encounter? Enemies)> groups)
    {
        var status = "done";
        string? message = null;
        try
        {
            foreach (var (name, enemies) in groups)
            {
                var score = enemies is null
                    ? scorer.Measure(options, party, name)
                    : scorer.Measure(options, party, name, enemies);
                lock (job)
                {
                    job.Rows.Add(new LabRow(score.Preset, score.Stage, score.ClearMs));
                }
            }
        }
        catch (OperationCanceledException)
        {
            status = "timeout";
        }
        catch (Exception e)
        {
            // A thread of its own: what escapes it would end the server.
            status = "failed";
            message = e.Message;
        }

        lock (job)
        {
            // Said to be cancelled already when somebody asked.
            if (job.Status == "running")
            {
                job.Status = status;
                job.Message = message;
            }
        }
    }
}
