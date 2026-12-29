using System.Collections.Generic;

namespace IdleRpg.Core;

public sealed record EnemySkillDef(
    string Id, int CooldownMs, int InitialCooldownMs, int CastTimeMs, bool IsBig,
    TargetingDef Targeting, IReadOnlyList<EffectDef> Effects)
{
    /// <summary>What the skill is for, and so when it is used; null is used whenever it can be.</summary>
    public SkillCategory? Category { get; init; }

    public IReadOnlyList<string> Tags { get; init; } = new[] { "physical" };

    /// <summary>Set for a skill that waits until a friend is below this share of max HP.</summary>
    public int? AllyHpBelowBp { get; init; }
}

public sealed record EnemyDef(
    string Id,
    string Name,
    IReadOnlyList<UnitTag> Tags,
    int HpScaleBp,
    int AtkScaleBp,
    int AttackRange,
    int Armor,
    int MagicResist,
    int EvasionBp,
    Behavior Behavior,
    IReadOnlyList<EnemySkillDef> Skills)
{
    /// <summary>Time to walk one cell as a share of the common time; above 10000 is slower.</summary>
    public int MoveMsScaleBp { get; init; } = 10000;

    /// <summary>Max HP and attack at level 1, for fights built from a level and not from a preset.</summary>
    public int BaseHp { get; init; }

    public int BaseAtk { get; init; }

    /// <summary>A line for the pages that list enemies.</summary>
    public string About { get; init; } = "";
}
