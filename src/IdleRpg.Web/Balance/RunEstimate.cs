using IdleRpg.Data;
using IdleRpg.Sim;

namespace IdleRpg.Web;

/// <summary>How long a finished search took here, for the guess of the next one (task 53).</summary>
public sealed record RunTiming(string Code, long ElapsedMs, int Threads);

/// <summary>
/// What a plan is likely to take. Builds is how many measurements it may make; Seconds is the middle guess and Low
/// and High a quarter to each side. Rough means no run of this machine and code was there to go by.
/// </summary>
public sealed record Estimate(long Builds, int Seconds, int Low, int High, bool Rough, bool NeedsOwner)
{
    /// <summary>The part of the run that takes the most of it, in words for the page.</summary>
    public string Heaviest { get; init; } = "";
}

public static class RunEstimate
{
    // Thread-seconds a unit of work, from a normal run of 6,948 s on 10 threads over about 282,000 units.
    private const double Unmeasured = 0.246;

    /// <summary>Above this, only the owner may ask for the run.</summary>
    public const int OwnerOnlyAbove = 2 * 60 * 60;

    private const int Latest = 5;

    /// <summary>The units are the simulator's own, the ones its progress counts in.</summary>
    public static Estimate Of(GameData data, RunPlan plan, IReadOnlyList<BalanceRun> runs, int threads)
    {
        var options = plan.Options(threads);
        var code = SearchCheckpoint.CodeVersion();
        // Only a run made here in one sitting, by this machine alone, says how fast this machine is. Newest first.
        var timed = runs
            .Where(r => r is { Kind: RunKind.Search, Status: RunStatus.Done, Timing: not null, Helped: false, Sittings: 1 }
                && r.ImportedBy is null && r.Timing.Code == code && r.Plan is not null)
            .Select(r => (Run: r, Plan: RunPlan.Read(r.Plan!, data)))
            .ToList();
        var seconds = 0.0;
        var rough = timed.Count == 0;
        foreach (var level in plan.Levels)
        {
            var alike = timed.Where(t => t.Plan.Levels.Count == 1 && t.Plan.Levels[0] == level).ToList();
            var from = (alike.Count > 0 ? alike : timed).Take(Latest).ToList();
            var units = SearchRun.Units(data, (plan with { Levels = new[] { level } }).Options(threads));
            // All their time over all their units: a short run keeps its threads less busy and should count less.
            var speed = from.Count == 0
                ? Unmeasured
                : from.Sum(t => t.Run.Timing!.ElapsedMs / 1000.0 * t.Run.Timing.Threads)
                    / from.Sum(t => SearchRun.Units(data, t.Plan.Options(t.Run.Timing!.Threads)));
            seconds += units * speed / threads;
        }

        var middle = (int)Math.Ceiling(seconds);
        return new Estimate(
            SearchRun.Builds(data, options), middle, middle * 3 / 4, middle * 5 / 4, rough, middle > OwnerOnlyAbove)
        {
            Heaviest = Heaviest(data, plan, threads),
        };
    }

    /// <summary>An impact check measures as the final round does, and searches nothing.</summary>
    public static int OfImpact(int measurements, int threads) =>
        (int)Math.Ceiling(measurements * 2 * Unmeasured / threads);

    // What each part adds, told apart by asking the same formula about the plan without it.
    private static string Heaviest(GameData data, RunPlan plan, int threads)
    {
        long Units(RunPlan p) => SearchRun.Units(data, p.Options(threads));
        var all = Units(plan);
        var bare = plan with { MinAvgMax = false, Removal = false };
        var searching = (2 * SearchRun.Builds(data, bare.Options(threads))) - Units(bare);
        var parts = new (string Name, long Size)[]
        {
            ("การค้นหา build", searching),
            ("รอบสุดท้าย (ทุกสาย × คู่หู × กลุ่มศัตรู)", Units(bare) - searching),
            ("Min/Avg/Max", all - Units(plan with { MinAvgMax = false })),
            ("ถอดแล้วตกกี่ด่าน", all - Units(plan with { Removal = false })),
        };
        var (name, size) = parts.MaxBy(p => p.Size);
        return $"{name} ราว {100 * size / Math.Max(1, all)}%";
    }
}
