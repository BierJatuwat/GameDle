using System;
using System.Collections.Generic;
using System.Linq;

namespace IdleRpg.Core;

/// <summary>
/// Decides whether a skill is worth using and which targets qualify (docs/engine/02 section 12).
/// </summary>
internal sealed class ConditionEvaluator
{
    private readonly CombatConfig _config;

    private readonly Func<BattleUnit, bool> _inDanger;

    public ConditionEvaluator(CombatConfig config, Func<BattleUnit, bool> inDanger)
    {
        _config = config;
        _inDanger = inDanger;
    }

    /// <summary>Conditions about the caster and the field, checked before aiming.</summary>
    public bool CasterAllows(BattleUnit caster, EquippedSkill skill, IReadOnlyList<BattleUnit> units)
    {
        var c = skill.Conditions;
        if (c is null)
        {
            var category = skill.Def.Category;
            if (category == SkillCategory.Buff || category == SkillCategory.Defense)
            {
                return AnyEnemyWithin(units, caster, _config.SkillConditions.BuffEnemyRange)
                    && !Battle.StillActive(units, caster, skill.Def.Id);
            }

            return category != SkillCategory.Summon || AnyEnemyWithin(units, caster, int.MaxValue);
        }

        return CasterAllows(caster, c, units);
    }

    // A loop, so that asking about a skill makes no garbage.
    private static bool AnyEnemyWithin(IReadOnlyList<BattleUnit> units, BattleUnit caster, int range)
    {
        for (var i = 0; i < units.Count; i++)
        {
            var u = units[i];
            if (u.Alive && u.Side != caster.Side && u.Cell.DistanceTo(caster.Cell) <= range)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The parts of a player condition that do not depend on a target.</summary>
    public bool CasterAllows(BattleUnit caster, SkillConditions c, IReadOnlyList<BattleUnit> units)
    {
        if (c.SelfHpBelowBp is { } self && !Below(caster, self))
        {
            return false;
        }

        if (c.AllyHpBelowBp is { } ally && !units.Any(u => u.Alive && u.Side == caster.Side && Below(u, ally)))
        {
            return false;
        }

        if (c.AdjacentEnemiesAtLeast is { } adjacent && units.Count(
                u => u.Alive && u.Side != caster.Side && u.Cell.DistanceTo(caster.Cell) == 1) < adjacent)
        {
            return false;
        }

        if (c.InDangerArea && !_inDanger(caster))
        {
            return false;
        }

        return !c.EnemyCastingBig || units.Any(u => u.Alive && u.Side != caster.Side && CastingBig(u));
    }

    /// <summary>Whether this unit may be the reason to use the skill.</summary>
    public bool Qualifies(EquippedSkill skill, BattleUnit target, int now)
    {
        var c = skill.Conditions;
        if (c is null)
        {
            switch (skill.Def.Category)
            {
                case SkillCategory.Finisher:
                    return target.IsBoss || Below(target, _config.SkillConditions.FinisherHpBelowBp);
                case SkillCategory.Heal:
                    return Below(target, _config.SkillConditions.HealHpBelowBp);
                case SkillCategory.Control:
                    return !target.Immobilized
                        && !skill.Def.Effects.Any(e => e is StatusEffect s && target.IsImmuneTo(s.Status, now));
                default:
                    return true;
            }
        }

        var targetsOwnSide = skill.Def.Targeting!.Affects != Affects.Enemies;
        return (c.TargetHpBelowBp is not { } hp || Below(target, hp))
            && (c.AllyHpBelowBp is not { } ally || !targetsOwnSide || Below(target, ally))
            && (!c.EnemyCastingBig || targetsOwnSide || CastingBig(target))
            && (c.TargetHasStatus is not { } has || target.HasStatus(has))
            && (c.TargetLacksStatus is not { } lacks || !target.HasStatus(lacks))
            && (!c.BossOnly || target.IsBoss);
    }

    /// <summary>Whether hitting this many units is enough.</summary>
    public bool EnoughHits(EquippedSkill skill, int hits, int enemiesAlive, bool reservesLeft)
    {
        if (hits == 0)
        {
            return false;
        }

        if (skill.Conditions is { } c)
        {
            return c.MinTargets is not { } min || hits >= min;
        }

        return skill.Def.Category != SkillCategory.AoeDamage
            || hits >= _config.AoeMinTargets
            || (enemiesAlive == 1 && !reservesLeft);
    }

    /// <summary>Which of two qualifying targets the category prefers; ties take lower hp, then id.</summary>
    public bool Prefer(EquippedSkill skill, BattleUnit candidate, BattleUnit best)
    {
        long difference = 0;
        switch (skill.Def.Category)
        {
            case SkillCategory.SingleDamage:
                difference = candidate.Hp - best.Hp;
                break;
            case SkillCategory.Heal:
                // Lower hp fraction, compared without division.
                difference = (long)best.Hp * candidate.MaxHp - (long)candidate.Hp * best.MaxHp;
                break;
            case SkillCategory.Control:
                difference = (candidate.Stats.PAtk + candidate.Stats.MAtk) - (best.Stats.PAtk + best.Stats.MAtk);
                break;
        }

        return difference != 0 ? difference > 0 : candidate.Hp < best.Hp;
    }

    private static bool Below(BattleUnit unit, int bp) => (long)unit.Hp * Bp.One < (long)unit.MaxHp * bp;

    private static bool CastingBig(BattleUnit unit) => unit.Casting?.Skill.Def.IsBig == true;
}
