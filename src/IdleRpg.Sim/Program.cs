using System.Diagnostics;
using System.Globalization;
using IdleRpg.Data;
using IdleRpg.Sim;

const string Help = """
    IdleRpg.Sim

      run  --builds <file> --preset <name|all> [--stage N] [--fights N] [--seed N]
           [--out csv|json] [--threads N]
      gate [--builds <file>] [--seed N] [--threads N]
      balance [--out <dir>] [--notes <file>] [--builds-per-level N] [--fights N] [--seed N] [--threads N]
              [--stats none|random] [--study-builds N] [--only <name,name>] [--quick]
      enemies [--out <file>] [--study-builds N] [--fights N] [--seed N] [--threads N]
      compare --before <balance.json> --after <balance.json> [--out <file>]
      snapshot [--out <file>]
      bench [--seed N] [--threads N]
      ids [--data <dir>]

    run prints a table, or csv/json with --out. Defaults: stage 1, 100 fights, seed 1,
    one thread per processor. Results do not depend on the thread count.
    gate runs 500 fights per cell at stage 5 and exits with 1 when a check fails.
    balance looks for builds that are too strong or weak and writes report.md and balance.json
    (defaults: docs/balance, 400 builds per level, 20 fights per stage). --stats random gives the
    random builds stats on one to three of them; the default, none, compares with older reports.
    --study-builds sets the size of the targeted studies (30). --only runs just those studies and
    what they need. --quick leaves a stage once its first five fights agree; compare refuses to set
    a quick report against a thorough one. Ctrl+C stops a run without writing anything.
    bench times a fixed set of fights and counts the memory they take.
    enemies measures only the presets with counted enemies and the control skills, as markdown.
    compare shows what changed between two balance.json files.
    ids adds the new ids of the data to ids.lock (default folder: data).
    snapshot prints a hash of the event log of a fixed set of fights, to prove behaviour did not change.
    """;

if (args.Length == 0 || args[0] is "--help" or "-h" or "help")
{
    Console.WriteLine(Help);
    return 0;
}

