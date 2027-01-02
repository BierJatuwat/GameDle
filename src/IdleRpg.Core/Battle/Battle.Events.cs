using System;
using System.Collections.Generic;
using System.Linq;

namespace IdleRpg.Core;

/// <summary>
/// What happened, told to whoever listens. An occurrence goes by several names at once, and each
/// trigger answers it at most once.
/// </summary>
internal sealed partial class Battle
{
    private static readonly string[] OnCast = { "cast" };
    private static readonly string[] OnHealed = { "healed" };
    private static readonly string[] OnShielded = { "shielded" };
    private static readonly string[] OnBuffed = { "buffed" };
    private static readonly string[] OnStatus = { "statusGained" };
    private static readonly string[] OnStatusOnEnemy = { "statusGained", "statusInflicted" };
    private static readonly string[] OnMiss = { "miss", "evade" };
    private static readonly string[] OnMeleeMiss = { "miss", "evade", "meleeEvade" };
    private static readonly string[] OnAttacked = { "attacked" };
    private static readonly string[] OnShieldBreak = { "shieldBreak" };
    private static readonly string[] OnKill = { "kill" };
    private static readonly string[] OnAllyDeath = { "allyDeath" };
    private static readonly string[] OnSelfDeath = { "selfDeath" };
    private static readonly string[] OnHpPaid = { "hpPaid" };

    private Action<Occurrence>? _observer;

    private BattleUnit? _swinging;

    private int _hand;

    // Nothing is worked out about an occurrence that nobody can hear.
    private bool Listening(BattleUnit one, BattleUnit other) =>
        _observer != null || one.Triggers.Count > 0 || other.Triggers.Count > 0;

    /// <summary>Tells the doer and the one it is done to; either may be absent.</summary>
    private void Raise(BattleUnit? doer, BattleUnit? receiver, string[] events, TagSet tags)
    {
        _observer?.Invoke(new Occurrence(
            _now, doer?.Id, receiver?.Id,
            events.SelectMany(e => _config.Events.Including(e)).Distinct().ToList(), tags));
        // Trying a blow out sets nothing off.
        if (_probe is not null)
        {
            return;
        }

        if (doer != null && doer == receiver)
        {
            Hear(doer, doer, null, events, tags);
            return;
        }

        if (doer != null)
        {
            Hear(doer, receiver ?? doer, EventDef.Doer, events, tags);
        }

        if (receiver != null)
        {
            Hear(receiver, doer ?? receiver, EventDef.Receiver, events, tags);
        }
    }

    /// <summary>
    /// Runs the holder's triggers for one occurrence. Heals, shields and self modifiers go to the
    /// holder; everything else goes to the other unit involved.
    /// </summary>
    private void Hear(BattleUnit holder, BattleUnit other, string? side, string[] events, TagSet tags)
    {
        if (holder.Triggers.Count == 0)
        {
            return;
        }

        for (var i = 0; i < events.Length; i++)
        {
            foreach (var trigger in holder.Triggers.ToArray())
            {
                if (!Answers(trigger, events[i], side) || AnsweredEarlier(trigger, events, i, side)
                    || !trigger.Filter.Matches(tags)
                    // The other weapon's swing is not this one's.
                    || (trigger.Effect.Hand != 0 && _hand != 0 && _swinging == holder && trigger.Effect.Hand != _hand)
                    || (holder.Hp <= 0 && events[i] != OnSelfDeath[0])
                    || (trigger.Effect.IgnoresProc && _config.Tags.Has(tags, "source", "proc"))
                    || !holder.Active(trigger.Effect.While))
                {
                    continue;
                }

                if (trigger.Effect.OncePerAction && (_areaPulse ?? _action) is { } action)
                {
                    if (trigger.LastAction == action)
                    {
                        continue;
                    }

                    trigger.LastAction = action;
                }

                if (trigger.Effect.Every > 1 && ++trigger.Seen % trigger.Effect.Every != 0)
                {
                    continue;
                }

                // Rolled last, so nothing else decides how often the dice are used.
                if (trigger.ReadyAt > _now || (trigger.Effect.ChanceBp > 0 && !_rng.Roll(trigger.Effect.ChanceBp)))
                {
                    continue;
                }

                if (_triggerDepth >= _config.TriggerMaxDepth)
                {
                    Debug($"t={_now} {trigger.Skill.Def.Id}: trigger depth limit reached");
                    return;
                }

                Run(trigger, holder, other);
            }
        }
    }

    private bool Answers(ActiveTrigger trigger, string name, string? side)
    {
        var on = trigger.Effect.On;
        var including = _config.Events.Including(name);
        var found = false;
        for (var i = 0; i < including.Count && !found; i++)
        {
            found = including[i] == on;
        }

        if (!found || side is null)
        {
            return found;
        }

        var view = trigger.Effect.View ?? _config.Events.View(on);
        return view == EventDef.Any || view == side;
    }

