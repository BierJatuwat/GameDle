namespace IdleRpg.Core;

public sealed record BoardConfig(int Cols, int Rows, int PlayerRows);

public sealed record PoisonConfig(int TotalBp, int DurationMs, int MaxStacks);

public sealed record BehaviorConfig(
    int RetargetRangeMultiplier, int FlankerSearchRange, int GuardBackMaxDistance, int RetreatCooldownMs)
{
    /// <summary>How long a unit waits outside a lingering area before it walks through.</summary>
    public int HazardWaitMs { get; init; }
}

/// <summary>Thresholds of the default per-category skill conditions.</summary>
public sealed record SkillConditionConfig(int FinisherHpBelowBp, int HealHpBelowBp, int BuffEnemyRange)
{
    /// <summary>Adjacent enemies that make a unit want to escape.</summary>
    public int EscapeAdjacentEnemies { get; init; }

    /// <summary>Below this HP one adjacent enemy is enough to escape.</summary>
    public int EscapeHpBelowBp { get; init; }

    /// <summary>Enemies an engaging move must hit when the target is already in reach.</summary>
    public int EngageMinHits { get; init; }

    /// <summary>HP below which an ally beside an enemy is rescued.</summary>
    public int RescueHpBelowBp { get; init; }

    /// <summary>A character below this share of HP comes before companions and summons.</summary>
    public int AllyHpBelowBp { get; init; }

    /// <summary>How far back damage dealt counts when a damage buff picks its friend.</summary>
    public int DamageWindowMs { get; init; }
}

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

    /// <summary>Every tag, and every event a trigger can listen for.</summary>
    public TagRegistry Tags { get; init; } = TagRegistry.None;

    public EventRegistry Events { get; init; } = EventRegistry.None;

    /// <summary>The pool of capacity a loadout must fit in, and its discounts.</summary>
    public CapacityConfig Capacity { get; init; } = null!;

    /// <summary>The most evasion a target brings to a hit roll, from every source together.</summary>
    public int EvasionCapBp { get; init; }

    /// <summary>How much of the remaining cooldown an interrupted cast keeps.</summary>
    public int InterruptedCooldownBp { get; init; }

    /// <summary>Enemies an area skill must reach before the default condition casts it.</summary>
    public int AoeMinTargets { get; init; }
}
