using System.Collections.Generic;

namespace IdleRpg.Core;

/// <summary>Base + PerLevel x (level - 1) + StepValue x floor(level / StepEvery).</summary>
public sealed record ScaledValue(int Base, int PerLevel, int StepEvery = 0, int StepValue = 0)
{
    public int At(int level) =>
        checked(Base + PerLevel * (level - 1) + (StepEvery > 0 ? StepValue * (level / StepEvery) : 0));
}

public abstract record EffectDef;

public sealed record BonusVsDef(UnitTag Tag, int BonusBp);

public sealed record DamageEffect(
    AtkType Atk, ScaledValue Value, int Hits, int HitsPerLevel, bool NeverMiss,
    BonusVsDef? BonusVs, bool Retarget) : EffectDef
{
    /// <summary>The element of this part of the skill, in place of the skill's own.</summary>
    public string? Element { get; init; }
}

/// <summary>Scales from Atk, or from the target's max HP when Atk is null.</summary>
public sealed record HealEffect(AtkType? Atk, ScaledValue Value) : EffectDef;

/// <summary>Scales from Atk, or from the target's max HP when Atk is null.</summary>
public sealed record ShieldEffect(AtkType? Atk, ScaledValue Value, int DurationMs) : EffectDef;

/// <summary>A heal with a null Atk scales from the target's max HP.</summary>
public sealed record OverTimeEffect(
    OverTimeKind Kind, StatusId? Status, AtkType? Atk, ScaledValue Total, int DurationMs) : EffectDef;

public sealed record StatusEffect(
    StatusId Status, int DurationMs, int ValueBp, ScaledValue ChanceBp) : EffectDef
{
    /// <summary>Added to ValueBp for each level above 1. For poison the value is extra damage.</summary>
    public int ValuePerLevelBp { get; init; }
}

/// <summary>Strengthens the caster's next direct hit.</summary>
public sealed record NextHitEffect(ScaledValue DamageBp, bool Crit) : EffectDef;

/// <summary>DurationMs is null for permanent (passive) modifiers.</summary>
public sealed record ModifierEffect(
    string Stat, ScaledValue Value, int? DurationMs, Affects Target, string? Choice) : EffectDef;

/// <summary>Distance is how far a push or pull goes, or the farthest an emerge may be.</summary>
public sealed record DisplaceEffect(DisplaceMode Mode, int Distance) : EffectDef
{
    public int MinDistance { get; init; }
}

public sealed record AreaEffect(
    int DurationMs, int IntervalMs, IReadOnlyList<EffectDef> Effects) : EffectDef;

public sealed record SummonEffect(string UnitId, int Count, int DurationMs, string StatsFrom) : EffectDef
{
    /// <summary>Damage of one summon over its whole duration, or of its one strike per enemy.</summary>
    public ScaledValue Total { get; init; } = new ScaledValue(0, 0);

    public int IntervalMs { get; init; } = 1000;

    public int Range { get; init; } = 1;

    /// <summary>Share of the caster's max HP; 0 takes no cell and cannot be attacked.</summary>
    public int HpShareBp { get; init; }

    public bool OncePerEnemy { get; init; }

    public bool Moves { get; init; }
}

public sealed record TriggerEffect(
    string On, IReadOnlyList<EffectDef> Effects, int? DurationMs, int InternalCooldownMs) : EffectDef
{
    /// <summary>Only occurrences with these tags set the trigger off; null is every one.</summary>
    public TagFilterDef? Filter { get; init; }

    /// <summary>"doer" or "receiver" to hear the event from that end; null takes the event's own.</summary>
    public string? View { get; init; }
}

/// <summary>Parameter values are kept as their source text for the handler to interpret.</summary>
public sealed record CustomEffect(
    string Handler, IReadOnlyDictionary<string, string> Params) : EffectDef;
