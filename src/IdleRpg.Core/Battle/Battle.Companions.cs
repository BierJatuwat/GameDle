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
            var physical = owner.Atk(AtkType.P);
            var magical = owner.Atk(AtkType.M);
            var atk = (int)Bp.Mul(Math.Max(physical, magical), link.AtkBp);
            var follows = link.Attack == AtkType.Max;
            unit.Bond(owner, unit.Stats with
            {
                MaxHp = (int)Math.Max(1, Bp.Mul(owner.MaxHp, link.HpBp)),
                PAtk = follows && magical > physical ? 0 : atk,
                MAtk = follows && magical <= physical ? 0 : atk,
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
        unit.Stacks = default;
        unit.Rent = default;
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

    /// <summary>The owner's target, for a companion that fights beside it, when it can be got to.</summary>
    private BattleUnit? OwnersTarget(BattleUnit unit) =>
        unit.Spec.Behavior == Behavior.OwnerTarget
            && unit.Owner is { Alive: true, Target: { Alive: true } target }
            && target.Side != unit.Side && !target.HasStatus(StatusId.Stealth)
            && (unit.Cell.DistanceTo(target.Cell) <= unit.Stats.AttackRange
                || WayInto(unit, target.Cell, unit.Stats.AttackRange) is not null)
                ? target
                : null;

    // Each hit on the same enemy in a row is stronger than the one before, up to a limit.
    internal void StackingStrike(
        BattleUnit unit, BattleUnit target, SkillDef skill, int bp, int stepBp, int maxStacks)
    {
        var count = unit.Stacks.Target == target ? Math.Min(unit.Stacks.Count + 1, maxStacks) : 0;
        unit.Stacks = (target, count);
        Strike(unit, target, AtkType.Max, bp + (stepBp * count), skill.Id, skill: skill);
    }

    /// <summary>The target takes more from the caster's owner for a while, and from nobody else.</summary>
    internal void Rend(BattleUnit caster, BattleUnit target, int bp, int durationMs)
    {
        if (caster.Owner is { } owner && target.Alive)
        {
            target.Rent = (owner, bp, _now + durationMs);
        }
    }

    private int Rended(BattleUnit source, BattleUnit target, int amount) =>
        target.Rent.By == source && target.Rent.Until > _now
            ? (int)Bp.Mul(amount, Bp.One + target.Rent.Bp)
            : amount;

    // The weakest enemy within reach of a leap, and where to land beside it.
    private (BattleUnit Enemy, HexCell Cell)? Prey(BattleUnit hunter, int range)
    {
        foreach (var enemy in Enemies(hunter)
            .Where(e => !e.HasStatus(StatusId.Stealth) && e.Cell.DistanceTo(hunter.Cell) <= range)
            .OrderBy(e => e.Hp)
            .ThenBy(e => e.Id))
        {
            if (enemy.Cell.DistanceTo(hunter.Cell) == 1)
            {
                return (enemy, hunter.Cell);
            }

            var cells = Enumerable.Range(0, HexCell.DirectionCount)
                .Select(enemy.Cell.Neighbor)
                .Where(c => _board.IsFree(c) && !hunter.Rooted && !Barred(hunter, c))
                .OrderBy(c => c.DistanceTo(hunter.Cell))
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

    internal bool HasPrey(BattleUnit hunter, int range) => Prey(hunter, range) is not null;

    // A kill brings the next hunt nearer, but never nearer than killCooldownMs: it cannot run on by itself.
    internal void Hunt(BattleUnit hunter, SkillDef skill, int range, int bp, int killCooldownMs)
    {
        if (Prey(hunter, range) is not { } prey)
        {
            return;
        }

        var from = hunter.Cell;
        if (prey.Cell != from)
        {
            Relocate(hunter, prey.Cell);
            hunter.Facing = prey.Cell.DirectionTo(prey.Enemy.Cell);
            _events.Add(new JumpEvent(_now, hunter.Id, from, prey.Cell, hunter.Facing));
        }

        hunter.Target = prey.Enemy;
        Strike(hunter, prey.Enemy, AtkType.Max, bp, skill.Id, skill: skill);
        if (prey.Enemy.Hp > 0)
        {
            return;
        }

        for (var i = 0; i < hunter.Spec.Skills.Count; i++)
        {
            if (hunter.Spec.Skills[i].Def.Id == skill.Id)
            {
                hunter.SkillReadyAt[i] = Math.Min(hunter.SkillReadyAt[i], _now + killCooldownMs);
            }
        }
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
