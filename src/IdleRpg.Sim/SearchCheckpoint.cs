using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Sim;

/// <summary>A measurement of the final round, as saved.</summary>
public sealed record SavedScore(int Stage, int? ClearMs);

public sealed record SavedFound(string Build, int Stage, int? ClearMs);

public sealed record SavedState(
    string Preset, string Companion, int Level, int Index, int Generation, int Used, int Stale, bool Done,
    SortedDictionary<string, List<SavedFound>> Kept, List<string> Seen);

/// <summary>
/// Where a run has got to (task 44). The fingerprint holds the data, the code and the settings: a run is only
/// taken up again when all three are what they were.
/// </summary>
public sealed record SearchCheckpoint(
    int Format, string Fingerprint, long ElapsedMs, List<SavedState> States,
    SortedDictionary<string, SavedScore> Measured)
{
    public const int CurrentFormat = 2;

    public const string FileName = "checkpoint.json";

    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <summary>Changes whenever the compiled rules or the simulator do.</summary>
    public static string CodeVersion() => Short(string.Join(
        ' ',
        new[]
        {
            typeof(SearchCheckpoint), typeof(GameData), typeof(BattleEngine), typeof(CharacterBuild),
            typeof(UnitFactory), typeof(Wearing), typeof(StageFactory),
        }.Select(t => t.Module.ModuleVersionId.ToString("N"))));

    public static string FingerprintOf(SearchOptions options, string contentVersion, string codeVersion)
    {
        var settings = JsonSerializer.Serialize(
            new
            {
                options.Size,
                options.Seed,
                options.Presets,
                options.Lines,
                options.Classes,
                options.MaxClasses,
                options.Levels,
                options.CompanionTypes,
                options.PerLine,
                options.MinAvgMax,
                options.Removal,
                options.RandomOnly,
                options.Required,
                Start = options.Start.Select(BuildGenerator.Key).ToList(),
                options.ScreenFights,
                options.KeepFights,
                options.FinalFights,
                options.MaxStage,
                options.MaxDifferentSkills,
                options.ShareEvery,
            },
            Json);
        return $"data:{contentVersion} code:{codeVersion} settings:{Short(settings)}";
    }

    public static SavedState Save(SearchState state) => new(
        state.Preset, state.Companion, state.Level, state.Index, state.Generation, state.Used, state.Stale, state.Done,
        new SortedDictionary<string, List<SavedFound>>(
            state.Kept.ToDictionary(
                k => k.Key,
                k => k.Value.Select(f => new SavedFound(BuildJson.Write(f.Build), f.Stage, f.ClearMs)).ToList()),
            StringComparer.Ordinal),
        state.Seen.ToList());

    public static SearchState Restore(SavedState saved)
    {
        var state = new SearchState(saved.Preset, saved.Companion, saved.Index, saved.Level)
        {
            Generation = saved.Generation,
            Used = saved.Used,
            Stale = saved.Stale,
            Done = saved.Done,
        };
        foreach (var (line, kept) in saved.Kept)
        {
            state.Kept[line] = kept.Select(f => new Found(BuildJson.Read(f.Build), f.Stage, f.ClearMs)).ToList();
        }

        state.Seen.UnionWith(saved.Seen);
        return state;
    }

    /// <summary>Writes beside the old file and then takes its place, so that a cut in power leaves one whole.</summary>
    public void Write(string folder)
    {
        var path = Path.Combine(folder, FileName);
        File.WriteAllText(path + ".new", JsonSerializer.Serialize(this, Json));
        File.Move(path + ".new", path, overwrite: true);
    }

    /// <summary>Null when there is nothing to take up.</summary>
    public static SearchCheckpoint? Read(string folder)
    {
        var path = Path.Combine(folder, FileName);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            var read = JsonSerializer.Deserialize<SearchCheckpoint>(File.ReadAllText(path), Json);
            return read?.Format == CurrentFormat
                ? read
                : throw new ArgumentException($"{path} is of another format. Run again with --restart.");
        }
        catch (JsonException e)
        {
            throw new ArgumentException($"{path} cannot be read ({e.Message}). Run again with --restart.");
        }
    }

    private static string Short(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant()[..12];
}
