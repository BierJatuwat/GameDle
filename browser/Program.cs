using System.Globalization;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using System.Text.Json;
using IdleRpg.Core;
using IdleRpg.Data;
using IdleRpg.Sim;

[assembly: SupportedOSPlatform("browser")]

/// <summary>What a worker asks of its own runtime. The data is put where the loader reads files.</summary>
public static partial class Measuring
{
    private static SampleMeasure? _measure;

    public static void Main()
    {
    }

    /// <summary>Takes {"path under data": text} and returns how many enemy groups there are.</summary>
    [JSExport]
    public static int Load(string files, int seed)
    {
        using var document = JsonDocument.Parse(files);
        foreach (var file in document.RootElement.EnumerateObject())
        {
            var path = Path.Combine("/game", file.Name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, file.Value.GetString());
        }

        _measure = new SampleMeasure(GameData.Load("/game"), (ulong)seed);
        return _measure.Presets;
    }

    [JSExport]
    public static string Measure(int build, int preset) => _measure!.Measure(build, preset);

    private static BuildScorer? _scorer;
    private static string _text = "";
    private static IReadOnlyList<UnitSpec> _party = Array.Empty<UnitSpec>();

    /// <summary>The same data for helping a running search (task 52): its version, to hold against the run's.</summary>
    [JSExport]
    public static string Help(string files)
    {
        Load(files, 1);
        _scorer = new BuildScorer(GameData.Load("/game"));
        _text = "";
        return ContentVersion.Of(new FileContentSource("/game"));
    }

    /// <summary>One measurement the server asks for: "stage clearMs", the time left out when no fight was won.</summary>
    [JSExport]
    public static string Job(string build, string preset, string seed, int fights, bool quick, int maxStage)
    {
        if (build != _text)
        {
            _party = _scorer!.Party(BuildJson.Read(build));
            _text = build;
        }

        var options = new BalanceOptions(ulong.Parse(seed, CultureInfo.InvariantCulture), 1, fights, 1)
        {
            Quick = quick,
            MaxStage = maxStage,
        };
        var score = _scorer!.Measure(options, _party, preset);
        return string.Create(CultureInfo.InvariantCulture, $"{score.Stage} {score.ClearMs}");
    }

    /// <summary>The bytes of the runtime's own heap.</summary>
    [JSExport]
    public static int Heap() => (int)GC.GetTotalMemory(false);
}
