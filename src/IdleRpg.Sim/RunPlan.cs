using System.Text.Json;
using IdleRpg.Data;

namespace IdleRpg.Sim;

/// <summary>
/// What goes with a character level in a search (task 53): the class levels it has and the tier its rolled items
/// are at. The one table every part of a search reads. The item tiers are an assumption, said in the results.
/// </summary>
public sealed record LevelStep(int CharacterLevel, int ClassLevels, int ItemTier)
{
    public static IReadOnlyList<LevelStep> All { get; } = new[]
    {
        new LevelStep(10, 1, 1),
        new LevelStep(30, 3, 2),
        new LevelStep(50, 5, 3),
        new LevelStep(80, 8, 4),
        new LevelStep(100, 10, 5),
    };

    public static LevelStep Top => All[All.Count - 1];

    public static LevelStep Of(int characterLevel) => All.FirstOrDefault(s => s.CharacterLevel == characterLevel)
        ?? throw new ArgumentException($"levels: ไม่มีเลเวล {characterLevel}");
}

/// <summary>A plan that cannot be run, with the field that is wrong.</summary>
/// <summary>A ready plan: what it is called and when to use it.</summary>
public sealed record PlanShape(string Id, string Name, string When, RunPlan Plan);

public sealed class PlanException : ArgumentException
{
    public PlanException(string field, string why)
        : base($"{field}: {why}")
    {
        Field = field;
    }

    public string Field { get; }
}

