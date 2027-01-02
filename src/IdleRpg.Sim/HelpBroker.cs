using System.Security.Cryptography;
using IdleRpg.Core;

namespace IdleRpg.Sim;

// Teammates' browsers measuring some of a search (task 52). A measurement gives the same numbers wherever it is
// made, so nothing of the result depends on who made it or in what order; what is taken is checked all the same.

/// <summary>One measurement to make: a build against one enemy group.</summary>
public sealed record HelpJob(CharacterBuild Build, string Preset);

/// <summary>How the measurements of a batch are made.</summary>
public sealed record HelpRules(ulong Seed, int Fights, bool Quick, int MaxStage);

/// <summary>What a helper measured: the stage reached, and the clear time when a fight was won.</summary>
public sealed record HelpValue(int Stage, int? ClearMs);

/// <summary>Work handed to one helper.</summary>
public sealed record HelpChunk(long Id, HelpRules Rules, IReadOnlyList<HelpJob> Jobs);

public sealed record HelpMate(string Name, long Builds);

/// <summary>
/// Chunk is null when there is nothing to hand out just now. Helped counts what every helper of the run measured,
/// those gone too; Team names only those helping now.
/// </summary>
public sealed record HelpAnswer(HelpChunk? Chunk, long Mine, long Helped, IReadOnlyList<HelpMate> Team, bool Banned);

public sealed class HelpBroker
{
    private const int AwayAfterMs = 30_000;
    private const int LeastWaitMs = 30_000;
    private const int AimMs = 3_000;
    private const int MostJobs = 400;
    private const int LongestClearMs = 3_600_000;

    private readonly object _gate = new();
    private readonly Func<long> _clock;
    private readonly Func<int, int> _pick;
    private readonly Dictionary<string, Helper> _helpers = new(StringComparer.Ordinal);
    private Batch? _batch;
    private long _chunks;
    private int _rejected;

    /// <param name="clock">Milliseconds from any fixed moment.</param>
    /// <param name="pick">A number below the one given that a helper cannot foresee.</param>
    public HelpBroker(Func<long>? clock = null, Func<int, int>? pick = null)
    {
        _clock = clock ?? (() => Environment.TickCount64);
        _pick = pick ?? RandomNumberGenerator.GetInt32;
    }

    /// <summary>Chunks whose numbers did not agree with the server's own.</summary>
    public int Rejected
    {
        get { lock (_gate) { return _rejected; } }
    }

    /// <summary>
    /// A batch of measurements open to helpers. make must give the same for the same index from any thread;
    /// each is called once for every index, when its value is first had.
    /// </summary>
    public Batch Open(HelpRules rules, IReadOnlyList<HelpJob> jobs, Func<int, PresetScore> make, Action each)
    {
        lock (_gate)
        {
            return _batch = new Batch(this, rules, jobs, make, each);
        }
    }

    public void Close(Batch batch)
    {
        lock (_gate)
        {
            if (_batch == batch)
            {
                _batch = null;
            }
        }
    }

    /// <summary>
    /// Takes what a helper measured, if it brings any, and hands it the next chunk. machine tells one browser from
    /// another; name is who it belongs to. With no workers it only looks, or says it has stopped, and what it still
    /// held goes back. Safe from any thread; checking is done on the one that calls.
    /// </summary>
    public HelpAnswer Work(
        string machine, string name, int workers, long? chunk = null, IReadOnlyList<HelpValue>? values = null)
    {
        Helper? helper;
        lock (_gate)
        {
            // Somebody who only looks is not a helper and is not listed.
            if (!_helpers.TryGetValue(machine, out helper) && workers > 0)
            {
                _helpers[machine] = helper = new Helper(name);
            }
        }

        if (helper is not null && chunk is { } id && values is not null)
        {
            Take(helper, id, values);
        }

        lock (_gate)
        {
            var now = _clock();
            if (helper is not null)
            {
                helper.Seen = workers > 0 ? now : now - AwayAfterMs;
                if (workers <= 0)
                {
                    _batch?.Release(helper);
                }
            }

            var next = helper is null || helper.Banned || workers <= 0
                ? null
                : _batch?.Hand(helper, Math.Clamp(workers, 1, 256), now);
            var team = _helpers.Values
                .Where(h => !h.Banned && now - h.Seen < AwayAfterMs)
                .GroupBy(h => h.Name, StringComparer.Ordinal)
                .Select(g => new HelpMate(g.Key, _helpers.Values.Where(h => h.Name == g.Key).Sum(h => h.Builds)))
                .OrderByDescending(m => m.Builds)
                .ThenBy(m => m.Name, StringComparer.Ordinal)
                .ToList();
            return new HelpAnswer(
                next, helper?.Builds ?? 0, _helpers.Values.Sum(h => h.Builds), team, helper?.Banned ?? false);
        }
    }

