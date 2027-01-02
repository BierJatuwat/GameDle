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

        if (options.ContainsKey("--size"))
        {
            throw new ArgumentException("search no longer takes --size. Use --plan <plan.json>.");
        }

        if (!options.TryGetValue("--plan", out var planFile))
        {
            throw new ArgumentException("search needs --plan <plan.json>; {} is the standard plan.");
        }

        var dataFolder = options.GetValueOrDefault("--data", Path.Combine(AppContext.BaseDirectory, "data"));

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

        if (!File.Exists(planFile))
        {
            throw new ArgumentException($"There is no plan file '{planFile}'.");
        }

        var broker = options.ContainsKey("--helpers") ? new HelpBroker() : null;
        if (broker is not null)
        {
            HelpLines.Listen(broker, Console.In, Console.Out);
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
            var run = new SearchRun(dataFolder, folder);
            var settings = RunPlan.Read(File.ReadAllText(planFile), run.Data)
                .Options(number("--threads", Environment.ProcessorCount)) with
            {
                RandomOnly = options.ContainsKey("--random-only"),
            };
            var result = run.Execute(settings, options.ContainsKey("--restart"), Say, stop.Token, broker: broker);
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

    /// <summary>whatif: what drafted items would do (task 46), over the result of an earlier search.</summary>
    public static int WhatIf(IReadOnlyDictionary<string, string> options, Func<string, int, int> number)
    {
        if (!options.TryGetValue("--out", out var folder) || !options.TryGetValue("--base", out var found)
            || !options.TryGetValue("--drafts", out var file))
        {
            throw new ArgumentException("whatif needs --base <search out dir>, --drafts <file> and --out <dir>.");
        }

        var size = options.GetValueOrDefault("--size", "quick");
        if (size is not ("quick" or "full"))
        {
            throw new ArgumentException("--size must be quick or full.");
        }

        var settings = new WhatIfOptions(
            size == "full", (ulong)number("--seed", 1), number("--threads", Environment.ProcessorCount));
        var json = options.GetValueOrDefault("--progress", "text") == "json";
        return Stoppable(options, number, stop =>
        {
            var run = new WhatIfRun(
                options.GetValueOrDefault("--data", Path.Combine(AppContext.BaseDirectory, "data")), folder);
            var result = run.Execute(
                found, WhatIfRun.ReadDrafts(File.ReadAllText(file)), settings,
                p =>
                {
                    if (json)
                    {
                        Console.WriteLine(JsonSerializer.Serialize(p, Lines));
                    }
                    else
                    {
                        Console.Error.WriteLine($"{p.Step}: {p.Done}/{p.Total}");
                    }
                },
                stop);
            Console.Error.WriteLine(result.Summary);
            Console.Error.WriteLine($"Wrote {folder} after {result.ElapsedMs / 1000}s on {settings.Threads} threads.");
        });
    }

    /// <summary>impact: the champions of an earlier search measured again with the data as it is (task 53).</summary>
    public static int Impact(IReadOnlyDictionary<string, string> options, Func<string, int, int> number)
    {
        if (!options.TryGetValue("--out", out var folder) || !options.TryGetValue("--base", out var found))
        {
            throw new ArgumentException("impact needs --base <search out dir> and --out <dir>.");
        }

        var json = options.GetValueOrDefault("--progress", "text") == "json";
        return Stoppable(options, number, stop =>
        {
            var result = IdleRpg.Sim.Impact.Execute(
                options.GetValueOrDefault("--data", Path.Combine(AppContext.BaseDirectory, "data")), found, folder,
                number("--threads", Environment.ProcessorCount),
                p =>
                {
                    if (json)
                    {
                        Console.WriteLine(JsonSerializer.Serialize(p, Lines));
                    }
                    else
                    {
                        Console.Error.WriteLine($"{p.Step}: {p.Done}/{p.Total}");
                    }
                },
                stop);
            Console.Error.WriteLine(
                $"Wrote {folder} after {result.ElapsedMs / 1000}s: {result.Rows.Count(r => r.Change is not (null or 0))} "
                + $"lines changed, {result.Illegal.Count} champions no longer legal.");
        });
    }

    // Runs work that a signal, or the end of the program that started this one, stops.
    private static int Stoppable(
        IReadOnlyDictionary<string, string> options, Func<string, int, int> number, Action<CancellationToken> work)
    {
        using var stop = new CancellationTokenSource();
        void Stop(PosixSignalContext signal)
        {
            signal.Cancel = true;
            stop.Cancel();
        }

        using var interrupt = PosixSignalRegistration.Create(PosixSignal.SIGINT, Stop);
        using var terminate = PosixSignalRegistration.Create(PosixSignal.SIGTERM, Stop);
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
            work(stop.Token);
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
