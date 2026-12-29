using System;
using System.Collections.Generic;

namespace IdleRpg.Core;

/// <summary>Target choice per behavior (docs/engine/02 section 6). Ties take lower hp, then lower id.</summary>
internal static class Targeting
{
    public static BattleUnit? Choose(BattleUnit self, IReadOnlyList<BattleUnit> units, BehaviorConfig config)
    {
        switch (self.Spec.Behavior)
        {
            case Behavior.Flanker:
                return Best(self, units, e => e.Cell.DistanceTo(self.Cell) <= config.FlankerSearchRange, Rearness)
                    ?? Nearest(self, units, self.Cell);
            case Behavior.GuardBack:
                return Nearest(self, units, (Ward(self, units) ?? self).Cell);
            default:
                return Nearest(self, units, self.Cell);
        }
    }

    /// <summary>The nearest visible enemy the unit can hit from where it stands, or null.</summary>
    public static BattleUnit? NearestInReach(BattleUnit self, IReadOnlyList<BattleUnit> units) =>
        Best(self, units, e => e.Cell.DistanceTo(self.Cell) <= self.Stats.AttackRange,
            e => -e.Cell.DistanceTo(self.Cell));

    /// <summary>The living ally furthest to the back of its side, excluding self.</summary>
    public static BattleUnit? Ward(BattleUnit self, IReadOnlyList<BattleUnit> units)
    {
        BattleUnit? ward = null;
        foreach (var unit in units)
        {
            // Units are in id order, so the first of equally rear allies wins.
            if (unit.Alive && unit != self && unit.Side == self.Side
                && (ward is null || Rearness(unit) > Rearness(ward)))
            {
                ward = unit;
            }
        }

        return ward;
    }

    // Higher is further back: low rows for the player side, high rows for the enemy side.
    internal static int Rearness(BattleUnit unit) => unit.Side == Side.Player ? -unit.Cell.Row : unit.Cell.Row;

    // Best with "nearer is better" written out: it is asked for often, and this way nothing is allocated.
    private static BattleUnit? Nearest(BattleUnit self, IReadOnlyList<BattleUnit> units, HexCell from)
    {
        BattleUnit? best = null;
        var bestDistance = 0;
        for (var i = 0; i < units.Count; i++)
        {
            var unit = units[i];
            if (!unit.Alive || unit.Side == self.Side || unit.HasStatus(StatusId.Stealth))
            {
                continue;
            }

            var distance = unit.Cell.DistanceTo(from);
            if (best is null || distance < bestDistance || (distance == bestDistance && unit.Hp < best.Hp))
            {
                best = unit;
                bestDistance = distance;
            }
        }

        return best;
    }

    private static BattleUnit? Best(
        BattleUnit self, IReadOnlyList<BattleUnit> units,
        Func<BattleUnit, bool> eligible, Func<BattleUnit, int> score)
    {
        BattleUnit? best = null;
        var bestScore = 0;
        foreach (var unit in units)
        {
            if (!unit.Alive || unit.Side == self.Side || unit.HasStatus(StatusId.Stealth) || !eligible(unit))
            {
                continue;
            }

            var s = score(unit);
            if (best is null || s > bestScore || (s == bestScore && unit.Hp < best.Hp))
            {
                best = unit;
                bestScore = s;
            }
        }

        return best;
    }
}
