using System;
using System.Linq;

namespace IdleRpg.Core;

/// <summary>Rules that some Bard skills need beyond the common effects.</summary>
internal sealed partial class Battle
{
    private const string GlowSkill = "faerie-fire";

    private bool _echoing;

    internal int RollOneOf(int sides) => _rng.NextInt(0, sides - 1);

    // Jack of All Trades: a skill of another class also counts a share of the other attack.
    internal int CrossAtkBonus(BattleUnit unit, SkillDef? skill, AtkType type)
    {
        var share = unit.Sum(Stat.CrossAtk);
        if (share <= 0 || skill is null || skill.Classes.Any(c => c.Class == ClassId.Bard))
        {
            return 0;
        }

        return (int)Bp.Mul(unit.Atk(type == AtkType.M ? AtkType.P : AtkType.M), share);
    }

    internal void ShieldPerHit(BattleUnit unit, string sourceId, int bp, int durationMs)
    {
        // The same source replaces its shield, so the new one carries what was there.
        var held = unit.Shields.Where(s => s.CasterId == unit.Id && s.SourceId == sourceId).Sum(s => s.Amount);
        AddShield(unit, unit, sourceId, held + (int)Bp.Mul(HigherAtk(unit), bp), durationMs, NoTraits);
    }

    internal void HpShieldPerHit(BattleUnit unit, string sourceId, int bp, int durationMs)
    {
        var held = unit.Shields.Where(s => s.CasterId == unit.Id && s.SourceId == sourceId).Sum(s => s.Amount);
        AddShield(unit, unit, sourceId, held + (int)Bp.Mul(unit.MaxHp, bp), durationMs, NoTraits);
    }

    /// <summary>Spends every charge and returns their strengths added up, 10000 for a full one.</summary>
    internal int TakeCharges(BattleUnit unit)
    {
        var strength = unit.Charges.Sum(c => c.StrengthBp);
        var index = NoteGauge(unit);
        if (unit.Charges.Count > 0 && index >= 0)
        {
            var gauge = unit.Spec.Gauges[index];
            unit.Charges.Clear();
            _events.Add(new GaugeChangeEvent(_now, unit.Id, ChargeGauge, 0, gauge.Def.MaxCharges[gauge.Tier - 1]));
        }

        return strength;
    }

    /// <summary>Death outright: shields and wards do not help.</summary>
    internal void Slay(BattleUnit caster, BattleUnit target, string sourceId)
    {
        var amount = target.Hp;
        var broken = ApplyDamage(
            caster, target, sourceId, amount, false, AtkType.M,
            StrikeTags(caster, SkillOf(caster, sourceId)?.Def, sourceId, AtkType.M, null), pierce: true);
        AfterDamage(caster, target, broken, target.Hp <= 0);
    }

    private void ChargeSpent(BattleUnit unit) => ReadyAgain(unit, SkillTrait.FreeOnCharge);

    private void FreeCastOnEvade(BattleUnit unit) => ReadyAgain(unit, SkillTrait.FreeOnEvade);

    private void ReadyAgain(BattleUnit unit, string trait)
    {
        for (var i = 0; i < unit.Spec.Skills.Count; i++)
        {
            // Only while it is cooling down, so casts do not pile up.
            if (unit.Spec.Skills[i].Def.Trait(trait) is not null && unit.SkillReadyAt[i] > _now)
            {
                unit.SkillReadyAt[i] = _now;
            }
        }
    }

    private void FadedShield(BattleUnit holder, ActiveShield shield)
    {
        if (shield.Traits.Any(t => t.Name == SkillTrait.ShieldToHeal) && shield.Amount > 0)
        {
            var caster = _units.First(u => u.Id == shield.CasterId);
            Heal(caster, holder, shield.SourceId, shield.Amount);
        }
    }

    // A glowing target gives an extra note, once for each time it is lit.
    private void GlowNote(BattleUnit unit, BattleUnit target)
    {
        var index = NoteGauge(unit);
        if (index < 0 || unit.Passive("notes") is not { } notes
            || !unit.Spec.Skills.Any(s => s.Def.Id == GlowSkill && s.Def.Trait(SkillTrait.GlowNote) is not null)
            || !target.Modifiers.Any(m => m.SourceId == GlowSkill)
            || !unit.Glowed.Add((target.Id, target.Modifiers.First(m => m.SourceId == GlowSkill).ExpiresAt)))
        {
            return;
        }

        AddNote(unit, unit.Spec.Gauges[index], notes, NoteType.Control);
    }

    // Words of Creation: the skill before this one happens again, weaker.
    private void Echo(BattleUnit unit, EquippedSkill skill)
    {
        // The skill that starts the echoing is not a use that repeats, nor one to be repeated.
        if (skill.Def.Effects.OfType<ModifierEffect>().Any(m => m.Stat == Stat.Echo))
        {
            return;
        }

        var share = unit.Sum(Stat.Echo);
        var previous = unit.PreviousSkill;
        unit.PreviousSkill = skill;
        if (_echoing || share <= 0 || previous is null || previous.Def.Id == skill.Def.Id
            || Aim(unit, previous, checkConditions: false) is not { } aim)
        {
            return;
        }

        _echoing = true;
        foreach (var target in aim.Targets)
        {
            var context = new EffectContext(this, unit, target, previous, aim.Cells) { ScaleBp = share };
            foreach (var effect in previous.Def.Effects)
            {
                if (target.Hp <= 0 || context.Missed)
                {
                    break;
                }

                if (effect is DamageEffect or HealEffect or ShieldEffect or OverTimeEffect or ModifierEffect or StatusEffect)
                {
                    _effects.Find(effect)?.Apply(context, effect);
                }
            }
        }

        _echoing = false;
    }
}
