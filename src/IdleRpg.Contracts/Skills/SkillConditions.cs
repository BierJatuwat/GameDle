namespace IdleRpg.Core;

/// <summary>
/// Player-chosen conditions that replace a skill's category default. Every set field must hold.
/// Thresholds are basis points of the maximum value.
/// </summary>
public sealed record SkillConditions
{
    public int? SelfHpBelowBp { get; init; }

    public int? AllyHpBelowBp { get; init; }

    public int? TargetHpBelowBp { get; init; }

    public int? MinTargets { get; init; }

    public int? MpAboveBp { get; init; }

    public bool EnemyCastingBig { get; init; }

    public StatusId? TargetHasStatus { get; init; }

    public StatusId? TargetLacksStatus { get; init; }

    public bool BossOnly { get; init; }

    public int? AdjacentEnemiesAtLeast { get; init; }

    /// <summary>The caster stands where an enemy's big cast or lingering area will hit.</summary>
    public bool InDangerArea { get; init; }
}
