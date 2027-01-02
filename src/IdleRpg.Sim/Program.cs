using System.Diagnostics;
using System.Globalization;
using IdleRpg.Core;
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
      whole [--count N] [--seed N] --out <dir>
      sample [--count N] [--seed N] [--threads N] --out <file>
      score --build <file> [--presets <name,name>] [--companion build|none|all|<type:skill+skill>]
            [--rolls [N]] [--fights N] [--seed N] [--threads N] [--quick] [--out <dir>]
      trial [--builds-per-line N] [--fights N] [--seed N] [--threads N] [--quick] [--out <file>]
      bench [--seed N] [--threads N]
      version
      weapons [--builds-per-line N] [--fights N] [--seed N] [--threads N] [--quick] [--out <file>]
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
    whole writes random builds with stats, items and a companion, as files the web page opens.
    score measures such a file: the highest stage against each enemy group and the time to clear it.
    --rolls also measures low, middle and high item values and N seeded throws (20). --out writes
    score.json and score.md to a folder.
    trial sets the same random builds bare, with stats, with items and with a companion.
    weapons sets the weapons against each other on builds that differ in nothing else, and says whether
    the targets of task 52 are met.
    bench times a fixed set of fights and counts the memory they take.
    enemies measures only the presets with counted enemies and the control skills, as markdown.
    compare shows what changed between two balance.json files.
    ids adds the new ids of the data to ids.lock (default folder: data).
    snapshot prints a hash of the event log of a fixed set of fights, to prove behaviour did not change.
    search looks for the strongest builds against each enemy group, with and without a companion:
        search --plan <plan.json> --out <dir> [--data <dir>] [--threads N] [--restart]
               [--data <folder>] [--progress text|json] [--random-only] [--restart]
    A stopped search (Ctrl+C, or a file named "stop" in the result folder) goes on from where it was when run
    again. Exit codes of search: 0 finished, 130 stopped, 2 wrong use or changed data, 1 failed.

    whatif says what drafted items would do, over the result of a search. It writes nothing of the game:
        whatif --base <search out> --drafts <file> --out <dir> [--size quick|full] [--seed 1] [--threads N]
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
        "whole" => new[] { "--count", "--seed", "--out" },
        "sample" => new[] { "--count", "--seed", "--threads", "--out" },
        "score" => new[]
        {
            "--build", "--presets", "--companion", "--rolls", "--fights", "--seed", "--threads", "--quick", "--out",
        },
        "whatif" => new[]
        {
            "--base", "--drafts", "--out", "--data", "--size", "--seed", "--threads", "--progress", "--parent",
        },
        "impact" => new[] { "--base", "--out", "--data", "--threads", "--progress", "--parent" },
        "search" => new[]
        {
            "--size", "--plan", "--out", "--data", "--progress", "--threads", "--random-only", "--restart",
            "--parent", "--helpers",
        },
        "trial" => new[] { "--builds-per-line", "--fights", "--seed", "--threads", "--quick", "--out" },
        "bench" => new[] { "--seed", "--threads" },
        "version" => Array.Empty<string>(),
        "weapons" => new[] { "--builds-per-line", "--fights", "--seed", "--threads", "--quick", "--out" },
        "enemies" => new[] { "--out", "--study-builds", "--fights", "--seed", "--threads" },
        "compare" => new[] { "--before", "--after", "--out" },
        "snapshot" => new[] { "--out" },
        "ids" => new[] { "--data" },
        _ => throw new ArgumentException($"Unknown command '{command}'."),
    };

    var options = new Dictionary<string, string>(StringComparer.Ordinal);
    for (var i = 1; i < args.Length; i += 2)
    {
        // The switches that take no value.
        if (args[i] is "--quick" or "--random-only" or "--restart" or "--helpers" && known.Contains(args[i]))
        {
            options[args[i]] = "";
            i--;
            continue;
        }

        // Left without a number, --rolls takes its usual one.
        if (args[i] == "--rolls" && known.Contains(args[i])
            && (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal)))
        {
            options[args[i]] = "20";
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

    if (command == "whatif")
    {
        return SearchCommand.WhatIf(options, Number);
    }

    if (command == "impact")
    {
        return SearchCommand.Impact(options, Number);
    }

    if (command == "search")
    {
        return SearchCommand.Run(options, Number);
    }

    if (command == "version")
    {
        // What the browser helper is stamped with, so that the web can tell whether it fits (task 52).
        Console.WriteLine(SearchCheckpoint.CodeVersion());
        return 0;
    }

    var dataPath = Path.Combine(AppContext.BaseDirectory, "data");
    var simulator = new Simulator(GameData.Load(dataPath));
    var seed = (ulong)Number("--seed", 1);
    var threads = Number("--threads", Environment.ProcessorCount);

    if (command is "score" or "trial" or "weapons")
    {
        var data = GameData.Load(dataPath);
        var version = ContentVersion.Of(new FileContentSource(dataPath));
        var settings = new BalanceOptions(seed, 1, Number("--fights", 20), threads)
        {
            Quick = options.ContainsKey("--quick"),
        };
        using var stop = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            stop.Cancel();
        };
        var watch = Stopwatch.StartNew();
        var said = TimeSpan.Zero;
        void Progress(BalanceProgress step)
        {
            if (watch.Elapsed - said >= TimeSpan.FromSeconds(10))
            {
                said = watch.Elapsed;
                Console.Error.WriteLine($"{watch.Elapsed.TotalSeconds:0}s {step.Done}/{step.Total}");
            }
        }

        if (command == "weapons")
        {
            var measured = WeaponStudy.Run(
                data, settings, Number("--builds-per-line", 24), line => Console.Error.WriteLine(line));
            if (options.TryGetValue("--out", out var weaponsFile))
            {
                File.WriteAllText(weaponsFile, measured);
                Console.WriteLine($"Wrote {weaponsFile}.");
            }
            else
            {
                Console.WriteLine(measured);
            }

            return 0;
        }

        if (command == "trial")
        {
            var tables = Trial.Run(data, settings, Number("--builds-per-line", 20), version, Progress, stop.Token);
            if (options.TryGetValue("--out", out var trialFile))
            {
                File.WriteAllText(trialFile, tables);
                Console.WriteLine($"Wrote {trialFile}.");
            }
            else
            {
                Console.Write(tables);
            }

            Console.Error.WriteLine($"{watch.Elapsed.TotalSeconds:0.0}s on {threads} threads");
            return 0;
        }

        if (!options.TryGetValue("--build", out var path))
        {
            throw new ArgumentException("score needs --build <file>.");
        }

        var build = BuildJson.Read(File.ReadAllText(path));
        var scorer = new BuildScorer(data);
        var presets = options.TryGetValue("--presets", out var named)
            ? named.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            : scorer.Presets.ToArray();
        var pets = BuildGenerator.Companions(data.Companions);
        var asked = options.GetValueOrDefault("--companion", "build");
        IReadOnlyList<CompanionChoice?>? companions = asked switch
        {
            "build" => null,
            "none" => new CompanionChoice?[] { null },
            "all" => pets,
            _ => pets.Where(c => BuildScorer.Label(c) == asked).ToList() is { Count: 1 } one
                ? one
                : throw new ArgumentException(
                    "--companion must be build, none, all or one of: "
                    + string.Join(", ", pets.Where(c => c is not null).Select(BuildScorer.Label)) + "."),
        };
        var report = scorer.Score(
            settings, build, presets, options.ContainsKey("--rolls") ? Number("--rolls", 20) : 0, companions,
            version, Progress, stop.Token);
        if (options.TryGetValue("--out", out var folder))
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "score.json"), ScoreText.Json(report));
            File.WriteAllText(Path.Combine(folder, "score.md"), ScoreText.Markdown(report));
            Console.WriteLine($"Wrote score.json and score.md to {folder} in {watch.Elapsed.TotalSeconds:0}s.");
        }
        else
        {
            Console.Write(ScoreText.Markdown(report));
        }

        return 0;
    }

    if (command == "whole")
    {
        if (!options.TryGetValue("--out", out var folder))
        {
            throw new ArgumentException("whole needs --out <dir>.");
        }

        var generator = new BuildGenerator(GameData.Load(dataPath));
        Directory.CreateDirectory(folder);
        var count = Number("--count", 6);
        for (var i = 0; i < count; i++)
        {
            var build = generator.WholeAt(seed, i);
            File.WriteAllText(Path.Combine(folder, build.Name + ".json"), BuildJson.Write(build));
        }

        Console.WriteLine($"Wrote {count} builds to {folder}.");
        return 0;
    }

    if (command == "sample")
    {
        if (!options.TryGetValue("--out", out var sampleFile))
        {
            throw new ArgumentException("sample needs --out <file>.");
        }

        var data = GameData.Load(dataPath);
        var measure = new SampleMeasure(data, seed);
        var count = Number("--count", 200);
        var lines = new string[count * measure.Presets];
        var parallel = new ParallelOptions { MaxDegreeOfParallelism = Number("--threads", Environment.ProcessorCount) };
        var watch = System.Diagnostics.Stopwatch.StartNew();
        // A measurer of its own for every thread, as the browser has one for every worker.
        Parallel.For(0, lines.Length, parallel, () => new SampleMeasure(data, seed), (i, _, own) =>
        {
            lines[i] = own.Measure(i / measure.Presets, i % measure.Presets);
            return own;
        }, _ => { });
        File.WriteAllLines(sampleFile, lines);
        Console.WriteLine($"{lines.Length} measurements in {watch.Elapsed.TotalSeconds:0.0}s.");
        return 0;
    }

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
