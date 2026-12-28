using System;
using System.Collections.Generic;
using System.Linq;

namespace IdleRpg.Core;

/// <summary>Which skills go with which weapon, and what a weapon does to them (docs/character/04).</summary>
public static class WeaponRules
{
    /// <summary>The weapon the build holds, or null for its class's own.</summary>
    public static WeaponDef? Held(IReadOnlyList<WeaponDef> weapons, CharacterBuild build) =>
        build.Weapon is { } id ? weapons.FirstOrDefault(w => w.Id == id) : null;

    /// <summary>A class's own weapon counts as melee, whatever its reach.</summary>
    public static bool Fits(SkillDef skill, WeaponDef? weapon)
    {
        var ranged = weapon is { AttackRange: > 1 };
        return skill.Weapon switch
        {
            SkillWeapon.Melee => !ranged,
            SkillWeapon.Ranged => ranged,
            _ => true,
        };
    }

    /// <summary>A single-target skill that goes by the weapon reaches as far as the weapon does.</summary>
    public static SkillDef Reach(SkillDef skill, WeaponDef? weapon) =>
        skill.UsesWeaponRange && weapon is not null && skill.Targeting is { Shape.Type: ShapeType.Single } targeting
            ? skill with { Targeting = targeting with { Range = Math.Max(targeting.Range, weapon.AttackRange) } }
            : skill;

    /// <summary>The weapon group a skill takes its form from.</summary>
    public static string Group(WeaponDef? weapon) => weapon?.Group ?? WeaponGroups.Melee;

    /// <summary>
    /// The skill as it comes out with the weapon at a level: its form for the weapon's group, if it has
    /// one, with the awakes of that level applied.
    /// </summary>
    public static SkillDef Resolve(
        SkillDef skill, WeaponDef? weapon, int level, int? choice, IReadOnlyList<int> awakeLevels)
    {
        var form = skill.Forms.FirstOrDefault(f => f.Group == Group(weapon));
        if (form is null)
        {
            return Awakening.Apply(skill, level, choice, awakeLevels);
        }

        // The awakes re-aim the form, not the skill it replaces.
        AwakePatch Aim(AwakePatch patch) => patch with
        {
            Targeting = patch.FormTargeting.FirstOrDefault(f => f.Group == form.Group)?.Targeting
                ?? (form.Targeting is null ? patch.Targeting : null),
        };

        var shaped = Awakening.Apply(
            skill with
            {
                Name = form.Name,
                Targeting = form.Targeting ?? skill.Targeting,
                Mobility = form.Mobility ?? skill.Mobility,
                Awakes = skill.Awakes
                    .Select(a => a with
                    {
                        Patch = a.Patch is null ? null : Aim(a.Patch),
                        Choices = a.Choices.Select(Aim).ToList(),
                    })
                    .ToList(),
            },
            level, choice, awakeLevels);
        var kept = shaped.Effects
            .Where(e => !(form.DropDisplace && e is DisplaceEffect))
            .Select(e => e is DamageEffect d && form.DamageScaleBp is { } scale
                ? d with
                {
                    Value = d.Value with
                    {
                        Base = (int)Bp.Mul(d.Value.Base, scale),
                        PerLevel = (int)Bp.Mul(d.Value.PerLevel, scale),
                        StepValue = (int)Bp.Mul(d.Value.StepValue, scale),
                    },
                }
                : e);
        // A form's own displacement happens before the blow; the rest of what it adds, after.
        return shaped with
        {
            Effects = form.Effects.Where(e => e is DisplaceEffect)
                .Concat(kept)
                .Concat(form.Effects.Where(e => e is not DisplaceEffect))
                .ToList(),
        };
    }
}
