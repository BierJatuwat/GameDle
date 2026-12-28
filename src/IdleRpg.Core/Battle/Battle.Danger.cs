using System;
using System.Linq;

namespace IdleRpg.Core;

/// <summary>
/// Ground a unit will not walk into: the locked area of a big cast of the other side, and for the
/// player's side the lingering areas of the enemy. A unit already inside one moves as before.
/// </summary>
internal sealed partial class Battle
{
    /// <summary>
    /// What a path for the unit must keep out of, or null when nothing on the board is dangerous to
    /// it now, so the search does not ask cell by cell.
    /// </summary>
    private Func<HexCell, bool>? DangerousGround(BattleUnit unit)
    {
        foreach (var other in _units)
        {
            if (other.Alive && other.Side != unit.Side && other.Casting is { } cast && cast.Skill.Def.IsBig)
            {
                return c => Barred(unit, c);
            }
        }

        foreach (var area in _areas)
        {
            if (Hazardous(area, unit))
            {
                return c => Barred(unit, c);
            }
        }

        return null;
    }

    /// <summary>Whether moving to the cell would take the unit into ground it is not yet in.</summary>
    private bool Barred(BattleUnit unit, HexCell cell) =>
        BigCastBars(unit, cell) || (!unit.PushingThrough && HazardBars(unit, cell));

    private bool BigCastBars(BattleUnit unit, HexCell cell) =>
        _units.Any(u => u.Alive && u.Side != unit.Side && u.Casting is { } cast && cast.Skill.Def.IsBig
            && cast.Skill.Def.Targeting!.LockCellAtCastStart
            && cast.Aim.Cells.Contains(cell) && !cast.Aim.Cells.Contains(unit.Cell));

    private bool HazardBars(BattleUnit unit, HexCell cell) =>
        _areas.Any(a => Hazardous(a, unit) && a.Cells.Contains(cell) && !a.Cells.Contains(unit.Cell));

    private bool Hazardous(AreaZone area, BattleUnit unit) =>
        unit.Side == Side.Player && area.Caster.Side != unit.Side && IsAffected(area.Caster, unit, AreaAffects(area));

    private bool InHazard(BattleUnit unit, HexCell cell) =>
        _areas.Any(a => Hazardous(a, unit) && a.Cells.Contains(cell));

    /// <summary>
    /// Waits at a lingering area that leaves no way round. After long enough the unit walks through;
    /// a big cast is never walked into.
    /// </summary>
    private void Wait(BattleUnit unit, bool heldByHazard)
    {
        if (!heldByHazard)
        {
            unit.HazardWaitSince = null;
        }
        else if (unit.HazardWaitSince is not { } since)
        {
            unit.HazardWaitSince = _now;
        }
        else if (_now - since >= _config.Behavior.HazardWaitMs)
        {
            unit.HazardWaitSince = null;
            unit.PushingThrough = true;
            unit.HoldsInHazard = true;
        }

        // Whoever is within reach is still hit meanwhile; the target does not change.
        if (unit.Summon is null && unit.NextAttackAt <= _now && Taunter(unit) is null
            && Targeting.NearestInReach(unit, _units) is { } near)
        {
            BasicAttack(unit, near);
        }
    }

    /// <summary>The unit is as near as it wants to be, so there is nothing to walk through for.</summary>
    private void Arrived(BattleUnit unit)
    {
        unit.HazardWaitSince = null;
        unit.PushingThrough = false;
    }

    /// <summary>
    /// Steps toward the nearest cell clear of every lingering area: among equally near ones, one that
    /// still reaches the target, then the lower row and column. False when there is no way out.
    /// </summary>
    private bool TryLeaveHazard(BattleUnit unit, BattleUnit? target)
    {
        if (!InHazard(unit, unit.Cell))
        {
            // Clear of them again: the next one is left like any other.
            if (!unit.PushingThrough)
            {
                unit.HoldsInHazard = false;
            }

            return false;
        }

        // It walked through to fight from here, or cannot walk at all.
        if (unit.HoldsInHazard || unit.Rooted)
        {
            return false;
        }

        var ways = _board.Cells()
            .Where(c => _board.IsFree(c) && !InHazard(unit, c))
            .Select(c => (Cell: c, Path: _board.FindPath(unit.Cell, x => x == c, x => Barred(unit, x))))
            .Where(w => w.Path is { Count: > 0 })
            .OrderBy(w => w.Path!.Count)
            .ThenBy(w => target is not null && w.Cell.DistanceTo(target.Cell) <= unit.Stats.AttackRange ? 0 : 1)
            .ThenBy(w => w.Cell.Row)
            .ThenBy(w => w.Cell.Col)
            .Take(1)
            .ToList();
        if (ways.Count == 0)
        {
            return false;
        }

        Move(unit, ways[0].Path![0], target);
        return true;
    }
}
