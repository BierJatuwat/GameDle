using System;
using System.Collections.Generic;

namespace IdleRpg.Core;

/// <summary>A behavior the engine knows by name, for what a plain effect cannot express.</summary>
public sealed record SkillTrait(string Name, int Value = 0, int Radius = 0)
{
    /// <summary>How many of something the trait asks for before it pays.</summary>
    public int Count { get; init; }

    /// <summary>How long what the trait grants lasts; 0 when it grants nothing that lasts.</summary>
    public int DurationMs { get; init; }

    /// <summary>The share of max HP the trait asks for, for the ones bought with HP.</summary>
    public int CostBp { get; init; }

    /// <summary>Below this share of max HP the trait neither asks nor pays.</summary>
    public int FloorBp { get; init; }

    public const string ResetCooldownOnCrit = "resetCooldownOnCrit";
    public const string GaugePerTarget = "gaugePerTarget";
    public const string InterruptsBig = "interruptsBig";
    public const string Cleanse = "cleanse";
    public const string SplashHeal = "splashHealBp";
    public const string PiercesShields = "piercesShields";
    public const string SpreadHits = "spreadHits";
    public const string SpellCount = "spellCount";
    public const string SleepWakeBonus = "sleepWakeBonusBp";
    public const string SleepDrain = "sleepDrainBp";
    public const string NextSpellOnShieldBreak = "nextSpellOnShieldBreakBp";
    public const string ExplodeOnShieldBreak = "explodeOnShieldBreak";
    public const string ExplodeOnBurningDeath = "explodeOnBurningDeath";
    public const string DoubleBelowHp = "doubleBelowHp";
    public const string ResetAndDashOnKill = "resetAndDashOnKill";
    public const string CooldownCutOnSneak = "cooldownCutOnSneak";
    public const string ArmorPierce = "armorPierceBp";
    public const string StrikeNextOnKill = "strikeNextOnKill";
    public const string OverTimeCanCrit = "overTimeCanCrit";
    public const string PoisonMaxStacks = "poisonMaxStacks";
    public const string PoisonPersists = "poisonPersists";
    public const string PoisonAroundSelf = "poisonAroundSelf";
    public const string StartHidden = "startHidden";
    public const string CritBeforeMs = "critBeforeMs";
    public const string StealthOnKill = "stealthOnKillMs";
    public const string TargetsFarthest = "targetsFarthest";
    public const string RaiseOnKill = "raiseOnKillMs";
    public const string Centers = "centers";
    public const string DriftsForward = "driftsForward";
    public const string StrikesOnEntry = "strikesOnEntry";
    public const string GuideHits = "guideHits";
    public const string GuideRadiant = "guideRadiantBp";
    public const string Lifesteal = "lifestealBp";
    public const string HpForDamage = "hpForDamageBp";
    public const string CleanseTarget = "cleanseTarget";
    public const string OverhealScale = "overhealScaleBp";
    public const string SmiteAfterHeal = "smiteAfterHealBp";
    public const string CastAtStart = "castAtStart";
    public const string FollowsCaster = "followsCaster";
    public const string PullInstead = "pullInstead";

    /// <summary>
    /// The skill also takes up to Value more units of the tag it requires, the nearest to the one it
    /// aimed at within Radius cells, passing over those that already have its status.
    /// </summary>
    public const string ExtraTargets = "extraTargets";
    public const string FreeOnCharge = "freeCastOnCharge";
    public const string FreeOnEvade = "freeCastOnEvade";
    public const string GlowNote = "glowNote";
    public const string ShieldToHeal = "shieldToHeal";
    public const string CastBeforeBigHit = "castBeforeBigHit";

    // Awakes of the skills with two forms.
    public const string FirstHitBonus = "firstHitBonusBp";
    public const string CooldownCutOnHits = "cooldownCutOnHits";
    public const string BonusVsStatused = "bonusVsStatusedBp";
    public const string CooldownCutOnCrit = "cooldownCutOnCritMs";
    public const string ResetCooldownOnKill = "resetCooldownOnKill";