    // Only a chunk handed to this helper and still open is taken; anything else is a late or made-up answer.
    private void Take(Helper helper, long id, IReadOnlyList<HelpValue> values)
    {
        Batch batch;
        Handed handed;
        lock (_gate)
        {
            if (_batch is null || !_batch.Out.TryGetValue(id, out var found) || found.Helper != helper)
            {
                return;
            }

            (batch, handed) = (_batch, found);
            batch.Out.Remove(id);
        }

        var right = values.Count == handed.Indexes.Length && values.All(v => v is not null
            && v.Stage >= 0 && v.Stage <= batch.Rules.MaxStage
            && (v.ClearMs is null || (v.Stage > 0 && v.ClearMs is > 0 and <= LongestClearMs)));
        if (right)
        {
            // All of a machine's first chunk is made again here, then one of every chunk.
            var checks = helper.Checked
                ? new[] { _pick(values.Count) }
                : Enumerable.Range(0, values.Count).ToArray();
            right = checks.All(k =>
            {
                var own = batch.Make(handed.Indexes[k]);
                return own.Stage == values[k].Stage && own.ClearMs == values[k].ClearMs;
            });
        }

        if (!right)
        {
            lock (_gate)
            {
                _rejected++;
                helper.Banned = true;
                batch.GiveBack(handed.Indexes);
            }

            return;
        }

        var took = Math.Max(1, _clock() - handed.At);
        helper.Checked = true;
        helper.PerSecond = handed.Indexes.Length * 1000.0 / took;
        for (var k = 0; k < values.Count; k++)
        {
            var index = handed.Indexes[k];
            if (batch.Store(index, new PresetScore(batch.Jobs[index].Preset, values[k].Stage, values[k].ClearMs)))
            {
                lock (_gate)
                {
                    helper.Builds++;
                }
            }
        }
    }

    internal sealed class Helper
    {
        public Helper(string name) => Name = name;

        public string Name { get; }
        public long Seen { get; set; }
        public long Builds { get; set; }
        public bool Banned { get; set; }
        public bool Checked { get; set; }
        public double PerSecond { get; set; }
    }

    internal sealed record Handed(Helper Helper, int[] Indexes, long At, long Until);

    public sealed class Batch
    {
        private enum State { Waiting, Here, Away, Done }

        private readonly HelpBroker _owner;
        private readonly Func<int, PresetScore> _make;
        private readonly Action _each;
        private readonly State[] _states;
        private readonly PresetScore?[] _values;
        private readonly long _born;
        private int _made;

        internal Batch(
            HelpBroker owner, HelpRules rules, IReadOnlyList<HelpJob> jobs, Func<int, PresetScore> make, Action each)
        {
            _owner = owner;
            _make = make;
            _each = each;
            Rules = rules;
            Jobs = jobs;
            _states = new State[jobs.Count];
            _values = new PresetScore?[jobs.Count];
            _born = owner._clock();
        }

        public HelpRules Rules { get; }
        public IReadOnlyList<HelpJob> Jobs { get; }
        internal Dictionary<long, Handed> Out { get; } = new();

        internal PresetScore Make(int index) => _make(index);

        /// <summary>
        /// Makes one measurement here: one nobody has, or else one still out with a helper, so that the end of a
        /// batch never waits for a slow machine. False when there is none left to make.
        /// </summary>
        public bool RunOne()
        {
            int index;
            lock (_owner._gate)
            {
                index = Array.IndexOf(_states, State.Waiting);
                if (index < 0)
                {
                    index = Array.IndexOf(_states, State.Away);
                }

                if (index < 0)
                {
                    return false;
                }

                _states[index] = State.Here;
            }

            var made = _make(index);
            Interlocked.Increment(ref _made);
            Store(index, made);
            return true;
        }

        /// <summary>Every value, in the order the jobs were given. Only once RunOne has nothing left anywhere.</summary>
        public PresetScore[] Results()
        {
            lock (_owner._gate)
            {
                return _values.Select(v => v ?? throw new InvalidOperationException("A measurement is missing.")).ToArray();
            }
        }

        internal bool Store(int index, PresetScore value)
        {
            lock (_owner._gate)
            {
                if (_states[index] == State.Done)
                {
                    return false;
                }

                _states[index] = State.Done;
                _values[index] = value;
            }

            _each();
            return true;
        }

        // Called under the gate.
        internal void Release(Helper helper)
        {
            foreach (var (id, held) in Out.Where(o => o.Value.Helper == helper).ToList())
            {
                Out.Remove(id);
                GiveBack(held.Indexes);
            }
        }

        // Called under the gate. From the far end, away from where this machine is working.
        internal HelpChunk? Hand(Helper helper, int workers, long now)
        {
            foreach (var (id, late) in Out.Where(o => now >= o.Value.Until).ToList())
            {
                Out.Remove(id);
                GiveBack(late.Indexes);
            }

            var size = helper.Checked
                ? Math.Clamp((int)(helper.PerSecond * AimMs / 1000), 1, MostJobs)
                : Math.Min(workers, MostJobs);
            // No more than it is likely to finish before this machine gets there: what is still out when nothing is
            // left waiting is made here over again.
            var here = _made * 1000.0 / Math.Max(1, now - _born);
            if (helper.Checked && here > 0)
            {
                var waiting = _states.Count(s => s == State.Waiting);
                size = Math.Min(size, (int)(waiting * helper.PerSecond / (helper.PerSecond + here)));
            }

            var indexes = new List<int>(Math.Max(0, size));
            for (var i = _states.Length - 1; i >= 0 && indexes.Count < size; i--)
            {
                if (_states[i] == State.Waiting)
                {
                    _states[i] = State.Away;
                    indexes.Add(i);
                }
            }

            if (indexes.Count == 0)
            {
                return null;
            }

            var expected = helper.PerSecond > 0 ? indexes.Count * 1000 / helper.PerSecond : 0;
            var chunk = ++_owner._chunks;
            Out[chunk] = new Handed(helper, indexes.ToArray(), now, now + Math.Max(LeastWaitMs, (long)(2 * expected)));
            return new HelpChunk(chunk, Rules, indexes.Select(i => Jobs[i]).ToList());
        }

        // Called under the gate.
        internal void GiveBack(IEnumerable<int> indexes)
        {
            foreach (var index in indexes)
            {
                if (_states[index] == State.Away)
                {
                    _states[index] = State.Waiting;
                }
            }
        }
    }
}
