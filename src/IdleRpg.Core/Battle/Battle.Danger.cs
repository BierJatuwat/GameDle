using System;
using System.Collections.Generic;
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
                return Bars(unit);
            }
        }

        foreach (var area in _areas)
        {
            if (Hazardous(area, unit))
            {
                return Bars(unit);
            }
        }

        return null;
    }

    // Apart, so that asking about quiet ground allocates nothing.
    private Func<HexCell, bool> Bars(BattleUnit unit) => c => Barred(unit, c);

    /// <summary>Whether moving to the cell would take the unit into ground it is not yet in.</summary>
    private bool Barred(BattleUnit unit, HexCell cell) =>
        BigCastBars(unit, cell) || (!unit.PushingThrough && HazardBars(unit, cell));

    private bool BigCastBars(BattleUnit unit, HexCell cell)
    {
        for (var i = 0; i < _units.Count; i++)
        {
            var u = _units[i];
            if (u.Alive && u.Side != unit.Side && u.Casting is { } cast && cast.Skill.Def.IsBig
                && cast.Skill.Def.Targeting!.LockCellAtCastStart
                && Holds(cast.Aim.Cells, cell) && !Holds(cast.Aim.Cells, unit.Cell))
            {
                return true;
            }
        }

        return false;
    }

    private static bool Holds(IReadOnlyList<HexCell> cells, HexCell cell)
    {
        for (var i = 0; i < cells.Count; i++)
        {
            if (cells[i] == cell)
            {
                return true;
            }
        }

        return false;
    }

    private bool HazardBars(BattleUnit unit, HexCell cell) =>
        _areas.Any(a => Hazardous(a, unit) && a.Cells.Contains(cell) && !a.Cells.Contains(unit.Cell));

    private bool Hazardous(AreaZone area, BattleUnit unit) =>
        unit.Side == Side.Player && area.Caster.Side != unit.Side && IsAffected(area.Caster, unit, AreaAffects(area));

    private bool InHazard(BattleUnit unit, HexCell cell) => _areas.Count > 0 && HazardCovers(unit, cell);

    private bool HazardCovers(BattleUnit unit, HexCell cell) =>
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

        return StepOut(unit, target);
    }

    private bool StepOut(BattleUnit unit, BattleUnit? target)
    {
        // Equally near: one that still reaches the target first.
        var path = _board.FindNearest(
            unit.Cell,
            c => !InHazard(unit, c),
            c => target is not null && c.DistanceTo(target.Cell) <= unit.Stats.AttackRange ? 0 : 1,
            c => Barred(unit, c));
        if (path is null)
        {
            return false;
        }

        Move(unit, path[0], target);
        return true;
    }
}
