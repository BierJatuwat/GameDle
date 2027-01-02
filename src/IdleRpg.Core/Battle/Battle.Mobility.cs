using System;
using System.Collections.Generic;
using System.Linq;

namespace IdleRpg.Core;

/// <summary>Skills that move units: where is dangerous, where to go, and the move itself.</summary>
internal sealed partial class Battle
{
    /// <summary>The locked area of a big cast, or a lingering area, of the other side covers the cell.</summary>
    // Loops, not lambdas: asked for every unit with a way out on every tick.
    private bool Dangerous(BattleUnit unit, HexCell cell)
    {
        if (BigCastOn(unit, cell))
        {
            return true;
        }

        for (var i = 0; i < _areas.Count; i++)
        {
            if (_areas[i].Caster.Side != unit.Side && Holds(_areas[i].Cells, cell))
            {
                return true;
            }
        }

        return false;
    }

    private bool BigCastOn(BattleUnit unit, HexCell cell)
    {
        for (var i = 0; i < _units.Count; i++)
        {
            var u = _units[i];
            if (u.Alive && u.Side != unit.Side && u.Casting is { } cast && cast.Skill.Def.IsBig
                && cast.Skill.Def.Targeting!.LockCellAtCastStart && Holds(cast.Aim.Cells, cell))
            {
                return true;
            }
        }

        return false;
    }

    internal bool InDanger(BattleUnit unit) => Dangerous(unit, unit.Cell);

    private int AdjacentEnemies(BattleUnit unit, HexCell cell) =>
        Enemies(unit).Count(e => e.Cell.DistanceTo(cell) == 1);

    private static bool HpBelow(BattleUnit unit, int bp) => (long)unit.Hp * Bp.One < (long)unit.MaxHp * bp;

    private IEnumerable<HexCell> FreeCellsAround(HexCell centre, int range) =>
        _board.Cells().Where(c => c != centre && c.DistanceTo(centre) <= range && _board.IsFree(c));

    // Allies that are people: the character and companions, never summons.
    private IEnumerable<BattleUnit> Comrades(BattleUnit unit) =>
        _units.Where(u => u.Alive && u != unit && u.Side == unit.Side && !u.Spec.Tags.Contains(UnitTag.Summon));

    /// <summary>A dodge comes before the rest of the queue.</summary>
    private bool TryEscapeFirst(BattleUnit unit)
    {
        if (!InDanger(unit))
        {
            return false;
        }

        for (var i = 0; i < unit.Spec.Skills.Count; i++)
        {
            var skill = unit.Spec.Skills[i];
            if (skill.Def.Mobility?.Purpose == MobilityPurpose.Escape
                && unit.SkillReadyAt[i] <= _now
                && (skill.Conditions is not { } own || _conditions.CasterAllows(unit, own, _units))
                && Aim(unit, skill, checkConditions: true) is { } aim)
            {
                StartCast(unit, i, skill, aim);
                return true;
            }
        }

        return false;
    }

    private CastAim? MobilityAim(BattleUnit caster, EquippedSkill skill, bool checkConditions)
    {
        var mobility = skill.Def.Mobility!;
        var targeting = skill.Def.Targeting!;
        // A rooted unit cannot use a move; the ones that shoot still shoot.
        if (caster.Rooted && mobility.Mode is MobilityMode.SafeCell or MobilityMode.DashLine or MobilityMode.LeapToCluster)
        {
            return null;
        }

        // Player conditions replace the built-in reason to move; a move with nowhere to go never happens.
        var byDefault = checkConditions && skill.Conditions is null;
        switch (mobility.Mode)
        {
            case MobilityMode.ShootThenRetreat:
                return ShootThenRetreatAim(caster, skill, byDefault);
            case MobilityMode.RetreatThenShoot:
                return RetreatThenShootAim(caster, skill, byDefault);
            case MobilityMode.SafeCell:
                if (byDefault && !WantsEscape(caster))
                {
                    return null;
                }

                return SafeCell(caster, targeting.Range) is { } safe
                    ? new CastAim(caster, new[] { caster }, new[] { caster.Cell }, caster.Facing) { Destination = safe }
                    : null;
            case MobilityMode.DashLine:
                return BestEngage(caster, skill, byDefault, Enumerable.Range(0, HexCell.DirectionCount)
                    .Select(d => HexShapes.Line(_board, caster.Cell, d, targeting.Range))
                    .Where(line => line.Any(_board.IsFree))
                    .Select(line => (To: line.Last(_board.IsFree), Cells: line)));
            case MobilityMode.LeapToCluster:
                return BestEngage(caster, skill, byDefault, FreeCellsAround(caster.Cell, targeting.Range + AimBonus(caster, skill.Def))
                    .Select(c => (To: c, Cells: HexShapes.Circle(_board, c, targeting.Shape.Radius))));
            default:
                return PullAim(caster, skill, checkConditions);
        }
    }