try
{
    var command = args[0];
    string[] known = command switch
    {
        "run" => new[] { "--builds", "--preset", "--stage", "--fights", "--seed", "--out", "--threads" },
        "gate" => new[] { "--builds", "--seed", "--threads" },
        "balance" => new[]
        {
            "--out", "--notes", "--builds-per-level", "--fights", "--seed", "--threads", "--stats", "--study-builds",
            "--only", "--quick",
        },
        "bench" => new[] { "--seed", "--threads" },
        "enemies" => new[] { "--out", "--study-builds", "--fights", "--seed", "--threads" },
        "compare" => new[] { "--before", "--after", "--out" },
        "snapshot" => new[] { "--out" },
        "ids" => new[] { "--data" },
        _ => throw new ArgumentException($"Unknown command '{command}'."),
    };

    var options = new Dictionary<string, string>(StringComparer.Ordinal);
    for (var i = 1; i < args.Length; i += 2)
    {
        // The one switch that takes no value.
        if (args[i] == "--quick" && known.Contains(args[i]))
        {
            options[args[i]] = "";
            i--;
            continue;
        }

        if (!known.Contains(args[i]) || i + 1 >= args.Length)
        {
            throw new ArgumentException($"Unknown option or missing value: '{args[i]}'.");
        }

        options[args[i]] = args[i + 1];
    }

    int Number(string name, int fallback)
    {
        if (!options.TryGetValue(name, out var text))
        {
            return fallback;
        }

        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value > 0
            ? value
            : throw new ArgumentException($"{name} needs a whole number above 0.");
    }

    if (command == "compare")
    {
        BalanceData Read(string name) => options.TryGetValue(name, out var path)
            ? BalanceReport.Load(File.ReadAllText(path))
            : throw new ArgumentException($"compare needs {name} <balance.json>.");

        var difference = BalanceReport.Compare(Read("--before"), Read("--after"));
        if (options.TryGetValue("--out", out var target))
        {
            File.WriteAllText(target, difference);
        }
        else
        {
            Console.Write(difference);
        }

        return 0;
    }

    if (command == "ids")
    {
        var store = new FileContentStore(options.GetValueOrDefault("--data", "data"));
        var text = StableIds.Lock(store);
        store.Apply(new[] { new ContentChange(StableIds.LockKey, text, store.Revision(StableIds.LockKey)) });
        Console.WriteLine($"{StableIds.LockKey} holds {text.Count(c => c == '\n')} ids.");
        var problems = StableIds.Check(store);
        foreach (var problem in problems)
        {
            Console.Error.WriteLine(problem);
        }

        return problems.Count == 0 ? 0 : 1;
    }

    var dataPath = Path.Combine(AppContext.BaseDirectory, "data");
    var simulator = new Simulator(GameData.Load(dataPath));
    var seed = (ulong)Number("--seed", 1);
    var threads = Number("--threads", Environment.ProcessorCount);

    if (command == "balance")
    {
        var directory = options.GetValueOrDefault("--out", Path.Combine("docs", "balance"));
        var notes = options.TryGetValue("--notes", out var notesPath) ? File.ReadAllText(notesPath) : "";
        var stats = options.GetValueOrDefault("--stats", "none");
        if (stats is not ("none" or "random"))
        {
            throw new ArgumentException("--stats must be none or random.");
        }

        var settings = new BalanceOptions(seed, Number("--builds-per-level", 400), Number("--fights", 20), threads)
        {
            RandomStats = stats == "random",
            StudyBuilds = Number("--study-builds", 30),
            Quick = options.ContainsKey("--quick"),
            Only = options.TryGetValue("--only", out var only)
                ? only.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                : null,
        };
        if (settings.Only is { Count: 0 })
        {
            throw new ArgumentException($"--only needs names from: {string.Join(", ", Balance.StudyNames)}.");
        }

        using var stop = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            stop.Cancel();
        };
        var watch = Stopwatch.StartNew();
        var said = TimeSpan.Zero;
        var result = new Balance(GameData.Load(dataPath)).Run(
            settings,
            step =>
            {
                // A study that finishes is always said; otherwise the count, every few seconds.
                if (step.Finished is null && watch.Elapsed - said < TimeSpan.FromSeconds(10))
                {
                    return;
                }

                said = watch.Elapsed;
                Console.Error.WriteLine(
                    $"{watch.Elapsed.TotalSeconds:0}s {step.Done}/{step.Total}"
                    + (step.Finished is null ? "" : $" {step.Finished} done"));
            },
            stop.Token);
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "balance.json"), BalanceReport.Save(result));
        File.WriteAllText(Path.Combine(directory, "report.md"), BalanceReport.Markdown(result, notes));
        Console.WriteLine($"Wrote report.md and balance.json to {directory} in {watch.Elapsed.TotalSeconds:0}s.");
        return 0;
    }
    if (command == "enemies")
    {
        var settings = new BalanceOptions(seed, 1, Number("--fights", 20), threads)
        {
            StudyBuilds = Number("--study-builds", 30),
        };
        var study = new Balance(GameData.Load(dataPath));
        var rows = study.CountedStudies(settings).ToList();
        var text = new System.Text.StringBuilder();
        BalanceReport.Counted(text, new BalanceData(
            seed, 1, settings.Fights, Array.Empty<string>(), Array.Empty<BuildResult>(), rows));
        if (options.TryGetValue("--out", out var studyFile))
        {
            File.WriteAllText(studyFile, text.ToString());
            Console.WriteLine($"Wrote {studyFile}.");
        }
        else
        {
            Console.Write(text);
        }

        return 0;
    }

    if (command == "snapshot")
    {
        var named = BuildFile.Load(Path.Combine(dataPath, "definitions", "character", "builds", "test-builds.json"))
            .Concat(BuildFile.Load(Path.Combine(dataPath, "definitions", "character", "builds", "companion-builds.json")))
            .ToList();
        var lines = Snapshot.Run(GameData.Load(dataPath), named);
        if (options.TryGetValue("--out", out var snapshotFile))
        {
            File.WriteAllText(snapshotFile, lines);
            Console.WriteLine($"Wrote {lines.Count(c => c == '\n')} fights to {snapshotFile}.");
        }
        else
        {
            Console.Write(lines);
        }

        return 0;
    }

    if (command == "bench")
    {
        var fixedBuilds = BuildFile.Load(
            Path.Combine(dataPath, "definitions", "character", "builds", "test-builds.json"));
        Console.Write(Bench.Run(simulator, fixedBuilds, seed, threads));
        return 0;
    }

    var builds = BuildFile.Load(options.TryGetValue("--builds", out var file)
        ? file
        : command == "gate"
            ? Path.Combine(dataPath, "definitions", "character", "builds", "test-builds.json")
            : throw new ArgumentException("run needs --builds."));

    if (command == "run")
    {
        if (!options.TryGetValue("--preset", out var preset)
            || (preset != "all" && !simulator.Presets.Contains(preset)))
        {
            throw new ArgumentException($"--preset must be all or one of: {string.Join(", ", simulator.Presets)}.");
        }

        var format = options.GetValueOrDefault("--out");
        if (format is not (null or "csv" or "json"))
        {
            throw new ArgumentException("--out must be csv or json.");
        }

        var presets = preset == "all" ? simulator.Presets : new[] { preset };
        var cells = builds
            .SelectMany(b => presets.Select(p =>
                simulator.Run(b, p, Number("--stage", 1), Number("--fights", 100), seed, threads)))
            .ToList();
        Console.Write(format switch
        {
            "csv" => Output.Csv(cells),
            "json" => Output.Json(cells),
            _ => Output.Table(cells),
        });
        return 0;
    }

    var clock = Stopwatch.StartNew();
    var all = builds
        .SelectMany(b => simulator.Presets.Select(p =>
            simulator.Run(b, p, Gate.Stage, Gate.Fights, seed, threads)))
        .ToList();
    var checks = Gate.Judge(all);
    Console.Write($"Stage {Gate.Stage}, {Gate.Fights} fights per cell, seed {seed}\n\n");
    Console.Write(Output.Table(all));
    Console.Write('\n' + Output.Verdict(checks));
    Console.Error.WriteLine(
        $"{all.Count * Gate.Fights} fights in {clock.ElapsedMilliseconds} ms on {threads} threads");
    return checks.All(c => c.Passed) ? 0 : 1;
}
catch (OperationCanceledException)
{
    Console.Error.WriteLine("Stopped. Nothing was written.");
    return 130;
}
catch (Exception e) when (e is ArgumentException or GameDataException)
{
    Console.Error.WriteLine(e.Message);
    return 2;
}
