using System;
using System.Collections.Generic;

namespace IdleRpg.Core;

/// <summary>Weapon groups. A class's own weapon is in Melee; every other group comes from weapons data.</summary>
public static class WeaponGroups
{
    public const string Melee = "melee";
}

/// <summary>
/// How a skill comes out with a weapon of this group. What a form leaves null or empty stays as the
/// skill has it. Level, capacity, MP, cooldown, tree, synergy and upcast rank never change.
/// </summary>
public sealed record SkillForm(string Group, string Name)
{
    public TargetingDef? Targeting { get; init; }

    /// <summary>Scales the damage of the skill, after its awakes.</summary>
    public int? DamageScaleBp { get; init; }

    /// <summary>Added to the skill's effects; a displacement goes before them.</summary>
    public IReadOnlyList<EffectDef> Effects { get; init; } = Array.Empty<EffectDef>();

    /// <summary>Removes the skill's own displacement, including one an awake added.</summary>
    public bool DropDisplace { get; init; }

    public MobilityDef? Mobility { get; init; }
}

/// <summary>Where an awake that changes the aim aims in one form.</summary>
public sealed record FormTargeting(string Group, TargetingDef Targeting);
