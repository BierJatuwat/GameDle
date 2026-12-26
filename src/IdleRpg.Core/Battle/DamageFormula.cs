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
        int defense)
    {
        var d = Bp.Mul(atk, skillBp);
        d = Bp.Mul(d, Bp.One + Math.Max(config.DamageModifierMinBp, damageDealtBp));
        d = Bp.Mul(d, Bp.One + Math.Max(config.DamageModifierMinBp, damageTakenBp));
        if (crit)
        {
            d = Bp.Mul(d, critDamageBp);
        }

        d = Bp.Mul(d, varianceBp);
        d = checked(d * config.ArmorConstant) / (config.ArmorConstant + Math.Max(0, defense));
        return (int)Math.Max(1, Math.Min(int.MaxValue, d));
    }
}
