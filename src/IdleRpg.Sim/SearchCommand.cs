using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace IdleRpg.Sim;

/// <summary>The search from the command line, also as a program another one starts and reads (task 45).</summary>
public static class SearchCommand
{
    private const int Finished = 0;
    private const int Failed = 1;

    private static readonly JsonSerializerOptions Lines = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static int Run(IReadOnlyDictionary<string, string> options, Func<string, int, int> number)
    {
        if (!options.TryGetValue("--out", out var folder))
        {
            throw new ArgumentException("search needs --out <dir>.");
        }

        var progress = options.GetValueOrDefault("--progress", "text");
        if (progress is not ("text" or "json"))
        {
            throw new ArgumentException("--progress must be text or json.");
        }

        var settings = new SearchOptions(
            SearchSize.Of(options.GetValueOrDefault("--size", "normal")),
            (ulong)number("--seed", 1),
            number("--threads", Environment.ProcessorCount))
        {
            Presets = options.TryGetValue("--presets", out var named)
                ? named.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                : null,
            RandomOnly = options.ContainsKey("--random-only"),
        };

        void Say(SearchProgress p)
        {
            if (progress == "json")
            {
                Console.WriteLine(JsonSerializer.Serialize(p, Lines));
            }
            else
            {
                Console.Error.WriteLine(string.Create(
                    CultureInfo.InvariantCulture, $"{p.Step}: {p.Done}/{p.Total}, about {p.SecondsLeft / 60} min left"));
            }
        }

        using var stop = new CancellationTokenSource();
        void Stop(PosixSignalContext signal)
        {
            signal.Cancel = true;
            stop.Cancel();
        }

        using var interrupt = PosixSignalRegistration.Create(PosixSignal.SIGINT, Stop);
        using var terminate = PosixSignalRegistration.Create(PosixSignal.SIGTERM, Stop);
        // Started by another program, it stops when that one is gone rather than run on with nobody to read it.
        using var parent = options.ContainsKey("--parent")
            ? new Timer(
                _ =>
                {
                    if (!Running(number("--parent", 0)))
                    {
                        stop.Cancel();
                    }
                },
                null, 2000, 2000)
            : null;
        try
        {
            var run = new SearchRun(options.GetValueOrDefault("--data", Path.Combine(AppContext.BaseDirectory, "data")), folder);
            var result = run.Execute(settings, options.ContainsKey("--restart"), Say, stop.Token);
            LeaderboardReport.Write(run.Data, result, folder);
            Console.Error.WriteLine($"Wrote {folder} after {result.ElapsedMs / 1000}s on {settings.Threads} threads.");
            return Finished;
        }
        catch (OperationCanceledException)
        {
            Console.Error.WriteLine("Stopped and saved. The same command goes on from here.");
            return 130;
        }
        catch (Exception e) when (e is not (ArgumentException or IdleRpg.Data.GameDataException))
        {
            Console.Error.WriteLine(e);
            return Failed;
        }
    }

    private static bool Running(int id)
    {
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(id);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