    private bool WantsEscape(BattleUnit unit)
    {
        var rules = _config.SkillConditions;
        var adjacent = AdjacentEnemies(unit, unit.Cell);
        return adjacent >= rules.EscapeAdjacentEnemies
            || (adjacent > 0 && HpBelow(unit, rules.EscapeHpBelowBp))
            || InDanger(unit);
    }

    /// <summary>
    /// Out of danger first, then beside the fewest enemies, still in reach of the target, farthest from
    /// the nearest enemy, then the lower row and column. Null when nothing beats standing still on the
    /// first two.
    /// </summary>
    private HexCell? SafeCell(BattleUnit unit, int range, Func<HexCell, bool>? barred = null)
    {
        var target = unit.Target is { Alive: true } t ? t : null;
        var here = (Danger: Dangerous(unit, unit.Cell) ? 1 : 0, Adjacent: AdjacentEnemies(unit, unit.Cell));
        var best = FreeCellsAround(unit.Cell, range)
            .Where(c => barred is null || !barred(c))
            .Select(c => (
                Cell: c,
                Danger: Dangerous(unit, c) ? 1 : 0,
                Adjacent: AdjacentEnemies(unit, c),
                OutOfReach: target is not null && c.DistanceTo(target.Cell) > unit.Stats.AttackRange ? 1 : 0,
                Nearest: Enemies(unit).Select(e => e.Cell.DistanceTo(c)).DefaultIfEmpty(0).Min()))
            .OrderBy(x => x.Danger)
            .ThenBy(x => x.Adjacent)
            .ThenBy(x => x.OutOfReach)
            .ThenByDescending(x => x.Nearest)
            .ThenBy(x => x.Cell.Row)
            .ThenBy(x => x.Cell.Col)
            .Take(1)
            .ToList();
        return best.Count > 0 && (best[0].Danger, best[0].Adjacent).CompareTo(here) < 0 ? best[0].Cell : null;
    }

    /// <summary>A step back for a move that shoots: the safe cell of a dodge, never into danger.</summary>
    private HexCell? RetreatCell(BattleUnit unit, int range) =>
        !unit.Rooted && SafeCell(unit, range, c => Barred(unit, c) || Dangerous(unit, c)) is { } cell ? cell : null;

    // Worth using with enough targets, or with an enemy to get away from.
    private bool WorthShooting(BattleUnit caster, int hits, bool byDefault) =>
        hits > 0 && (!byDefault || hits >= _config.SkillConditions.EngageMinHits
            || AdjacentEnemies(caster, caster.Cell) > 0);

