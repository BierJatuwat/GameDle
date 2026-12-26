namespace IdleRpg.Core;

public sealed record BoardConfig(int Cols, int Rows, int PlayerRows);

public sealed record PoisonConfig(int TotalBp, int DurationMs, int MaxStacks);

public sealed record BehaviorConfig(
    int RetargetRangeMultiplier, int FlankerSearchRange, int GuardBackMaxDistance, int RetreatCooldownMs);

/// <summary>Thresholds of the default per-category skill conditions.</summary>
public sealed record SkillConditionConfig(int FinisherHpBelowBp, int HealHpBelowBp, int BuffEnemyRange);

public sealed record CombatConfig(
    int TickMs,
    int MaxDurationMs,
    BoardConfig Board,
    int HitMinBp,
    int HitMaxBp,
    int StatusMinBp,
    int StatusMaxBp,
    int VarianceMinBp,
    int VarianceMaxBp,
    int BasicAttackBp,
    int ActionLockMs,
    int BigCastTimeMs,
    int BigCooldownThresholdMs,
    int DefaultSlowBp,
    int BossStatusImmunityMs,
    PoisonConfig Poison,
    int TreeSynergyBpPerLevel,
    int MaxActiveSlots,
    int MaxGaugeUses,
    int OverTimeIntervalMs,
    int DamageModifierMinBp,
    BehaviorConfig Behavior,
    int ChainHopRange,
    SkillConditionConfig SkillConditions,
    int SleepWakeBonusBp,
    int TriggerMaxDepth,
    ProgressionConfig Progression)
{
    /// <summary>Armor and resist reduce damage by constant / (constant + defense).</summary>
    public int ArmorConstant { get; init; }
}
