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
}
