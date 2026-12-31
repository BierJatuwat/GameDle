using System;
using System.Linq;

namespace IdleRpg.Core;

/// <summary>What stats cost and what they add to a unit (docs/character/03 section 8).</summary>
public static class StatRules
{
    private static readonly StatId[] All = (StatId[])Enum.GetValues(typeof(StatId));

    /// <summary>Stat points a character of this level has to spend.</summary>
    public static int Budget(StatConfig rules, int characterLevel) =>
        Math.Max(0, Math.Min(characterLevel, rules.MaxCharacterLevel)) * rules.PointsPerLevel;

    /// <summary>Stat points needed to raise one stat from 0 to this value, counted no further than the cap.</summary>
    public static int Cost(StatConfig rules, int value)
    {
        var total = 0;
        for (var point = 0; point < Math.Min(value, rules.StatCap); point++)
        {
            total += rules.BracketCosts[point / rules.BracketSize];
        }

        return total;
    }

    /// <summary>The price of the point after this value, or null at the cap.</summary>
    public static int? NextCost(StatConfig rules, int value) =>
        value >= rules.StatCap ? (int?)null : rules.BracketCosts[Math.Max(0, value) / rules.BracketSize];

    public static int Spent(StatConfig rules, StatAllocation stats) => All.Sum(s => Cost(rules, stats.Of(s)));

    /// <summary>What the points put in add to the attack of one kind, as a share of it.</summary>
    /// <summary>
    /// A companion's share of its owner's attack at a character level: on the straight line between the
    /// two points around it, and the value of the end point beyond either end.
    /// </summary>
    public static int CompanionAtkBp(CompanionDef companion, int characterLevel)
    {
        var points = companion.AtkByLevel;
        if (points.Count == 0)
        {
            return companion.AtkBp;
        }

        if (characterLevel <= points[0].Level)
        {
            return points[0].Bp;
        }

        for (var i = 1; i < points.Count; i++)
        {
            var (from, to) = (points[i - 1], points[i]);
            if (characterLevel <= to.Level)
            {
                return from.Bp
                    + (int)((long)(to.Bp - from.Bp) * (characterLevel - from.Level) / (to.Level - from.Level));
            }
        }

        return points[points.Count - 1].Bp;
    }

    public static int AtkBp(StatConfig rules, StatAllocation stats, string attack, StatId from) =>
        stats.Of(from) * (attack == ItemStats.PAtk ? rules.Str.PAtkBp : rules.Int.MAtkBp);

    /// <summary>
    /// The class stats with the allocation on top. Percentages multiply the class value; the rest adds.
    /// Every stat's share is summed before the one rounding down.
    /// </summary>
    public static UnitStats Apply(
        StatConfig rules, UnitStats unit, StatAllocation stats, StatId pAtkStat = StatId.Str,
        StatId mAtkStat = StatId.Int)
    {
        if (stats == StatAllocation.None)
        {
            return unit;
        }

        static int Raised(int value, int bp) => (int)Bp.Mul(value, Bp.One + bp);

        var (str, agi, vit, dex, luk) = (stats.Str, stats.Agi, stats.Vit, stats.Dex, stats.Luk);
        return unit with
        {
            MaxHp = Raised(unit.MaxHp, str * rules.Str.HpBp + vit * rules.Vit.HpBp),
            // A weapon may take its P.atk from another stat, at the rate STR gives.
            PAtk = Raised(unit.PAtk, AtkBp(rules, stats, ItemStats.PAtk, pAtkStat)),
            MAtk = Raised(unit.MAtk, AtkBp(rules, stats, ItemStats.MAtk, mAtkStat)),
            AttackIntervalMs = (int)((long)unit.AttackIntervalMs * Bp.One / (Bp.One + agi * rules.Agi.AttackSpeedBp)),
            EvasionBp = unit.EvasionBp + agi * rules.Agi.EvasionBp,
            CooldownSpeedBp = unit.CooldownSpeedBp + agi * rules.Agi.CooldownSpeedBp,
            Armor = unit.Armor + vit * rules.Vit.ArmorCenti / 100,
            MagicResist = unit.MagicResist + vit * rules.Vit.MagicResistCenti / 100,
            StatusResistBp = unit.StatusResistBp + vit * rules.Vit.StatusResistBp,
            AccuracyBp = unit.AccuracyBp + dex * rules.Dex.AccuracyBp,
            StatusPowerBp = unit.StatusPowerBp + dex * rules.Dex.StatusPowerBp,
            VarianceMinBonusBp = unit.VarianceMinBonusBp + dex * rules.Dex.VarianceMinBp,
            CritChanceBp = unit.CritChanceBp + luk * rules.Luk.CritChanceBp,
            CritDamageBp = unit.CritDamageBp + luk * rules.Luk.CritDamageBp,
            DropChanceBp = unit.DropChanceBp + luk * rules.Luk.DropChanceBp,
        };
    }
}
