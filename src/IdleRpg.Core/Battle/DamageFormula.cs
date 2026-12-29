using System;

namespace IdleRpg.Core;

/// <summary>Hit chance and damage (docs/engine/02 section 7). Every step rounds down.</summary>
public static class DamageFormula
{
    public static int HitChanceBp(CombatConfig config, int accuracyBp, int bonusBp, int evasionBp) =>
        Math.Max(config.HitMinBp, Math.Min(config.HitMaxBp, accuracyBp + bonusBp - evasionBp));

    /// <summary>The attack value used and whether it is checked against armor (P) or resist (M).</summary>
    public static (int Atk, AtkType Type) SelectAtk(AtkType atk, int pAtk, int mAtk)
    {
        var type = atk == AtkType.Max ? (mAtk > pAtk ? AtkType.M : AtkType.P) : atk;
        return (type == AtkType.M ? mAtk : pAtk, type);
    }

    public static int Damage(
        CombatConfig config,
        int atk,
        int skillBp,
        int damageDealtBp,
        int damageTakenBp,
        bool crit,
        int critDamageBp,
        int varianceBp,
        int defense) =>
        Explain(config, atk, skillBp, damageDealtBp, damageTakenBp, crit, critDamageBp, varianceBp, defense).Result;

    /// <summary>The same sum as <see cref="Damage"/>, with what it came to after each step.</summary>
    public static DamageSteps Explain(
        CombatConfig config,
        int atk,
        int skillBp,
        int damageDealtBp,
        int damageTakenBp,
        bool crit,
        int critDamageBp,
        int varianceBp,
        int defense)
    {
        var dealt = Math.Max(config.DamageModifierMinBp, damageDealtBp);
        var taken = Math.Max(config.DamageModifierMinBp, damageTakenBp);
        var armor = Math.Max(0, defense);
        var skill = Bp.Mul(atk, skillBp);
        var afterDealt = Bp.Mul(skill, Bp.One + dealt);
        var afterTaken = Bp.Mul(afterDealt, Bp.One + taken);
        var afterCrit = crit ? Bp.Mul(afterTaken, critDamageBp) : afterTaken;
        var rolled = Bp.Mul(afterCrit, varianceBp);
        var reduced = checked(rolled * config.ArmorConstant) / (config.ArmorConstant + armor);
        return new DamageSteps(
            atk, skillBp, skill, dealt, afterDealt, taken, afterTaken, crit, critDamageBp, afterCrit, varianceBp,
            rolled, armor, config.ArmorConstant, (int)Math.Max(1, Math.Min(int.MaxValue, reduced)));
    }
}

/// <summary>One damage sum, step by step. Each number after a bp is what stands after applying it.</summary>
public readonly record struct DamageSteps(
    int Atk, int SkillBp, long AfterSkill, int DealtBp, long AfterDealt, int TakenBp, long AfterTaken, bool Crit,
    int CritDamageBp, long AfterCrit, int VarianceBp, long AfterVariance, int Defense, int ArmorConstant,
    int Result);
