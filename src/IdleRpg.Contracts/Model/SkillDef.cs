using System;
using System.Collections.Generic;
using System.Linq;

namespace IdleRpg.Core;

/// <summary>Only the size property matching Type is non-zero.</summary>
public sealed record ShapeDef(
    ShapeType Type, int Radius = 0, int Depth = 0, int Length = 0, int Width = 0, int Count = 0);

/// <summary>RequiresTag, when set, limits the skill to units with that tag.</summary>
public sealed record TargetingDef(
    int Range, ShapeDef Shape, Affects Affects, bool LockCellAtCastStart, UnitTag? RequiresTag = null);

/// <summary>Either a named skill, or any skill of the class with the given unlock level.</summary>
public sealed record SkillRequirement(string? SkillId, int? AnyOfUnlockLevel, int Level);

public sealed record SkillClassDef(
    ClassId Class, int UnlockLevel, IReadOnlyList<SkillRequirement> Requires);

/// <summary>
/// The movement of a skill, done when it goes off and before its effects. How far is the targeting
/// range. Carry is how many adjacent allies come along.
/// </summary>
public sealed record MobilityDef(MobilityPurpose Purpose, MobilityMode Mode, MobilityStyle Style, int Carry = 0)
{
    /// <summary>How far a mode that shoots and gives ground may move; its targeting is the shot.</summary>
    public int Retreat { get; init; }
}

/// <summary>More targets for each upcast rank, taken from around the one aimed at.</summary>
public sealed record ExtraTargetsDef(int PerRank, int Radius);

/// <summary>Passives have no category, note type or targeting.</summary>
public sealed record SkillDef(
    string Id,
    string Name,
    SkillKind Kind,
    IReadOnlyList<SkillClassDef> Classes,
    int MaxLevel,
    SkillCategory? Category,
    NoteType? NoteType,
    IReadOnlyList<string> Tags,
    int CooldownMs,
    int CastTimeMs,
    bool IsBig,
    TargetingDef? Targeting,
    IReadOnlyList<EffectDef> Effects)
{
    /// <summary>What the skill becomes with a weapon of another group than the one it is written for.</summary>
    public IReadOnlyList<SkillForm> Forms { get; init; } = Array.Empty<SkillForm>();

    /// <summary>
    /// A skill of a class that attacks with whichever of its two atk is higher. Set on loading, from the class data.
    /// </summary>
    public bool UsesHigherAtk { get; init; }

    /// <summary>The range is the held weapon's when that reaches farther than the targeting range.</summary>
    public bool UsesWeaponRange { get; init; }

    /// <summary>
    /// Whether it attacks with the weapon held: "any", the id of the one weapon it does that with, or "none".
    /// </summary>
    public string? WeaponAttack { get; init; }

    public bool AttacksWith(string weapon) => WeaponAttack == "any" || WeaponAttack == weapon;

    /// <summary>
    /// Set where a skill does more than one thing for a friend; otherwise the engine reads it from the effects.
    /// </summary>
    public BuffPurpose? Purpose { get; init; }

    /// <summary>Set for skills of the mobility category.</summary>
    public MobilityDef? Mobility { get; init; }

    /// <summary>What equipping it costs at rank 0; 0 for passives.</summary>
    public int Capacity { get; init; }

    /// <summary>What each upcast rank adds to the cost.</summary>
    public int CapacityPerRank { get; init; }

    /// <summary>Set for a skill that takes more targets the higher the rank it is equipped at.</summary>
    public ExtraTargetsDef? ExtraTargets { get; init; }

    /// <summary>
    /// A passive that makes every skill outside its own classes' trees cheaper, by this share at its
    /// level. Null for every other skill.
    /// </summary>
    public ScaledValue? CapacityDiscountBp { get; init; }

    /// <summary>A passive that adds to the capacity pool at its level. Null for every other skill.</summary>
    public ScaledValue? CapacityBonus { get; init; }

    /// <summary>A passive that lets a weapon be worn in the other hand and strike with it.</summary>
    public OffHandDef? OffHand { get; init; }

    public IReadOnlyList<AwakeDef> Awakes { get; init; } = Array.Empty<AwakeDef>();

    /// <summary>Added by awakes: applied once to the caster on each cast.</summary>
    public IReadOnlyList<EffectDef> SelfEffects { get; init; } = Array.Empty<EffectDef>();

    /// <summary>Added by awakes.</summary>
    public IReadOnlyList<SkillTrait> Traits { get; init; } = Array.Empty<SkillTrait>();

    /// <summary>The cooldown loses CooldownStepMs for every CooldownStepEvery levels; 0 for a fixed one.</summary>
    public int CooldownStepEvery { get; init; }

    /// <summary>Set by a skill patch: the skill goes off several times.</summary>
    public CopiesDef? Copies { get; init; }

    public int CooldownStepMs { get; init; }

    public int CooldownAt(int level) =>
        CooldownStepEvery > 0 ? Math.Max(0, CooldownMs - CooldownStepMs * (level / CooldownStepEvery)) : CooldownMs;

    /// <summary>The further pairs of this passive, when the build has earned them.</summary>
    public OffHandMastery? Mastered(CharacterBuild build)
    {
        if (OffHand?.Mastery is not { } mastery || build.LevelOf(Id) < mastery.SkillLevel)
        {
            return null;
        }

        foreach (var taught in Classes)
        {
            var level = 0;
            foreach (var taken in build.ClassLevels)
            {
                level += taken == taught.Class ? 1 : 0;
            }

            if (level >= mastery.ClassLevel)
            {
                return mastery;
            }
        }

        return null;
    }

    public SkillTrait? Trait(string name) => Traits.FirstOrDefault(t => t.Name == name);
}

/// <summary>
/// Which weapon the first hand must hold, which may go in the other, and how hard the other strikes.
/// </summary>
public sealed record OffHandDef(IReadOnlyList<string> Main, IReadOnlyList<string> Weapons, ScaledValue ScaleBp)
{
    /// <summary>More pairs the passive opens once it and its class are far enough. Null for none.</summary>
    public OffHandMastery? Mastery { get; init; }
}

/// <summary>
/// The skill level and the class level the further pairs ask for, what they are, and the capacity they add
/// while worn. A two-handed weapon named here may be held in each hand.
/// </summary>
public sealed record OffHandMastery(
    int SkillLevel, int ClassLevel, IReadOnlyList<string> Main, IReadOnlyList<string> Weapons, int Capacity);
