using System.Collections.Generic;

namespace IdleRpg.Core;

/// <summary>
/// One thing an item does. Base values, rolled rows, set bonuses and the powers of a unique are all lists
/// of these; they differ only in where they come from. Value is the number that rolls: an amount, or for
/// a trigger its chance in basis points (0 for always).
/// </summary>
public abstract record ItemEffect
{
    public int Value { get; init; }

    /// <summary>Only while this holds during a fight; only the conditions about oneself.</summary>
    public SkillConditions? While { get; init; }

    /// <summary>The name of the kind of effect, as written in the data.</summary>
    public abstract string Type { get; }
}

public sealed record StatBonus(StatId Stat) : ItemEffect
{
    public override string Type => "stat";
}

/// <summary>An amount added to one number of the unit; see ItemStats.Flats.</summary>
public sealed record FlatBonus(string Stat) : ItemEffect
{
    public override string Type => "flat";
}

/// <summary>A share for the whole fight, on everything or only on what the filter matches.</summary>
public sealed record ModifierBonus(string Stat) : ItemEffect
{
    public TagFilterDef? Filter { get; init; }

    public override string Type => "modifier";
}

public sealed record CapacityGrant : ItemEffect
{
    public override string Type => "capacity";
}

/// <summary>Skills named by id, or by their tags (kind, element, keyword, class, role).</summary>
public sealed record SkillSelector(string? SkillId, TagFilterDef? Tags);

public sealed record SkillLevelBonus(SkillSelector Skills) : ItemEffect
{
    public override string Type => "skillLevel";
}

/// <summary>A skill that only the item gives.</summary>
public sealed record SkillGrant(SkillDef Skill) : ItemEffect
{
    public override string Type => "grantSkill";
}

public sealed record ItemTrigger(TriggerEffect Trigger) : ItemEffect
{
    public override string Type => "trigger";
}

public sealed record SkillPatchBonus(SkillSelector Skills, AwakePatch Patch) : ItemEffect
{
    public override string Type => "skillPatch";
}

/// <summary>"pAtk" or "mAtk" grows with the points in another stat.</summary>
public sealed record StatConvert(string Attack, StatId From) : ItemEffect
{
    public override string Type => "convert";
}

/// <summary>A named rule: a custom effect handler run on the wearer when the fight starts.</summary>
public sealed record RuleGrant(string Rule, IReadOnlyDictionary<string, string> Params) : ItemEffect
{
    public override string Type => "rule";
}

/// <summary>A rule the data may name, with the parameters it takes.</summary>
public sealed record RuleDef(string Name, IReadOnlyList<string> Params);

/// <summary>The rules the game comes with. A project that adds one gives the loader its RuleDef too.</summary>
public static class ItemRules
{
    /// <summary>Burns the wearer puts on may stand on one unit this many times.</summary>
    public const string BurnStacks = "burnStacks";

    /// <summary>The wearer's fire skills set off what is left of a burn on what they hit.</summary>
    public const string DetonateBurn = "detonateBurn";

    public static readonly IReadOnlyList<RuleDef> Known = new[]
    {
        new RuleDef(BurnStacks, new[] { "stacks" }),
        new RuleDef(DetonateBurn, System.Array.Empty<string>()),
    };
}

/// <summary>The names item data may use.</summary>
public static class ItemStats
{
    public const string PAtk = "pAtk";
    public const string MAtk = "mAtk";

    public static readonly IReadOnlyList<string> Flats = new[]
    {
        "maxHp", PAtk, MAtk, "armor", "magicResist", "attackRange", "attackIntervalMs", "moveMsPerHex",
        "accuracyBp", "evasionBp", "critChanceBp", "critDamageBp", "statusPowerBp", "statusResistBp",
        "healPowerBp", "cooldownSpeedBp",
    };

    /// <summary>The flats that may carry a "while": the engine reads them as the fight goes.</summary>
    public static readonly IReadOnlyList<string> ConditionalFlats = new[] { PAtk, MAtk, "armor", "magicResist" };

    public static readonly IReadOnlyList<string> Modifiers = new[]
    {
        "damageDealtBp", "damageTakenBp", "pAtkBp", "mAtkBp", "accuracyBp", "evasionBp", "armorBp",
        "magicResistBp", "critChanceBp", "critDamageBp", "statusPowerBp", "statusResistBp", "healPowerBp",
        "maxHpBp", "attackSpeedBp", "reflectBp", "shieldTakenBp", "statusDurationBp", "healTakenBp",
        "buffDurationBp",
    };

    /// <summary>The modifiers that may carry a tag filter.</summary>
    public static readonly IReadOnlyList<string> Filtered = new[]
    {
        "damageDealtBp", "damageTakenBp", "statusResistBp", "statusDurationBp", "healPowerBp",
    };
}
