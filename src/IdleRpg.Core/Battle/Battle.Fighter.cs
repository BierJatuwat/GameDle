using System.Linq;

namespace IdleRpg.Core;

/// <summary>Fighter tiers: what Momentum's uses and the tier passives do.</summary>
internal sealed partial class Battle
{
    private const string SpellbladeSource = "spellblade";

    private void StartClassMechanics()
    {
        foreach (var unit in _units)
        {
            StartFullGauges(unit);
            StartShield(unit);
            StartCharges(unit);
        }

        CastStartingSkills();
    }

    private void StartFullGauges(BattleUnit unit)
    {
        if (unit.Passive("startFull") is not { } passive)
        {
            return;
        }

        for (var i = 0; i < unit.Spec.Gauges.Count; i++)
        {
            var gauge = unit.Spec.Gauges[i];
            if (gauge.Def.Class == passive.Def.Class)
            {
                unit.GaugeValues[i] = gauge.Def.FullAtTier(gauge.Tier);
                _events.Add(new GaugeChangeEvent(
                    _now, unit.Id, gauge.Def.Id, unit.GaugeValues[i], unit.GaugeValues[i]));
            }
        }
    }

    private void AfterSkill(BattleUnit unit, SkillDef skill)
    {
        if (unit.Passive("spellblade") is not null)
        {
            unit.Spellblade = skill.Tags.Contains(SkillTag.Spell);
        }
    }

    // Extra hits that ride on a basic attack which landed.
    private void SpellbladeHit(BattleUnit unit, BattleUnit target, bool wasSpell)
    {
        if (unit.Passive("spellblade") is not { } passive)
        {
            return;
        }

        if (target.Alive)
        {
            Strike(unit, target, AtkType.P, passive.Def.Param("pBp"), SpellbladeSource, neverMiss: true);
        }

        if (wasSpell && target.Alive)
        {
            Strike(unit, target, AtkType.M, passive.Def.Param("mBp"), SpellbladeSource, neverMiss: true);
        }
    }

    /// <summary>Whether a single-target skill is ready by the unit's next attack.</summary>
    internal bool SingleSkillReady(BattleUnit unit) =>
        unit.Spec.Skills.Select((s, i) => (Skill: s, Index: i)).Any(x =>
            x.Skill.Def.Category is SkillCategory.SingleDamage or SkillCategory.Finisher
            && unit.SkillReadyAt[x.Index] <= _now + unit.Slowed(unit.Stats.AttackIntervalMs)
            && unit.Mp >= x.Skill.Def.MpCost);

    /// <summary>The first enemy in attack range that is casting a big skill.</summary>
    internal BattleUnit? BigCasterInReach(BattleUnit unit) =>
        _units.FirstOrDefault(u => u.Alive && u.Side != unit.Side && u.Casting?.Skill.Def.IsBig == true
            && u.Cell.DistanceTo(unit.Cell) <= unit.Stats.AttackRange);
}
