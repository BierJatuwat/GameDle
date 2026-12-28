using System.Collections.Generic;
using System.Linq;

namespace IdleRpg.Core;

/// <summary>Counting, filling and spending class gauges (docs/character/03 section 7).</summary>
internal sealed partial class Battle
{
    private readonly GaugeRegistry _gaugeUses;

    /// <summary>The basic attack or cast being resolved; null for anything else that deals damage.</summary>
    private GaugeAction? _action;

    private void CountPAtkHit(BattleUnit unit, AtkType type, int hit)
    {
        if (type == AtkType.P && _action is { CountsHits: true } action && action.Unit == unit
            && !action.LandedHits.Contains(hit))
        {
            action.LandedHits.Add(hit);
        }
    }

    internal int ActionBonusBp(BattleUnit unit) => _action?.Unit == unit ? _action.DamageBonusBp : 0;

    internal void BoostAction(BattleUnit unit, int bonusBp)
    {
        if (_action?.Unit == unit)
        {
            _action.DamageBonusBp += bonusBp;
        }
    }

    // A full spell gauge waits for a spell that a use can change; that spell does not count toward it.
    private bool SpendOnSpell(BattleUnit unit, SkillDef skill, BattleUnit? target)
    {
        var spent = false;
        _spell = skill;
        _spellTarget = target;
        for (var i = 0; i < unit.Spec.Gauges.Count; i++)
        {
            var gauge = unit.Spec.Gauges[i];
            if (gauge.Def.CountsOn != GaugeCount.SpellCast || !skill.Tags.Contains(SkillTag.Spell))
            {
                continue;
            }

            var full = gauge.Def.FullAtTier(gauge.Tier);
            if (unit.Sum(Stat.MetamagicAll) > 0)
            {
                // Every spell is altered and the gauge keeps what it had.
                var held = unit.GaugeValues[i];
                if (TrySpend(unit, i, null) && unit.GaugeValues[i] != held)
                {
                    unit.GaugeValues[i] = held;
                    _events.Add(new GaugeChangeEvent(_now, unit.Id, gauge.Def.Id, held, full));
                }
            }
            else if (unit.GaugeValues[i] >= full && TrySpend(unit, i, null))
            {
                spent = true;
            }
        }

        return spent;
    }

    private void CountSpell(BattleUnit unit, SkillDef skill)
    {
        if (!skill.Tags.Contains(SkillTag.Spell))
        {
            return;
        }

        for (var i = 0; i < unit.Spec.Gauges.Count; i++)
        {
            var gauge = unit.Spec.Gauges[i];
            var full = gauge.Def.FullAtTier(gauge.Tier);
            if (gauge.Def.CountsOn == GaugeCount.SpellCast && unit.GaugeValues[i] < full)
            {
                var worth = skill.Trait(SkillTrait.SpellCount)?.Value ?? 1;
                unit.GaugeValues[i] = System.Math.Min(full, unit.GaugeValues[i] + worth);
                _events.Add(new GaugeChangeEvent(_now, unit.Id, gauge.Def.Id, unit.GaugeValues[i], full));
            }
        }
    }

    /// <summary>Adds the action's landed hits one at a time, spending each time the gauge fills.</summary>
    private void CountHits(BattleUnit unit, GaugeAction action, BattleUnit? preferred)
    {
        for (var i = 0; i < unit.Spec.Gauges.Count && unit.Hp > 0; i++)
        {
            var gauge = unit.Spec.Gauges[i];
            if (gauge.Def.CountsOn != GaugeCount.PAtkHit)
            {
                continue;
            }

            var full = Full(unit, gauge);
            var pending = action.LandedHits.Count;
            while (true)
            {
                var added = System.Math.Min(pending, full - unit.GaugeValues[i]);
                if (added > 0)
                {
                    pending -= added;
                    unit.GaugeValues[i] += added;
                    _events.Add(new GaugeChangeEvent(_now, unit.Id, gauge.Def.Id, unit.GaugeValues[i], full));
                }

                if (unit.GaugeValues[i] < full || !TrySpend(unit, i, AttackTarget(unit, preferred)))
                {
                    break;
                }
            }
        }
    }