    private CastAim? ShootThenRetreatAim(BattleUnit caster, EquippedSkill skill, bool byDefault)
    {
        var target = caster.Target is { Alive: true } t ? t : null;
        var length = skill.Def.Targeting!.Shape.Length;
        var best = Enumerable.Range(0, HexCell.DirectionCount)
            .Select(d => (Direction: d, Cells: HexShapes.Line(_board, caster.Cell, d, length)))
            .Select(l => (l.Direction, l.Cells, Hits: Enemies(caster).Where(e => l.Cells.Contains(e.Cell)).ToArray()))
            .Where(l => WorthShooting(caster, l.Hits.Length, byDefault))
            .OrderByDescending(l => l.Hits.Length)
            .ThenBy(l => target is not null && l.Hits.Contains(target) ? 0 : 1)
            .ThenBy(l => l.Direction)
            .Take(1)
            .ToList();
        return best.Count == 0 ? null : new CastAim(null, best[0].Hits, best[0].Cells, best[0].Direction);
    }

    // Where it would step back to first, then the group within reach of the shot from there.
    private CastAim? RetreatThenShootAim(BattleUnit caster, EquippedSkill skill, bool byDefault)
    {
        var target = caster.Target is { Alive: true } t ? t : null;
        var targeting = skill.Def.Targeting!;
        var landing = RetreatCell(caster, skill.Def.Mobility!.Retreat);
        var from = landing ?? caster.Cell;
        var best = _board.Cells()
            .Where(c => c.DistanceTo(from) <= targeting.Range)
            .Select(c => (Centre: c, Cells: HexShapes.Circle(_board, c, targeting.Shape.Radius)))
            .Select(p => (p.Centre, p.Cells, Hits: Enemies(caster).Where(e => p.Cells.Contains(e.Cell)).ToArray()))
            .Where(p => WorthShooting(caster, p.Hits.Length, byDefault))
            .OrderByDescending(p => p.Hits.Length)
            .ThenBy(p => target is not null && p.Hits.Contains(target) ? 0 : 1)
            .ThenBy(p => target is null ? 0 : p.Centre.DistanceTo(target.Cell))
            .ThenBy(p => p.Centre.Row)
            .ThenBy(p => p.Centre.Col)
            .Take(1)
            .ToList();
        return best.Count == 0
            ? null
            : new CastAim(null, best[0].Hits, best[0].Cells, from.DirectionTo(best[0].Centre))
            {
                Destination = landing,
            };
    }

    // The place that hits most; then one that hits the current target, then ends nearest to it.
    private CastAim? BestEngage(
        BattleUnit caster, EquippedSkill skill, bool byDefault,
        IEnumerable<(HexCell To, IReadOnlyList<HexCell> Cells)> places)
    {
        var target = caster.Target is { Alive: true } t ? t : null;
        var outOfReach = target is not null
            && caster.Cell.DistanceTo(target.Cell) > caster.Stats.AttackRange;
        var best = places
            .Select((p, order) => (
                p.To, p.Cells, Order: order,
                Hits: Enemies(caster).Where(e => p.Cells.Contains(e.Cell)).ToArray()))
            .Where(p => p.Hits.Length > 0 && !Barred(caster, p.To)
                && (!byDefault || p.Hits.Length >= _config.SkillConditions.EngageMinHits
                    || (outOfReach && p.To.DistanceTo(target!.Cell) < caster.Cell.DistanceTo(target.Cell))))
            .OrderByDescending(p => p.Hits.Length)
            .ThenBy(p => target is not null && p.Hits.Contains(target) ? 0 : 1)
            .ThenBy(p => target is null ? 0 : p.To.DistanceTo(target.Cell))
            .ThenBy(p => p.Order)
            .Take(1)
            .ToList();
        return best.Count == 0
            ? null
            : new CastAim(null, best[0].Hits, best[0].Cells, caster.Cell.DirectionTo(best[0].To))
            {
                Destination = best[0].To,
            };
    }

