using System;
using System.Collections.Generic;
using System.Linq;

namespace IdleRpg.Core;

/// <summary>Rules that some Rogue skills and their awakes need beyond the common effects.</summary>
internal sealed partial class Battle
{
    private const string PlagueHandler = "plague";

    internal BattleUnit? RandomEnemyInRange(BattleUnit caster, EquippedSkill skill)
    {
        var inRange = Enemies(caster)
            .Where(u => !u.HasStatus(StatusId.Stealth)
                && u.Cell.DistanceTo(caster.Cell) <= skill.Def.Targeting!.Range)
            .ToList();
        if (inRange.Count <= 1)
        {
            return inRange.FirstOrDefault();
        }

        return inRange[_rng.NextInt(0, inRange.Count - 1)];
    }

    internal bool AnyPoisonIn(BattleUnit caster, IReadOnlyList<HexCell> cells) =>
        Enemies(caster).Any(u => u.PoisonStacks > 0 && cells.Contains(u.Cell));

    internal int ConsumePoison(BattleUnit unit)
    {
        var stacks = unit.PoisonStacks;
        if (stacks > 0)
        {
            unit.OverTimes.RemoveAll(o => o.Status == StatusId.Poison);
            StatusEnded(unit, StatusId.Poison);
        }

        return stacks;
    }

    private void Hide(BattleUnit unit, string sourceId, int durationMs) =>
        TryApplyStatus(unit, unit, StatusId.Stealth, sourceId, durationMs, 0, Bp.One);

    private void StartHidden(BattleUnit unit)
    {
        foreach (var skill in unit.Spec.Skills)
        {
            if (skill.Def.Trait(SkillTrait.StartHidden) is not null
                && skill.Def.Effects.OfType<StatusEffect>().FirstOrDefault(e => e.Status == StatusId.Stealth)
                    is { } stealth)
            {
                Hide(unit, skill.Def.Id, stealth.DurationMs);
            }
        }
    }

    // What follows a skill's own effects: awake traits, then the shadow's repeat.
    private void AfterRogueSkill(
        BattleUnit unit, EquippedSkill skill, GaugeAction action, IReadOnlyList<BattleUnit> targets,
        List<(EffectDef Effect, IEffectHandler Handler)> perTarget, CastAim aim)
    {
        var killed = targets.Any(t => t.Side != unit.Side && t.Hp <= 0);
        if (skill.Def.Trait(SkillTrait.PoisonAroundSelf) is { } ring)
        {
            foreach (var enemy in Enemies(unit).Where(e => e.Cell.DistanceTo(unit.Cell) <= ring.Radius).ToList())
            {
                for (var i = 0; i < ring.Value; i++)
                {
                    TryApplyStatus(
                        unit, enemy, StatusId.Poison, skill.Def.Id, 0, 0, Bp.One, skill: skill.Def);
                }
            }
        }

        if (skill.Def.Trait(SkillTrait.RefundMpOnSneak) is not null && action.SneakTarget is not null)
        {
            ChangeMp(unit, Math.Min(unit.MaxMp, unit.Mp + skill.Def.MpCost));
        }

        if (killed && skill.Def.Trait(SkillTrait.StealthOnKill) is { } hide)
        {
            Hide(unit, skill.Def.Id, hide.Value);
        }

        if (killed && skill.Def.Trait(SkillTrait.StrikeNextOnKill) is not null)
        {
            StrikeNext(unit, skill, perTarget, aim);
        }

        RepeatAsShadow(unit, skill, targets, perTarget, aim);
    }

    // A free strike on the nearest enemy left; it does not chain.
    private void StrikeNext(
        BattleUnit unit, EquippedSkill skill, List<(EffectDef Effect, IEffectHandler Handler)> perTarget, CastAim aim)
    {
        var next = Enemies(unit)
            .Where(e => !e.HasStatus(StatusId.Stealth))
            .OrderBy(e => e.Cell.DistanceTo(unit.Cell))
            .ThenBy(e => e.Id)
            .FirstOrDefault();
        if (next is null)
        {
            return;
        }

        // A skill that strikes from where it stands does not go over to the next one either.
        if (skill.Def.Effects.OfType<DisplaceEffect>().FirstOrDefault(d => DisplaceHandler.IsJump(d.Mode)) is { } jump)
        {
            Jump(unit, next, jump);
        }

        if (unit.Cell.DistanceTo(next.Cell) > skill.Def.Targeting!.Range)
        {
            return;
        }

        var context = new EffectContext(this, unit, next, skill, aim.Cells);
        foreach (var (effect, handler) in perTarget)
        {
            if (next.Hp <= 0 || context.Missed)
            {
                break;
            }

            handler.Apply(context, effect);
        }
    }

    // The shadow repeats the damage of a skill at a share of its strength, counting for nothing else.
    private void RepeatAsShadow(
        BattleUnit unit, EquippedSkill skill, IReadOnlyList<BattleUnit> targets,
        List<(EffectDef Effect, IEffectHandler Handler)> perTarget, CastAim aim)
    {
        var share = unit.Sum(Stat.Clone);
        if (share <= 0 || skill.Def.Effects.Any(e => e is ModifierEffect { Stat: Stat.Clone }))
        {
            return;
        }

        var previous = _action;
        _action = new GaugeAction(unit, countsHits: false) { Direct = false };
        foreach (var effect in skill.Def.Effects.OfType<CustomEffect>())
        {
            if (effect.Handler == RandomHitsHandler.Name && targets.Count > 0)
            {
                _effects.Find(effect)?.Apply(
                    new EffectContext(this, unit, targets[0], skill, aim.Cells) { ScaleBp = share }, effect);
            }
        }

        foreach (var target in targets)
        {
            var context = new EffectContext(this, unit, target, skill, aim.Cells) { ScaleBp = share };
            foreach (var (effect, handler) in perTarget)
            {
                if (target.Hp <= 0 || context.Missed)
                {
                    break;
                }

                if (effect is DamageEffect or OverTimeEffect { Kind: OverTimeKind.Damage })
                {
                    handler.Apply(context, effect);
                }
            }
        }

        _action = previous;
    }

    /// <summary>Poison on a fallen enemy moves on to those next to it.</summary>
    private void SpreadPlague(BattleUnit dead)
    {
        var stacks = dead.PoisonStacks;
        if (stacks == 0)
        {
            return;
        }

        foreach (var unit in _units)
        {
            if (!unit.Alive || unit.Side == dead.Side
                || PassiveRule(unit, PlagueHandler) is not var (effect, skill))
            {
                continue;
            }

            var share = Param(effect, "base") + Param(effect, "perLevel") * (skill.Level - 1);
            var spread = (int)Math.Min(stacks, ((long)stacks * share + Bp.One - 1) / Bp.One);
            var radius = Param(effect, "radius");
            foreach (var enemy in Enemies(unit).Where(e => e.Cell.DistanceTo(dead.Cell) <= radius).ToList())
            {
                for (var i = 0; i < spread; i++)
                {
                    TryApplyStatus(unit, enemy, StatusId.Poison, skill.Def.Id, 0, 0, Bp.One, skill: skill.Def);
                }
            }

            return;
        }
    }
}
