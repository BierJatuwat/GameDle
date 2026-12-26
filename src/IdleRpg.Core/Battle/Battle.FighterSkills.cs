using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace IdleRpg.Core;

/// <summary>Rules that some Fighter skills need beyond the common effects.</summary>
internal sealed partial class Battle
{
    private const string InterceptHandler = "intercept";
    private const string LowHpRegenHandler = "lowHpRegen";
    private const string ReflectSource = "reflect";

    /// <summary>A passive's custom effect of this kind, with the skill that has it.</summary>
    private static (CustomEffect Effect, EquippedSkill Skill)? PassiveRule(BattleUnit unit, string handler)
    {
        foreach (var skill in unit.Spec.Skills)
        {
            if (skill.Def.Kind != SkillKind.Passive)
            {
                continue;
            }

            foreach (var effect in skill.Def.Effects)
            {
                if (effect is CustomEffect custom && custom.Handler == handler)
                {
                    return (custom, skill);
                }
            }
        }

        return null;
    }

    private static int Param(CustomEffect effect, string name) =>
        int.Parse(effect.Params[name], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);

    // Direct attacks from a neighbor miss someone who is parrying and able to act.
    private bool Parried(BattleUnit attacker, BattleUnit target) =>
        _action is { Direct: true } action && action.Unit == attacker && !target.Immobilized
        && target.Sum(Stat.Parry) > 0 && attacker.Cell.DistanceTo(target.Cell) == 1;

    // A share of a hit goes back to the attacker; what comes back is never reflected again.
    private void ReflectDamage(BattleUnit attacker, BattleUnit target, int amount, AtkType type)
    {
        var share = target.Sum(Stat.Reflect);
        if (share <= 0 || attacker == target || attacker.Hp <= 0)
        {
            return;
        }

        var back = (int)Bp.Mul(amount, share);
        if (back > 0)
        {
            var broken = ApplyDamage(target, attacker, ReflectSource, back, false, type);
            AfterDamage(target, attacker, broken, attacker.Hp <= 0);
        }
    }

    // Faster skill use: cooldowns run down quicker while it lasts.
    private void HurrySkills()
    {
        foreach (var unit in _units)
        {
            var bonus = unit.Sum(Stat.SkillSpeed);
            if (bonus <= 0 || !unit.Alive)
            {
                continue;
            }

            var extra = (int)Bp.Mul(_config.TickMs, bonus);
            for (var i = 0; i < unit.SkillReadyAt.Length; i++)
            {
                if (unit.SkillReadyAt[i] > _now)
                {
                    unit.SkillReadyAt[i] = Math.Max(_now, unit.SkillReadyAt[i] - extra);
                }
            }
        }
    }

    private void RegenerateWounded()
    {
        foreach (var unit in _units)
        {
            if (!unit.Alive || PassiveRule(unit, LowHpRegenHandler) is not var (effect, skill)
                || (long)unit.Hp * Bp.One >= (long)unit.MaxHp * Param(effect, "hpBelowBp"))
            {
                continue;
            }

            var share = Param(effect, "base") + Param(effect, "perLevel") * (skill.Level - 1);
            Heal(unit, unit, skill.Def.Id, (int)Math.Max(1, Bp.Mul(unit.MaxHp, share)));
        }
    }

    // A kill readies the skill again and carries the unit to the next enemy.
    private void DashOnKill(BattleUnit unit, EquippedSkill skill, IReadOnlyList<BattleUnit> targets)
    {
        if (skill.Def.Trait(SkillTrait.ResetAndDashOnKill) is null || unit.Hp <= 0 || !targets.Any(t => t.Hp <= 0))
        {
            return;
        }

        ResetCooldown(unit, skill.Def.Id);
        var next = Enemies(unit).Where(e => e.Hp > 0)
            .OrderBy(e => e.Cell.DistanceTo(unit.Cell))
            .ThenBy(e => e.Id)
            .FirstOrDefault();
        if (next is null)
        {
            return;
        }

        unit.Target = next;
        if (unit.Cell.DistanceTo(next.Cell) <= 1)
        {
            return;
        }

        HexCell? best = null;
        for (var direction = 0; direction < HexCell.DirectionCount; direction++)
        {
            var cell = next.Cell.Neighbor(direction);
            if (_board.IsFree(cell)
                && (best is null || cell.DistanceTo(unit.Cell) < best.Value.DistanceTo(unit.Cell)))
            {
                best = cell;
            }
        }

        if (best is { } to)
        {
            var from = unit.Cell;
            Relocate(unit, to);
            unit.Facing = to.DirectionTo(next.Cell);
            _events.Add(new MoveEvent(_now, unit.Id, from, to, 0, unit.Facing));
        }
    }

    /// <summary>
    /// Whether an interceptor stops this jump. The jumper is left on the first free cell of its
    /// path within the interceptor's reach, or where it was.
    /// </summary>
    private bool Intercept(BattleUnit jumper, HexCell from, HexCell to)
    {
        var path = Between(from, to);
        foreach (var unit in _units)
        {
            if (!unit.Alive || unit.Side == jumper.Side || unit.Immobilized || unit.InterceptReadyAt > _now
                || PassiveRule(unit, InterceptHandler) is not var (effect, skill))
            {
                continue;
            }

            var radius = Param(effect, "radius");
            if (!path.Any(c => c.DistanceTo(unit.Cell) <= radius))
            {
                continue;
            }

            unit.InterceptReadyAt = _now + Param(effect, "cooldownMs");
            _events.Add(new InterceptEvent(_now, unit.Id, jumper.Id, skill.Def.Id));
            foreach (var cell in path)
            {
                if (cell.DistanceTo(unit.Cell) <= radius && _board.IsFree(cell))
                {
                    Relocate(jumper, cell);
                    _events.Add(new MoveEvent(_now, jumper.Id, from, cell, 0, jumper.Facing));
                    break;
                }
            }

            return true;
        }

        return false;
    }

    /// <summary>The cells of a straight line after the start, up to and including the end.</summary>
    private static List<HexCell> Between(HexCell from, HexCell to)
    {
        var steps = from.DistanceTo(to);
        var cells = new List<HexCell>();
        for (var i = 1; i <= steps; i++)
        {
            // Cube coordinates scaled by the step count, rounded back to a cell in integers.
            var q = from.Q * (steps - i) + to.Q * i;
            var r = from.R * (steps - i) + to.R * i;
            var s = -q - r;
            int rq = Nearest(q, steps), rr = Nearest(r, steps), rs = Nearest(s, steps);
            int dq = Math.Abs(rq * steps - q), dr = Math.Abs(rr * steps - r), ds = Math.Abs(rs * steps - s);
            if (dq > dr && dq > ds)
            {
                rq = -rr - rs;
            }
            else if (dr > ds)
            {
                rr = -rq - rs;
            }

            cells.Add(new HexCell(rq, rr));
        }

        return cells;
    }

    private static int Nearest(int value, int divisor)
    {
        var doubled = 2 * value + divisor;
        var quotient = doubled / (2 * divisor);
        return doubled % (2 * divisor) < 0 ? quotient - 1 : quotient;
    }
}
