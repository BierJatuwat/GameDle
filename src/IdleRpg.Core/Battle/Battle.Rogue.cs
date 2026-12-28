using System.Linq;

namespace IdleRpg.Core;

/// <summary>Rogue tiers: when Sneak Attack applies and what its subclasses add.</summary>
internal sealed partial class Battle
{
    /// <summary>The damage bonus of a Sneak Attack on this hit, or 0 if it is not one.</summary>
    private int SneakBonusBp(BattleUnit unit, BattleUnit target)
    {
        if (_action is not { Direct: true } action || action.Unit != unit
            || unit.Passive("sneakAttack") is not { } sneak)
        {
            return 0;
        }

        var first = unit.Attacked.Add(target.Id) && unit.Passive("firstStrike") is not null;
        var applies = first || action.FromStealth
            || unit.Cell.IsBehind(target.Cell, target.Facing)
            || target.Statuses.Any(s => s.Status != StatusId.Stealth)
            || target.OverTimes.Any(o => o.Status != null);
        return applies ? sneak.Def.ValueBp[sneak.Tier - 1] + unit.Sum(Stat.SneakBonus) : 0;
    }

    // Counts one Sneak Attack per action; a full gauge goes on the next one, which does not count.
    private void ResolveSneak(BattleUnit unit, GaugeAction action)
    {
        if (action.SneakTarget is not { } target || unit.Hp <= 0)
        {
            return;
        }

        for (var i = 0; i < unit.Spec.Gauges.Count; i++)
        {
            var gauge = unit.Spec.Gauges[i];
            if (gauge.Def.CountsOn != GaugeCount.SneakAttack)
            {
                continue;
            }

            var full = gauge.Def.FullAtTier(gauge.Tier);
            if (unit.GaugeValues[i] >= full)
            {
                TrySpend(unit, i, target);
            }
            else
            {
                unit.GaugeValues[i]++;
                _events.Add(new GaugeChangeEvent(_now, unit.Id, gauge.Def.Id, unit.GaugeValues[i], full));
            }
        }
    }

    internal int AdjacentEnemies(BattleUnit unit) => Enemies(unit).Count(e => e.Cell.DistanceTo(unit.Cell) == 1);

    /// <summary>Whether the target is still on its way to one of the unit's friends.</summary>
    internal bool ClosingOnFriend(BattleUnit unit, BattleUnit target) =>
        target.Target is { Alive: true } friend && friend != unit && friend.Side == unit.Side
        && target.Cell.DistanceTo(friend.Cell) > target.Stats.AttackRange;

    /// <summary>Steps to the neighboring cell farthest from the enemies, if any is farther.</summary>
    internal void Withdraw(BattleUnit unit)
    {
        if (unit.Rooted)
        {
            return;
        }

        int Nearest(HexCell cell) => Enemies(unit).Select(e => e.Cell.DistanceTo(cell)).DefaultIfEmpty(0).Min();

        var best = unit.Cell;
        var crowd = Enemies(unit).Count(e => e.Cell.DistanceTo(unit.Cell) == 1);
        for (var direction = 0; direction < HexCell.DirectionCount; direction++)
        {
            var cell = unit.Cell.Neighbor(direction);
            if (!_board.IsFree(cell) || Barred(unit, cell))
            {
                continue;
            }

            var around = Enemies(unit).Count(e => e.Cell.DistanceTo(cell) == 1);
            if (around < crowd || (around == crowd && Nearest(cell) > Nearest(best)))
            {
                best = cell;
                crowd = around;
            }
        }

        if (best != unit.Cell)
        {
            var from = unit.Cell;
            Relocate(unit, best);
            _events.Add(new MoveEvent(_now, unit.Id, from, best, 0, unit.Facing));
        }
    }
}
