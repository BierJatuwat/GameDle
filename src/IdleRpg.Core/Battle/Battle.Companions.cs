using System;
using System.Collections.Generic;
using System.Linq;

namespace IdleRpg.Core;

/// <summary>Companions (docs/character/04): bonded to a character, back after a while, and its guard.</summary>
internal sealed partial class Battle
{
    private void BondCompanions()
    {
        var characters = _units.Where(u => u.IsCharacter).ToList();
        foreach (var unit in _units)
        {
            if (unit.Spec.Companion is not { } link)
            {
                continue;
            }

            if (link.Owner < 0 || link.Owner >= characters.Count)
            {
                throw new ArgumentException($"Companion '{unit.Spec.Name}' has no owner.");
            }

            var owner = characters[link.Owner];
            var atk = (int)Bp.Mul(Math.Max(owner.Atk(AtkType.P), owner.Atk(AtkType.M)), link.AtkBp);
            unit.Bond(owner, unit.Stats with
            {
                MaxHp = (int)Math.Max(1, Bp.Mul(owner.MaxHp, link.HpBp)),
                PAtk = atk,
                MAtk = atk,
                Armor = (int)Bp.Mul(owner.Stats.Armor, link.ArmorBp),
                MagicResist = (int)Bp.Mul(owner.Stats.MagicResist, link.MagicResistBp),
            });
        }
    }

    private void AwaitReturn(BattleUnit unit)
    {
        if (unit.Spec.Companion is { } link)
        {
            unit.ReturnAt = _now + link.ReturnMs;
        }
    }

    // The same unit comes back, so it keeps its id and its cooldowns.
    private void ReturnCompanions()
    {
        foreach (var unit in _units)
        {
            if (unit.ReturnAt is not { } at || at > _now || unit.Owner is not { Alive: true } owner)
            {
                continue;
            }

            ComeBack(unit, owner);
        }
    }

    private void ComeBack(BattleUnit unit, BattleUnit owner)
    {
        var cells = _board.Cells()
            .Where(_board.IsFree)
            .OrderBy(c => c.DistanceTo(owner.Cell))
            .ThenBy(c => c.Row)
            .ThenBy(c => c.Col)
            .ToList();
        if (cells.Count == 0)
        {
            return;
        }

        unit.ReturnAt = null;
        unit.Removed = false;
        unit.Hp = unit.MaxHp;
        unit.Statuses.Clear();
        unit.OverTimes.Clear();
        unit.Modifiers.Clear();
        unit.Shields.Clear();
        unit.Triggers.Clear();
        unit.Target = null;
        unit.BusyUntil = _now;
        Place(unit, cells[0]);
        _events.Add(SpawnOf(unit));
    }

    // A helper keeps to its owner's side and hits what comes within reach.
    private void StayByOwner(BattleUnit unit, BattleUnit? target)
    {
        if (unit.Owner is { Alive: true } owner && unit.Cell.DistanceTo(owner.Cell) > 1)
        {
            Approach(unit, owner);
        }
        else if (target is not null)
        {
            Arrived(unit);
            target = LeaveBlockedTarget(unit, target);
            if (unit.Cell.DistanceTo(target.Cell) <= unit.Stats.AttackRange && unit.NextAttackAt <= _now)
            {
                BasicAttack(unit, target);
            }
        }
    }

    /// <summary>The first enemy at the owner's side that is not already after the guard.</summary>
    internal (BattleUnit Enemy, HexCell Cell)? OwnerThreat(BattleUnit guard)
    {
        if (guard.Owner is not { Alive: true } owner)
        {
            return null;
        }

        foreach (var enemy in Enemies(guard))
        {
            if (enemy.Cell.DistanceTo(owner.Cell) != 1 || enemy.Target == guard)
            {
                continue;
            }

            if (enemy.Cell.DistanceTo(guard.Cell) == 1)
            {
                return (enemy, guard.Cell);
            }

            // Between the two where it can be, else anywhere against the enemy.
            var cells = Enumerable.Range(0, HexCell.DirectionCount)
                .Select(enemy.Cell.Neighbor)
                .Where(c => _board.IsFree(c) && !Barred(guard, c))
                .OrderBy(c => c.DistanceTo(owner.Cell))
                .ThenBy(c => c.Row)
                .ThenBy(c => c.Col)
                .ToList();
            if (cells.Count > 0)
            {
                return (enemy, cells[0]);
            }
        }

        return null;
    }

    internal void GuardOwner(BattleUnit guard)
    {
        if (OwnerThreat(guard) is not { } threat)
        {
            return;
        }

        var from = guard.Cell;
        if (threat.Cell != from)
        {
            Relocate(guard, threat.Cell);
            guard.Facing = threat.Cell.DirectionTo(threat.Enemy.Cell);
            _events.Add(new JumpEvent(_now, guard.Id, from, threat.Cell, guard.Facing));
        }

        threat.Enemy.Target = guard;
    }

    internal void TakeHits(BattleUnit guard, BattleUnit owner, int shareBp, int durationMs) =>
        owner.Guard = (guard, shareBp, _now + durationMs);

    // The guard's part is dealt first and is never passed on again.
    private int Redirect(
        BattleUnit source, BattleUnit target, string sourceId, int amount, bool crit, AtkType type, TagSet tags,
        bool pierce)
    {
        if (target.Guard is not { } guard || guard.Until <= _now || !guard.Unit.Alive || guard.Unit == source)
        {
            return 0;
        }

        var share = (int)Bp.Mul(amount, guard.ShareBp);
        if (share <= 0)
        {
            return 0;
        }

        var broken = ApplyDamage(source, guard.Unit, sourceId, share, crit, type, tags, pierce, redirected: true);
        AfterDamage(source, guard.Unit, broken, guard.Unit.Hp <= 0);
        return share;
    }

    internal bool WaitsOnCooldown(BattleUnit unit) =>
        unit.Spec.Skills.Where((s, i) => s.Def.Kind == SkillKind.Active && unit.SkillReadyAt[i] > _now).Any();

    internal void CutCooldowns(BattleUnit unit, int ms)
    {
        for (var i = 0; i < unit.Spec.Skills.Count; i++)
        {
            if (unit.Spec.Skills[i].Def.Kind == SkillKind.Active && unit.SkillReadyAt[i] > _now)
            {
                unit.SkillReadyAt[i] = Math.Max(_now, unit.SkillReadyAt[i] - ms);
            }
        }
    }

    internal bool HasHarm(BattleUnit unit) =>
        unit.Statuses.Any(s => s.Status != StatusId.Stealth)
        || unit.OverTimes.Any(o => o.Kind == OverTimeKind.Damage && o.Status != null);

    internal void CleanseStatuses(BattleUnit unit, int count) => Cleanse(unit, count);
}
