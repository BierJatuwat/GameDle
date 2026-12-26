using System.Collections.Generic;
using System.Linq;

namespace IdleRpg.Core;

/// <summary>
/// Decides whether a skill is worth using and which targets qualify (docs/02 section 12).
/// </summary>
internal sealed class ConditionEvaluator
{
    private readonly CombatConfig _config;

    public ConditionEvaluator(CombatConfig config) => _config = config;

    /// <summary>Conditions about the caster and the field, checked before aiming.</summary>
    public bool CasterAllows(BattleUnit caster, EquippedSkill skill, IReadOnlyList<BattleUnit> units)
    {
        var c = skill.Conditions;
        if (c is null)
        {
            var category = skill.Def.Category;
            if (category == SkillCategory.Buff || category == SkillCategory.Defense)
            {
                return units.Any(u => u.Alive && u.Side != caster.Side
                        && u.Cell.DistanceTo(caster.Cell) <= _config.SkillConditions.BuffEnemyRange)
                    && caster.Shields.All(s => s.SourceId != skill.Def.Id || s.CasterId != caster.Id);
            }

            return category != SkillCategory.Summon || units.Any(u => u.Alive && u.Side != caster.Side);
        }

        if (c.SelfHpBelowBp is { } self && !Below(caster, self))
        {
            return false;
        }

        if (c.AllyHpBelowBp is { } ally && !units.Any(u => u.Alive && u.Side == caster.Side && Below(u, ally)))
        {
            return false;
        }

        if (c.MpAboveBp is { } mp && (long)caster.Mp * Bp.One <= (long)caster.Stats.MaxMp * mp)
        {
            return false;
        }

        return !c.EnemyCastingBig || units.Any(u => u.Alive && u.Side != caster.Side && CastingBig(u));
    }

    /// <summary>Whether this unit may be the reason to use the skill.</summary>
    public bool Qualifies(EquippedSkill skill, BattleUnit target)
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
                    return !target.Statuses.Any(IsImmobilizing);
                default:
                    return true;
            }
        }

        var targetsOwnSide = skill.Def.Targeting!.Affects != Affects.Enemies;
        return (c.TargetHpBelowBp is not { } hp || Below(target, hp))
            && (c.AllyHpBelowBp is not { } ally || !targetsOwnSide || Below(target, ally))
            && (!c.EnemyCastingBig || targetsOwnSide || CastingBig(target))
            && (c.TargetHasStatus is not { } has || target.Statuses.Contains(has))
            && (c.TargetLacksStatus is not { } lacks || !target.Statuses.Contains(lacks))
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
            || hits >= 2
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

    private static bool IsImmobilizing(StatusId status) =>
        status is StatusId.Stun or StatusId.Knockdown or StatusId.Hold
            or StatusId.Sleep or StatusId.Daze or StatusId.Dance;
}