    private BattleUnit? AttackTarget(BattleUnit unit, BattleUnit? preferred)
    {
        bool Reachable(BattleUnit? u) =>
            u is { Alive: true } && u.Side != unit.Side && !u.HasStatus(StatusId.Stealth)
            && u.Cell.DistanceTo(unit.Cell) <= unit.Stats.AttackRange;

        return Reachable(preferred) ? preferred
            : Reachable(unit.Target) ? unit.Target
            : _units.FirstOrDefault(Reachable);
    }

    /// <summary>
    /// The first opened use whose condition holds, in the player's order; the base mechanic if
    /// none does.
    /// </summary>
    private bool TrySpend(BattleUnit unit, int index, BattleUnit? target)
    {
        var gauge = unit.Spec.Gauges[index];
        var candidates = new List<GaugeUseDef>();
        GaugeUseDef? fallback = null;
        foreach (var choice in gauge.Uses)
        {
            var use = gauge.Def.Uses.First(u => u.Id == choice.UseId);
            if (use.IsBase)
            {
                fallback = use;
            }
            else if (choice.Condition is null
                ? _gaugeUses.Find(use.Effect)?.Wants(Context(unit, gauge, use, target)) == true
                : _conditions.CasterAllows(unit, choice.Condition, _units))
            {
                candidates.Add(use);
            }
        }

        if (fallback is not null)
        {
            candidates.Add(fallback);
        }

        // A tier can let one full spell gauge change the spell in two ways.
        var wanted = gauge.Def.CountsOn == GaugeCount.SpellCast && unit.Passive("doubleModify") is not null ? 2 : 1;
        var spent = 0;
        foreach (var use in candidates)
        {
            var context = Context(unit, gauge, use, target);
            if (_gaugeUses.Find(use.Effect) is not { } handler || !handler.CanUse(context))
            {
                continue;
            }

            unit.GaugeValues[index] = 0;
            _events.Add(new GaugeUseEvent(_now, unit.Id, gauge.Def.Id, use.Id));
            if (spent == 0)
            {
                _events.Add(new GaugeChangeEvent(_now, unit.Id, gauge.Def.Id, 0, Full(unit, gauge)));
            }

            // The use itself is not an action, so its hits are not counted.
            var action = _action;
            if (action is not null)
            {
                action.CountsHits = false;
            }

            handler.Apply(context, use.ValueAt(gauge.Tier));
            if (++spent == wanted)
            {
                break;
            }
        }

        return spent > 0;
    }

    // A gauge that counts healing and damage is measured against the holder's max HP.
    private static int Full(BattleUnit unit, EquippedGauge gauge)
    {
        var full = gauge.Def.FullAtTier(gauge.Tier);
        if (gauge.Def.CountsOn == GaugeCount.PAtkHit && unit.Sum(Stat.MomentumFull) is > 0 and var fewer)
        {
            return System.Math.Min(full, fewer);
        }

        return gauge.Def.CountsOn == GaugeCount.HealAndDamage
            ? (int)System.Math.Max(1, Bp.Mul(unit.MaxHp, full))
            : full;
    }

    private GaugeContext Context(BattleUnit unit, EquippedGauge gauge, GaugeUseDef use, BattleUnit? target) =>
        new GaugeContext(this, unit, target, use.Id) { Use = use, Tier = gauge.Tier };

    private sealed class GaugeAction
    {
        /// <summary>A critical hit has already cut the cooldown this cast.</summary>
        public bool CooldownCut { get; set; }

        public GaugeAction(BattleUnit unit, bool countsHits = true)
        {
            Unit = unit;
            CountsHits = countsHits;
        }

        public BattleUnit Unit { get; }

        public bool CountsHits { get; set; }

        /// <summary>Which hit numbers connected with at least one target.</summary>
        public List<int> LandedHits { get; } = new List<int>();

        public int DamageBonusBp { get; set; }

        public int CritBonusBp { get; set; }

        public bool Intercepted { get; set; }

        /// <summary>Strength of a second target for a single-target spell; 0 for none.</summary>
        public int TwinBp { get; set; }

        public int StatusChanceBonusBp { get; set; }

        /// <summary>A basic attack or a cast, as opposed to an area pulse.</summary>
        public bool Direct { get; init; } = true;

        /// <summary>The unit was hidden when this action began.</summary>
        public bool FromStealth { get; init; }

        /// <summary>The first target this action hit with a Sneak Attack.</summary>
        public BattleUnit? SneakTarget { get; set; }
    }
}
