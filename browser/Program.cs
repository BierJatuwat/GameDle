using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using System.Text.Json;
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

    /// <summary>The bytes of the runtime's own heap.</summary>
    [JSExport]
    public static int Heap() => (int)GC.GetTotalMemory(false);
}
