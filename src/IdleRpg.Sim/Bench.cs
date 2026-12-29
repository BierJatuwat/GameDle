using System.Diagnostics;
using System.Globalization;
using System.Text;

using IdleRpg.Data;

namespace IdleRpg.Sim;

/// <summary>
/// A fixed set of fights, timed. For a person to read before and after a change to the engine: it
/// depends on the machine, so nothing may pass or fail on it.
/// </summary>
public static class Bench
{
    private const int Stage = 10;
    private const int Fights = 100;

    public static string Run(Simulator simulator, IReadOnlyList<NamedBuild> builds, ulong seed, int threads)
    {
        // Once through, thinly, so that what is timed is not the compiling of the code.
        Measure(simulator, builds, seed, threads, 2);
        var one = Measure(simulator, builds, seed, 1, Fights);
        var all = Measure(simulator, builds, seed, threads, Fights);

        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"{one.Fights} fights at stage {Stage}, seed {seed}\n");
        text.Append(CultureInfo.InvariantCulture, $"1 thread: {one.Fights / one.Seconds:0} fights a second\n");
        text.Append(CultureInfo.InvariantCulture, $"{threads} threads: {all.Fights / all.Seconds:0} fights a second\n");
        text.Append(CultureInfo.InvariantCulture, $"memory: {one.Bytes / 1024 / one.Fights} KB allocated a fight\n");
        return text.ToString();
    }

    private static (int Fights, double Seconds, long Bytes) Measure(
        Simulator simulator, IReadOnlyList<NamedBuild> builds, ulong seed, int threads, int fights)
    {
        var before = GC.GetTotalAllocatedBytes(precise: true);
        var watch = Stopwatch.StartNew();
        var total = 0;
        foreach (var build in builds)
        {
            foreach (var preset in simulator.Presets)
            {
                simulator.Run(build, preset, Stage, fights, seed, threads);
                total += fights;
            }
        }

        return (total, watch.Elapsed.TotalSeconds, GC.GetTotalAllocatedBytes(precise: true) - before);
    }
}
