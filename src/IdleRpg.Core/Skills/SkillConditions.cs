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
}