    // The worst-off friend that can be brought over; with none, the caster when it is hurt itself.
    private CastAim? PullAim(BattleUnit caster, EquippedSkill skill, bool checkConditions)
    {
        var below = _config.SkillConditions.RescueHpBelowBp;
        var spot = SafestBeside(caster, caster.Cell);
        bool Wanted(BattleUnit u) =>
            !checkConditions ? true
            : skill.Conditions is not null ? _conditions.Qualifies(skill, u, _now)
            : HpBelow(u, below) && (u == caster || AdjacentEnemies(u, u.Cell) > 0);

        var friends = Comrades(caster)
            .Where(u => u.Cell.DistanceTo(caster.Cell) <= skill.Def.Targeting!.Range
                && (u.Cell.DistanceTo(caster.Cell) == 1 || spot is not null)
                && Wanted(u)
                && (skill.Conditions is not null || !ChoosesAllies(caster) || WorthATurn(u)));
        BattleUnit? target;
        if (ChoosesAllies(caster))
        {
            // The caster stands in line with the others.
            var wanted = Wanted(caster) ? friends.Append(caster) : friends;
            target = Ranked(caster, BuffPurpose.Protect, skill.Def.Id, wanted).FirstOrDefault();
        }
        else
        {
            var friend = friends
                .OrderBy(u => (long)u.Hp * Bp.One / u.MaxHp)
                .ThenBy(u => u.Id)
                .FirstOrDefault();
            target = friend ?? (Wanted(caster) ? caster : null);
        }

        if (target is null)
        {
            return null;
        }

        var pulled = target != caster && target.Cell.DistanceTo(caster.Cell) > 1;
        var facing = target == caster ? caster.Facing : caster.Cell.DirectionTo(target.Cell);
        return new CastAim(target, new[] { target }, new[] { target.Cell }, facing)
        {
            Destination = pulled ? spot : null,
        };
    }

    private HexCell? SafestBeside(BattleUnit unit, HexCell centre)
    {
        var cells = FreeCellsAround(centre, 1)
            .OrderBy(c => Dangerous(unit, c) ? 1 : 0)
            .ThenBy(c => AdjacentEnemies(unit, c))
            .ThenBy(c => c.Row)
            .ThenBy(c => c.Col)
            .Take(1)
            .ToList();
        return cells.Count == 0 ? null : cells[0];
    }

    /// <summary>
    /// Does the movement. The aim that comes back holds who the effects land on and, for a move that
    /// left a spot behind, the cells around it.
    /// </summary>
    private CastAim PerformMobility(BattleUnit caster, EquippedSkill skill, CastAim aim)
    {
        var mobility = skill.Def.Mobility!;
        var id = skill.Def.Id;
        var origin = caster.Cell;
        switch (mobility.Mode)
        {
            case MobilityMode.SafeCell:
                var dodged = BigCastOn(caster, origin) && !BigCastOn(caster, aim.Destination!.Value);
                var carry = skill.Def.Trait(SkillTrait.CarryAllies)?.Value ?? mobility.Carry;
                var friends = Comrades(caster)
                    .Where(u => u.Cell.DistanceTo(origin) == 1)
                    .OrderBy(u => (long)u.Hp * Bp.One / u.MaxHp)
                    .ThenBy(u => u.Id)
                    .ToList();
                Step(caster, caster, aim.Destination!.Value, id, mobility.Style);
                var moved = new List<BattleUnit> { caster };
                foreach (var friend in friends)
                {
                    if (moved.Count > carry || SafestBeside(friend, caster.Cell) is not { } landing)
                    {
                        continue;
                    }

                    Step(caster, friend, landing, id, mobility.Style);
                    moved.Add(friend);
                }

                if (dodged && skill.Def.Trait(SkillTrait.CooldownLeftOnDodge) is { } sooner)
                {
                    KeepCooldown(caster, id, sooner.Value);
                }

                return aim with { Targets = moved, Cells = HexShapes.Circle(_board, origin, 1) };

            case MobilityMode.PullAlly:
                var ally = aim.Primary!;
                var from = ally.Cell;
                if (aim.Destination is { } spot)
                {
                    Step(caster, ally, spot, id, mobility.Style);
                }

                if (skill.Def.Trait(SkillTrait.PushAtOrigin) is { } push)
                {
                    PushFrom(caster, from, push.Value);
                }

                return aim with { Cells = HexShapes.Circle(_board, from, 1) };

            case MobilityMode.ShootThenRetreat:
                // The step back comes after the shot, in AfterMobility.
                return aim;

            default:
                if (aim.Destination is { } to)
                {
                    Step(caster, caster, to, id, mobility.Style);
                }

                return aim;
        }
    }

