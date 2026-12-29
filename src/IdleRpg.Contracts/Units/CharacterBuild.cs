using System;
using System.Collections.Generic;
using System.Linq;

namespace IdleRpg.Core;

public sealed record SkillLevel(string SkillId, int Level);

/// <summary>Skill levels bought with one class's points.</summary>
public sealed record SpentPoint(string SkillId, ClassId From, int Points);

/// <summary>An active skill in priority order. Null Conditions means the category default.</summary>
public sealed record LoadoutEntry(string SkillId, SkillConditions? Conditions = null)
{
    /// <summary>The upcast rank it is equipped at; null takes the highest the skill has opened.</summary>
    public int? Rank { get; init; }
}

/// <summary>The companion brought along. A null StartCell picks one beside the owner.</summary>
public sealed record CompanionChoice(string Type, IReadOnlyList<string> Skills, HexCell? StartCell = null);

/// <summary>A gauge use the player opened. Null Condition means "whenever the gauge is full".</summary>
public sealed record GaugeUseChoice(string UseId, SkillConditions? Condition = null);

/// <summary>Points put into each stat. All zero leaves the character as its classes make it.</summary>
public sealed record StatAllocation(int Str = 0, int Agi = 0, int Vit = 0, int Int = 0, int Dex = 0, int Luk = 0)
{
    public static readonly StatAllocation None = new StatAllocation();

    public int Of(StatId stat) => stat switch
    {
        StatId.Str => Str,
        StatId.Agi => Agi,
        StatId.Vit => Vit,
        StatId.Int => Int,
        StatId.Dex => Dex,
        StatId.Luk => Luk,
        _ => throw new ArgumentOutOfRangeException(nameof(stat)),
    };

    public StatAllocation With(StatId stat, int value) => stat switch
    {
        StatId.Str => this with { Str = value },
        StatId.Agi => this with { Agi = value },
        StatId.Vit => this with { Vit = value },
        StatId.Int => this with { Int = value },
        StatId.Dex => this with { Dex = value },
        StatId.Luk => this with { Luk = value },
        _ => throw new ArgumentOutOfRangeException(nameof(stat)),
    };
}

/// <summary>
/// Everything the player decides about a character before a fight (docs/character/03 section 9).
/// ClassLevels is the class history in the order taken.
/// </summary>
public sealed record CharacterBuild(
    string Name,
    IReadOnlyList<ClassId> ClassLevels,
    IReadOnlyList<SkillLevel> SkillLevels,
    IReadOnlyList<LoadoutEntry> Loadout)
{
    /// <summary>Job level inside the last class level; earlier ones are complete.</summary>
    public int CurrentJobLevel { get; init; } = 20;

    /// <summary>Separate from class levels. It only hands out stat points.</summary>
    public int CharacterLevel { get; init; } = 1;

    public StatAllocation Stats { get; init; } = StatAllocation.None;

    /// <summary>
    /// Where each point came from. When present it defines the skill levels and SkillLevels is
    /// ignored; null states levels directly, for test builds, and points are not counted.
    /// </summary>
    public IReadOnlyList<SpentPoint>? SpentPoints { get; init; }

    /// <summary>Skill id to the chosen tier 2 awake, 0 or 1.</summary>
    public IReadOnlyDictionary<string, int> AwakeChoices { get; init; } = new Dictionary<string, int>();

    public IReadOnlyDictionary<ClassId, IReadOnlyList<string>> Subclasses { get; init; } =
        new Dictionary<ClassId, IReadOnlyList<string>>();

    /// <summary>Class names that the game does not have, kept so that validation can name them.</summary>
    public IReadOnlyList<string> UnknownClasses { get; init; } = Array.Empty<string>();

    /// <summary>Null takes the first class's default.</summary>
    public Behavior? Behavior { get; init; }

    /// <summary>A weapon id; null is the class's own weapon.</summary>
    public string? Weapon { get; init; }

    public string? Element { get; init; }

    /// <summary>What is worn, by position key (see SlotDef.Key).</summary>
    public IReadOnlyDictionary<string, ItemInstance> Equipment { get; init; } =
        new Dictionary<string, ItemInstance>();

    /// <summary>In priority order; null opens each class's base mechanic.</summary>
    public IReadOnlyList<GaugeUseChoice>? GaugeUses { get; init; }

    public HexCell? StartCell { get; init; }

    public CompanionChoice? Companion { get; init; }

    /// <summary>A Bard's Magical Secrets: active skills taken from other classes.</summary>
    public IReadOnlyList<string> MagicalSecrets { get; init; } = Array.Empty<string>();

    /// <summary>The player's own conditions for a Bard's songs, by song id.</summary>
    public IReadOnlyDictionary<string, SkillConditions> SongConditions { get; init; } =
        new Dictionary<string, SkillConditions>();

    public int LevelOf(string skillId) =>
        SpentPoints is { } spent
            ? spent.Where(p => p.SkillId == skillId).Sum(p => p.Points)
            : SkillLevels.FirstOrDefault(s => s.SkillId == skillId)?.Level ?? 0;

    /// <summary>Ids of the skills the build names, each once, in the order first named.</summary>
    public IEnumerable<string> LearnedSkillIds() =>
        (SpentPoints?.Select(p => p.SkillId) ?? SkillLevels.Select(s => s.SkillId)).Distinct();
}