    // Mobility skills.
    public const string CarryAllies = "carryAllies";
    public const string ResetOnNextHitKill = "resetOnNextHitKill";
    public const string CooldownOnKill = "cooldownOnKillBp";
    public const string CooldownLeftOnDodge = "cooldownLeftOnDodgeBp";
    public const string PushAtOrigin = "pushAtOrigin";
    public const string SelfShare = "selfShareBp";
    public const string GainCharge = "gainCharge";
    public const string DazeAtOrigin = "dazeAtOrigin";
    public const string NextSpell = "nextSpellBp";

    public static readonly IReadOnlyList<string> Known = new[]
    {
        ResetCooldownOnCrit, GaugePerTarget, InterruptsBig, Cleanse, SplashHeal, PiercesShields, SpreadHits,
        SpellCount, SleepWakeBonus, SleepDrain, NextSpellOnShieldBreak, ExplodeOnShieldBreak, ExplodeOnBurningDeath,
        DoubleBelowHp, ResetAndDashOnKill, CastBeforeBigHit,
        CooldownCutOnSneak, ArmorPierce, StrikeNextOnKill, OverTimeCanCrit, PoisonMaxStacks, PoisonPersists,
        PoisonAroundSelf, StartHidden, CritBeforeMs, StealthOnKill, TargetsFarthest,
        RaiseOnKill, Centers, DriftsForward, StrikesOnEntry,
        GuideHits, GuideRadiant, Lifesteal, HpForDamage, CleanseTarget, OverhealScale, SmiteAfterHeal, CastAtStart, FollowsCaster,
        PullInstead, FreeOnCharge, FreeOnEvade, GlowNote, ShieldToHeal,
        CarryAllies, ResetOnNextHitKill, CooldownOnKill, CooldownLeftOnDodge, PushAtOrigin, SelfShare, GainCharge,
        DazeAtOrigin, NextSpell,
        FirstHitBonus, CooldownCutOnHits, BonusVsStatused, CooldownCutOnCrit, ResetCooldownOnKill,
    };
}

/// <summary>What one awake changes. Scales are basis points of the current value.</summary>
public sealed record AwakePatch
{
    public IReadOnlyList<EffectDef> Effects { get; init; } = Array.Empty<EffectDef>();

    /// <summary>Applied once to the caster on each cast.</summary>
    public IReadOnlyList<EffectDef> SelfEffects { get; init; } = Array.Empty<EffectDef>();

    public IReadOnlyList<SkillTrait> Traits { get; init; } = Array.Empty<SkillTrait>();

    public TargetingDef? Targeting { get; init; }

    /// <summary>The same change of aim in each other form of the skill.</summary>
    public IReadOnlyList<FormTargeting> FormTargeting { get; init; } = Array.Empty<FormTargeting>();

    public SkillCategory? Category { get; init; }

    public int? Hits { get; init; }

    public int? DamageScaleBp { get; init; }

    public int? HealScaleBp { get; init; }

    public int? ShieldScaleBp { get; init; }

    /// <summary>Scales damage over time.</summary>
    public int? OverTimeScaleBp { get; init; }

    public int? ModifierScaleBp { get; init; }

    public int? StatusDurationMs { get; init; }

    public int? CooldownScaleBp { get; init; }

    /// <summary>The skill goes off several times at once.</summary>
    public CopiesDef? Copies { get; init; }
}

/// <summary>How many times a skill goes off, at what share of its strength, and whether one unit may take more than one.</summary>
public sealed record CopiesDef(int Count, int DamageScaleBp, bool RepeatTargets);

/// <summary>Either one patch, or Choices the player picks one of.</summary>
public sealed record AwakeDef(int Tier, AwakePatch? Patch, IReadOnlyList<AwakePatch> Choices)
{
    /// <summary>
    /// A build that names no choice gets the first. Set where a choice was added to a skill that saved
    /// builds may already carry.
    /// </summary>
    public bool DefaultsToFirst { get; init; }
}