    private void Step(BattleUnit mover, BattleUnit unit, HexCell to, string skillId, MobilityStyle style)
    {
        var from = unit.Cell;
        Relocate(unit, to);
        if (unit == mover && unit.Target is { Alive: true } target)
        {
            unit.Facing = to.DirectionTo(target.Cell);
        }

        // Where it stands is new ground: a flanker or a circling unit starts over.
        unit.Positioned = false;
        unit.CircleSteps = 0;
        _events.Add(new MobilityEvent(_now, unit.Id, skillId, style, from, to, unit.Facing));
    }

    private void PushFrom(BattleUnit caster, HexCell centre, int distance)
    {
        foreach (var enemy in Enemies(caster).Where(e => !e.IsBoss && e.Cell.DistanceTo(centre) <= 1).ToList())
        {
            var direction = centre.DirectionTo(enemy.Cell);
            for (var i = 0; i < distance && _board.IsFree(enemy.Cell.Neighbor(direction)); i++)
            {
                var from = enemy.Cell;
                Relocate(enemy, from.Neighbor(direction));
                _events.Add(new MoveEvent(_now, enemy.Id, from, enemy.Cell, 0, enemy.Facing));
            }
        }
    }

    /// <summary>What awakes of a mobility skill add after its effects.</summary>
    private void AfterMobility(
        BattleUnit caster, int index, EquippedSkill skill, CastAim aim, IReadOnlyList<BattleUnit> targets)
    {
        var def = skill.Def;
        if (def.Mobility!.Mode == MobilityMode.ShootThenRetreat && caster.Alive
            && RetreatCell(caster, def.Mobility.Retreat) is { } back)
        {
            Step(caster, caster, back, def.Id, def.Mobility.Style);
        }

        if (def.Trait(SkillTrait.DazeAtOrigin) is { } daze)
        {
            var status = new StatusEffect(StatusId.Daze, daze.Value, 0, new ScaledValue(Bp.One, 0));
            foreach (var enemy in Enemies(caster).Where(e => aim.Cells.Contains(e.Cell)).ToList())
            {
                _effects.Find(status)?.Apply(new EffectContext(this, caster, enemy, skill, aim.Cells), status);
            }
        }

        if (def.Trait(SkillTrait.SelfShare) is { } share && aim.Primary != caster)
        {
            var self = new EffectContext(this, caster, caster, skill, aim.Cells) { ScaleBp = share.Value };
            foreach (var shield in def.Effects.OfType<ShieldEffect>())
            {
                _effects.Find(shield)?.Apply(self, shield);
            }
        }

        if (def.Trait(SkillTrait.CooldownOnKill) is { } faster && targets.Any(t => t.Hp <= 0))
        {
            var remaining = caster.SkillReadyAt[index] - _now;
            caster.SkillReadyAt[index] = _now + (int)Bp.Mul(Math.Max(0, remaining), faster.Value);
        }

        if (def.Trait(SkillTrait.ResetOnNextHitKill) is not null)
        {
            caster.ResetOnKill = def.Id;
        }

        if (def.Trait(SkillTrait.GainCharge) is { } charges
            && NoteGauge(caster) is var gauge && gauge >= 0 && caster.Passive("notes") is { } notes)
        {
            for (var i = 0; i < charges.Value; i++)
            {
                AddCharge(caster, caster.Spec.Gauges[gauge], new Charge(notes.Def.Param("startStrengthBp"), false));
            }
        }

        if (def.Trait(SkillTrait.NextSpell) is { } empower)
        {
            caster.NextSpellBp = empower.Value;
        }
    }
}
