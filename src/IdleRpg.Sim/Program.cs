using System.Diagnostics;
using System.Globalization;
using IdleRpg.Data;
using IdleRpg.Sim;

const string Help = """
    IdleRpg.Sim

      run  --builds <file> --preset <name|all> [--stage N] [--fights N] [--seed N]
           [--out csv|json] [--threads N]
      gate [--builds <file>] [--seed N] [--threads N]

    run prints a table, or csv/json with --out. Defaults: stage 1, 100 fights, seed 1,
    one thread per processor. Results do not depend on the thread count.
    gate runs 500 fights per cell at stage 5 and exits with 1 when a check fails.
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
        _ => throw new ArgumentException($"Unknown command '{command}'."),
    };

    var options = new Dictionary<string, string>(StringComparer.Ordinal);
    for (var i = 1; i < args.Length; i += 2)
    {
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

    var dataPath = Path.Combine(AppContext.BaseDirectory, "data");
    var simulator = new Simulator(GameData.Load(dataPath));
    var seed = (ulong)Number("--seed", 1);
    var threads = Number("--threads", Environment.ProcessorCount);
    var builds = BuildFile.Load(options.TryGetValue("--builds", out var file)
        ? file
        : command == "gate"
            ? Path.Combine(dataPath, "test-builds.json")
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
catch (Exception e) when (e is ArgumentException or GameDataException)
{
    Console.Error.WriteLine(e.Message);
    return 2;
}