/// <summary>
/// Everything that decides what a run finds (task 53). The command, the web and the result file hold it in this
/// one shape, and it is checked here only. MaxClasses 0 is no limit.
/// </summary>
public sealed record RunPlan(
    IReadOnlyList<string> Classes, int MaxClasses, IReadOnlyList<int> Levels, IReadOnlyList<string> Presets,
    IReadOnlyList<string> Companions, int PerLine, bool MinAvgMax, bool Removal, int Seed)
{
    public const int StandardPerLine = 330;

    public const int StandardMaxClasses = 3;

    public static IReadOnlyList<int> PerLines { get; } = new[] { 70, StandardPerLine, 1000 };

    private static readonly string[] Fields =
    {
        "classes", "maxClasses", "levels", "presets", "companions", "perLine", "minAvgMax", "removal", "seed",
    };

    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <summary>The ready plans of the run page (task 53). A group one names that the game no longer has is left out.</summary>
    public static IReadOnlyList<PlanShape> Shapes(GameData data)
    {
        var standard = Standard(data);
        var quick = standard with { PerLine = PerLines[0], MinAvgMax = false, Removal = false };
        return new[]
        {
            new PlanShape("quick", "เช็กเร็ว", "ดูภาพรวมคร่าวๆ", quick),
            new PlanShape("levels", "ทุกช่วงเลเวล", "ดูว่าต้นเกมกับท้ายเกมต่างกันไหม", quick with
            {
                Levels = LevelStep.All.Select(s => s.CharacterLevel).ToList(),
                Presets = standard.Presets.Where(LevelShapeGroups.Contains).ToList(),
            }),
            new PlanShape("standard", "มาตรฐาน", "ต้องตัดสินใจปรับสมดุล", standard),
        };
    }

    /// <summary>The enemy groups the shape over every level fights.</summary>
    public static readonly IReadOnlyList<string> LevelShapeGroups = new[] { "swarm", "squad", "single" };

    public static RunPlan Standard(GameData data) => new(
        ClassesOf(data), StandardMaxClasses, new[] { LevelStep.Top.CharacterLevel }, PresetsOf(data), TypesOf(data),
        StandardPerLine, true, true, 1);

    public string Write() => JsonSerializer.Serialize(this, Json);

    public static RunPlan Read(string json, GameData data)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return Read(document.RootElement, data);
        }
        catch (JsonException e)
        {
            throw new PlanException("plan", $"อ่าน JSON ไม่ได้ ({e.Message})");
        }
    }

    /// <summary>A field left out takes the standard value. Lists come back in the order of the data.</summary>
    public static RunPlan Read(JsonElement plan, GameData data)
    {
        if (plan.ValueKind != JsonValueKind.Object)
        {
            throw new PlanException("plan", "ต้องเป็น object");
        }

        foreach (var field in plan.EnumerateObject())
        {
            if (!Fields.Contains(field.Name))
            {
                throw new PlanException(field.Name, "ไม่รู้จักช่องนี้");
            }
        }

        var standard = Standard(data);
        var levels = LevelStep.All.Select(s => s.CharacterLevel).ToList();
        return new RunPlan(
            Names(plan, "classes", standard.Classes, ClassesOf(data)),
            Whole(plan, "maxClasses", standard.MaxClasses, n => n is >= 0 and <= 3, "ต้องเป็น 1, 2, 3 หรือ 0 (ไม่จำกัด)"),
            Numbers(plan, "levels", standard.Levels, levels),
            Names(plan, "presets", standard.Presets, PresetsOf(data)),
            Names(plan, "companions", standard.Companions, TypesOf(data)),
            Whole(plan, "perLine", standard.PerLine, PerLines.Contains, $"ต้องเป็น {string.Join(", ", PerLines)}"),
            Flag(plan, "minAvgMax", standard.MinAvgMax),
            Flag(plan, "removal", standard.Removal),
            Whole(plan, "seed", standard.Seed, n => n is >= 1 and <= (int)SearchOptions.MaxSeed,
                $"ต้องเป็น 1 ถึง {SearchOptions.MaxSeed}"));
    }

    /// <summary>The search this plan asks for. The thread count changes nothing of what it finds.</summary>
    public SearchOptions Options(int threads) => new(SearchSize.ForPerLine(PerLine), (ulong)Seed, threads)
    {
        Plan = this,
        Classes = Classes,
        MaxClasses = MaxClasses,
        Levels = Levels,
        Presets = Presets,
        CompanionTypes = Companions,
        PerLine = PerLine,
        MinAvgMax = MinAvgMax,
        Removal = Removal,
    };

    private static List<string> ClassesOf(GameData data) => data.ClassStats.Order.Select(c => c.ToString()).ToList();

    private static List<string> PresetsOf(GameData data) => data.Stage.Presets.Select(p => p.Id).ToList();

    private static List<string> TypesOf(GameData data) => data.Companions.Types.Select(t => t.Id).ToList();

    private static IReadOnlyList<string> Names(
        JsonElement plan, string field, IReadOnlyList<string> standard, IReadOnlyList<string> allowed)
    {
        if (!plan.TryGetProperty(field, out var value))
        {
            return standard;
        }

        var given = List(value, field, v => v.ValueKind == JsonValueKind.String ? v.GetString() : null);
        if (given.FirstOrDefault(n => !allowed.Contains(n)) is { } unknown)
        {
            throw new PlanException(field, $"ไม่รู้จัก '{unknown}' เลือกได้ {string.Join(", ", allowed)}");
        }

        return allowed.Where(given.Contains).ToList();
    }

    private static IReadOnlyList<int> Numbers(
        JsonElement plan, string field, IReadOnlyList<int> standard, IReadOnlyList<int> allowed)
    {
        if (!plan.TryGetProperty(field, out var value))
        {
            return standard;
        }

        var given = List(
            value, field,
            v => v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n.ToString() : null);
        if (given.FirstOrDefault(n => !allowed.Any(a => a.ToString() == n)) is { } unknown)
        {
            throw new PlanException(field, $"ไม่มีค่า {unknown} เลือกได้ {string.Join(", ", allowed)}");
        }

        return allowed.Where(a => given.Contains(a.ToString())).ToList();
    }

    private static List<string> List(JsonElement value, string field, Func<JsonElement, string?> item)
    {
        if (value.ValueKind != JsonValueKind.Array)
        {
            throw new PlanException(field, "ต้องเป็นรายการ");
        }

        var given = value.EnumerateArray().Select(v => item(v) ?? throw new PlanException(field, "มีค่าผิดชนิด")).ToList();
        if (given.Count == 0)
        {
            throw new PlanException(field, "ต้องเลือกอย่างน้อย 1");
        }

        return given.Distinct().Count() == given.Count ? given : throw new PlanException(field, "มีค่าซ้ำ");
    }

    private static int Whole(JsonElement plan, string field, int standard, Func<int, bool> fits, string why)
    {
        if (!plan.TryGetProperty(field, out var value))
        {
            return standard;
        }

        return value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var n) && fits(n)
            ? n
            : throw new PlanException(field, why);
    }

    private static bool Flag(JsonElement plan, string field, bool standard)
    {
        if (!plan.TryGetProperty(field, out var value))
        {
            return standard;
        }

        return value.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? value.GetBoolean()
            : throw new PlanException(field, "ต้องเป็น true หรือ false");
    }
}