    private bool AnsweredEarlier(ActiveTrigger trigger, string[] events, int upTo, string? side)
    {
        for (var i = 0; i < upTo; i++)
        {
            if (Answers(trigger, events[i], side))
            {
                return true;
            }
        }

        return false;
    }

    private void Run(ActiveTrigger trigger, BattleUnit holder, BattleUnit other)
    {
        var ready = trigger.ReadyAt;
        trigger.ReadyAt = _now + trigger.Effect.InternalCooldownMs;
        var wentOut = false;
        _triggerDepth++;
        var action = _action;
        _action = null;
        var origin = _origin;
        _origin = "proc";
        // What a trigger does is no swing of either hand.
        var swinging = _swinging;
        var hand = _hand;
        SwingingHand(null, 0);
        var missed = false;
        foreach (var effect in trigger.Effect.Effects)
        {
            if (effect is CastSkillEffect cast)
            {
                wentOut |= CastFromItem(holder, other, cast, trigger.Skill.Def.Id);
                continue;
            }

            if (effect is NextActionEffect next)
            {
                if (!holder.Pending.Contains(next))
                {
                    holder.Pending.Add(next);
                }

                continue;
            }

            var toHolder = effect is HealEffect or ShieldEffect
                || effect is ModifierEffect { Target: Affects.Self };
            var target = toHolder ? holder : other;
            if (target.Hp <= 0 || (missed && !toHolder))
            {
                continue;
            }

            var context = new EffectContext(this, holder, target, trigger.Skill, new[] { target.Cell });
            _effects.Find(effect)?.Apply(context, effect);
            missed |= context.Missed;
        }

        // A trigger that only casts, and found nobody, has not been used.
        if (!wentOut && trigger.Effect.Effects.All(e => e is CastSkillEffect))
        {
            trigger.ReadyAt = ready;
        }

        // A counter of the holder's own skill is a weapon attack like any other use of it.
        if (TraitFor(holder, trigger.Skill.Def) is { Kind: WeaponTraitKind.Sweep or WeaponTraitKind.Pierce } trait
            && other.Side != holder.Side && trigger.Effect.Effects.Any(e => e is DamageEffect))
        {
            WeaponReach(holder, trigger.Skill, trait, TargetExtra(holder, other, trait), new[] { other }, null);
        }

        _origin = origin;
        _action = action;
        SwingingHand(swinging, hand);
        _triggerDepth--;
    }

    /// <summary>One instance of damage: who did it, and what it took from whom.</summary>
    private void RaiseDamage(BattleUnit source, BattleUnit target, Dealt dealt, bool struck)
    {
        if (!Listening(source, target))
        {
            return;
        }

        var direct = _config.Tags.Has(dealt.Tags, "source", "direct");
        var names = new List<string>
        {
            struck ? "hit" : "damageDealt",
            direct ? "hitTaken" : "damageTaken",
        };
        if (dealt.Lost)
        {
            names.Add("hpLost");
        }

        if (dealt.Absorbed)
        {
            names.Add("shieldAbsorb");
        }

        Raise(source, target, names.ToArray(), dealt.Tags);
    }

    private void RaiseStatus(BattleUnit caster, BattleUnit target, StatusId status, string sourceId)
    {
        if (!Listening(caster, target))
        {
            return;
        }

        var name = status.ToString();
        var tags = EffectTags(caster, sourceId, _origin ?? "skill")
            .Union(_config.Tags.With("status", char.ToLowerInvariant(name[0]) + name.Substring(1)));
        Raise(caster, target, caster.Side != target.Side ? OnStatusOnEnemy : OnStatus, tags);
    }

    private void RaiseEffect(BattleUnit caster, BattleUnit target, string[] events, string sourceId)
    {
        if (Listening(caster, target))
        {
            Raise(caster, target, events, EffectTags(caster, sourceId, _origin ?? "skill"));
        }
    }

    private void RaiseDeath(BattleUnit dead)
    {
        if (_observer == null && _units.All(u => u.Triggers.Count == 0))
        {
            return;
        }

        Raise(null, dead, OnSelfDeath, TagSet.Empty);
        foreach (var ally in _units.Where(u => u != dead && u.Alive && u.Side == dead.Side).ToList())
        {
            Raise(dead, ally, OnAllyDeath, TagSet.Empty);
        }
    }
}

/// <summary>What one instance of damage came to.</summary>
internal readonly struct Dealt
{
    public Dealt(int brokenShields, bool lost, bool absorbed, TagSet tags)
    {
        BrokenShields = brokenShields;
        Lost = lost;
        Absorbed = absorbed;
        Tags = tags;
    }

    public int BrokenShields { get; }

    public bool Lost { get; }

    public bool Absorbed { get; }

    public TagSet Tags { get; }
}
