using System;
using System.Collections.Generic;
using System.Linq;

namespace IdleRpg.Core;

/// <summary>Statuses, modifiers, over-time effects, lingering areas and triggers.</summary>
internal sealed partial class Battle
{
    private readonly List<AreaZone> _areas = new List<AreaZone>();
    private int _nextAreaId;
    private int _triggerDepth;

    // Passives apply once everyone is on the board.
    private void ApplyPassives()
    {
        foreach (var unit in _units)
        {
            ApplyPassives(unit);
        }
    }

    private void ApplyPassives(BattleUnit unit)
    {
        foreach (var skill in unit.Spec.Skills.Where(s => s.Def.Kind == SkillKind.Passive))
        {
            foreach (var effect in skill.Def.Effects)
            {
                if (effect is ModifierEffect { Filter: not null } or ModifierEffect { While: not null })
                {
                    var only = (ModifierEffect)effect;
                    AddConditional(unit, skill.Def.Id, only, only.Value.At(skill.Level));
                }
                else if (effect is ModifierEffect modifier)
                {
                    var stat = modifier.Stat;
                    if (stat == Stat.ElementDamage)
                    {
                        if (skill.Element is not { } element)
                        {
                            Debug($"{skill.Def.Id}: no element chosen, skipped");
                            continue;
                        }

                        stat = ElementStat(element);
                    }

                    AddModifier(
                        unit, unit, skill.Def.Id, stat, modifier.Value.At(skill.Level), modifier.DurationMs);
                }
                else if (effect is TriggerEffect trigger)
                {
                    AddTrigger(unit, unit, skill, trigger);
                }
                else if (effect is CustomEffect { Handler: InterceptHandler or LowHpRegenHandler or PlagueHandler })
                {
                    // Read where it matters.
                }
                else if (effect is CustomEffect rule && _effects.Find(rule) is { } handler)
                {
                    handler.Apply(new EffectContext(this, unit, unit, skill, new[] { unit.Cell }), rule);
                }
                else
                {
                    Debug($"{skill.Def.Id}: passive {effect.GetType().Name} skipped");
                }
            }
        }

        StartHidden(unit);
        unit.MaxHp = (int)Math.Max(1, Bp.Mul(unit.Stats.MaxHp, Bp.One + unit.Sum(Stat.MaxHp)));
        unit.Hp = unit.Spec.StartHp ?? unit.MaxHp;
    }

    // An element's modifier is named after its stat code, which older event logs carry.
    private string ElementStat(string element)
    {
        var index = _config.Tags.IndexOf("element", element);
        return Stat.ElementDamage + "." + (index < 0 ? element : _config.Tags.Tags[index].StatCode ?? element);
    }

    internal int DamageDealtBp(BattleUnit unit, SkillDef? skill)
    {
        var sum = unit.Sum(Stat.DamageDealt) + (skill != null ? ActionBonusBp(unit) : 0) + ShepherdBp(unit)
            + HarmonyBp(unit) + SongBp(unit, BattleSong);
        if (skill != null)
        {
            foreach (var tag in skill.Tags)
            {
                sum += unit.Sum(ElementStat(tag));
            }
        }

        return sum;
    }

    // ---- Statuses ----

    /// <summary>Rolls for the status on an enemy (unless certain) and applies it.</summary>
    internal void TryApplyStatus(
        BattleUnit caster, BattleUnit target, StatusId status, string sourceId,
        int durationMs, int valueBp, int chanceBp, int wakeBonusBp = 0, int drainBp = 0, int chanceBonusBp = 0,
        SkillDef? skill = null)
    {
        if (!target.Alive)
        {
            return;
        }

        if (status == StatusId.Stealth && target.HasStatus(StatusId.Exposed))
        {
            return;
        }

        if (status == StatusId.Exposed)
        {
            RemoveStatus(target, StatusId.Stealth);
        }

        if (target.IsImmuneTo(status, _now))
        {
            _events.Add(new StatusResistEvent(_now, caster.Id, target.Id, status, sourceId, true));
            return;
        }

        // A full chance means the source states none: it always sticks, with no roll.
        if (caster.Side != target.Side && chanceBp < Bp.One)
        {
            var bp = chanceBp + chanceBonusBp + caster.StatusPowerBp + SongBp(caster, CharmSong)
                - target.StatusResistBp;
            if (target.Conditional.Count > 0)
            {
                bp -= target.Filtered(Stat.StatusResist, StatusTags(caster, sourceId, status));
            }

            if (!_rng.Roll(Math.Max(_config.StatusMinBp, Math.Min(_config.StatusMaxBp, bp))))
            {
                _events.Add(new StatusResistEvent(_now, caster.Id, target.Id, status, sourceId, false));
                return;
            }
        }

        if (status == StatusId.Poison)
        {
            var total = (int)Bp.Mul(Bp.Mul(caster.Atk(AtkType.P), _config.Poison.TotalBp), Bp.One + valueBp);
            AddOverTime(
                caster, target, sourceId, OverTimeKind.Damage, status, AtkType.P, total,
                _config.Poison.DurationMs, DamageDealtBp(caster, null), skill);
            return;
        }

        if (StatusDurationBp(caster, target, sourceId, status) is var longer && longer != 0)
        {
            durationMs = (int)Math.Max(_config.TickMs, Bp.Mul(durationMs, Bp.One + longer));
        }

        if (status == StatusId.Slow && valueBp == 0)
        {
            valueBp = _config.DefaultSlowBp;
        }

        target.Statuses.RemoveAll(s => s.Status == status && s.CasterId == caster.Id && s.SourceId == sourceId);
        durationMs += target.FreezeLeft(_now);
        target.Statuses.Add(new ActiveStatus(status, valueBp, _now + durationMs, caster.Id, sourceId)
        {
            WakeBonusBp = wakeBonusBp,
            DrainBp = drainBp,
        });
        _events.Add(new StatusApplyEvent(_now, caster.Id, target.Id, status, sourceId, durationMs, valueBp, 1));
        if (StatusRules.IsImmobilizing(status))
        {
            CancelCast(target, CastInterruptReason.Interrupted);
        }

        RaiseStatus(caster, target, status, sourceId);
    }

    // How many burns the log tells of: those of one who keeps several at once, else the one status.
    private static int BurnsTold(BattleUnit unit) => Math.Max(
        unit.HasStatus(StatusId.Burn) ? 1 : 0,
        unit.OverTimes.Where(o => o.Status == StatusId.Burn && o.Source.BurnStacks > 1)
            .GroupBy(o => o.Source.Id).Select(g => g.Count()).DefaultIfEmpty(0).Max());

    /// <summary>Reports a status that has just lost an application, and starts boss immunity.</summary>
    private void StatusEnded(BattleUnit unit, StatusId status, BattleUnit? from = null)
    {
        var stacks = status == StatusId.Poison ? unit.PoisonStacks
            : status == StatusId.Burn && from is { BurnStacks: > 1 } ? BurnsTold(unit) : 0;
        if (stacks == 0 && unit.HasStatus(status))
        {
            return;
        }

        _events.Add(new StatusExpireEvent(_now, unit.Id, status, stacks));
        if (unit.IsBoss && (StatusRules.IsImmobilizing(status) || status == StatusId.Root))
        {
            unit.ImmuneUntil[(int)status] = _now + _config.BossStatusImmunityMs;
        }
    }

    private void RemoveStatus(BattleUnit unit, StatusId status)
    {
        if (unit.Statuses.RemoveAll(s => s.Status == status) > 0)
        {
            StatusEnded(unit, status);
        }
    }

    // ---- Modifiers ----

    /// <summary>The same skill from the same caster replaces its earlier value of that stat.</summary>
    internal void AddModifier(
        BattleUnit caster, BattleUnit target, string sourceId, string stat, int valueBp, int? durationMs)
    {
        var baseStat = stat.StartsWith(Stat.ElementDamage, StringComparison.Ordinal) ? Stat.ElementDamage : stat;
        if (!Stat.IsKnown(baseStat))
        {
            Debug($"t={_now} {sourceId}: unknown stat '{stat}', no effect");
        }
        else if (durationMs is not null && Stat.PermanentOnly(stat))
        {
            Debug($"t={_now} {sourceId}: '{stat}' cannot be temporary, no effect");
        }

        target.Modifiers.RemoveAll(m => m.Stat == stat && m.CasterId == caster.Id && m.SourceId == sourceId);
        if (durationMs is { } timed && caster.Side == target.Side && caster.Sum(Stat.BuffDuration) is var more && more != 0)
        {
            durationMs = (int)Math.Max(_config.TickMs, Bp.Mul(timed, Bp.One + more));
        }

        durationMs += target.FreezeLeft(_now);
        var expiresAt = durationMs is { } ms ? _now + ms : ActiveModifier.Never;
        target.Modifiers.Add(new ActiveModifier(stat, valueBp, expiresAt, caster.Id, sourceId));
        _events.Add(new ModifierApplyEvent(_now, caster.Id, target.Id, sourceId, stat, valueBp, durationMs ?? 0));
        if (caster.Side == target.Side)
        {
            RaiseEffect(caster, target, OnBuffed, sourceId);
        }
    }

    // ---- Over time ----

    internal void AddOverTime(
        BattleUnit caster, BattleUnit target, string sourceId, OverTimeKind kind, StatusId? status,
        AtkType atkType, int total, int durationMs, int damageDealtBp, SkillDef? skill = null)
    {
        if (!target.Alive)
        {
            return;
        }

        if (status is { } immune && target.IsImmuneTo(immune, _now))
        {
            _events.Add(new StatusResistEvent(_now, caster.Id, target.Id, immune, sourceId, true));
            return;
        }

        if (status == StatusId.Poison)
        {
            // Each stack keeps its own time; at the cap the oldest makes room.
            if (target.PoisonStacks >= (skill?.Trait(SkillTrait.PoisonMaxStacks)?.Value ?? _config.Poison.MaxStacks))
            {
                target.OverTimes.RemoveAt(target.OverTimes.FindIndex(o => o.Status == StatusId.Poison));
            }
        }
        else if (status == StatusId.Burn && caster.BurnStacks > 1)
        {
            while (target.OverTimes.Count(o => o.Source == caster && o.Status == status) >= caster.BurnStacks)
            {
                target.OverTimes.RemoveAt(target.OverTimes.FindIndex(o => o.Source == caster && o.Status == status));
            }
        }
        else
        {
            target.OverTimes.RemoveAll(o =>
                o.Source == caster && o.SourceId == sourceId && o.Kind == kind && o.Status == status);
        }

        var beats = Math.Max(1, durationMs / _config.OverTimeIntervalMs);
        var canCrit = kind == OverTimeKind.Damage && skill?.Trait(SkillTrait.OverTimeCanCrit) is not null;
        if (kind == OverTimeKind.Damage && caster.Passive("contagion") is { } contagion)
        {
            // It lasts longer at the same damage per beat.
            durationMs += (int)Bp.Mul(durationMs, contagion.Def.Param("longerBp"));
            var longer = Math.Max(1, durationMs / _config.OverTimeIntervalMs);
            total = (int)((long)total * longer / beats);
            beats = longer;
            canCrit = true;
        }

        // A longer status does the same damage per beat for more beats.
        if (status is { } lasting && StatusDurationBp(caster, target, sourceId, lasting) is var more && more != 0)
        {
            durationMs = (int)Math.Max(_config.OverTimeIntervalMs, Bp.Mul(durationMs, Bp.One + more));
            var changed = Math.Max(1, durationMs / _config.OverTimeIntervalMs);
            total = (int)((long)total * changed / beats);
            beats = changed;
        }

        target.OverTimes.Add(new ActiveOverTime(
            caster, sourceId, kind, status, atkType, total, beats, damageDealtBp)
        {
            CanCrit = canCrit,
            Tags = kind == OverTimeKind.Damage
                ? OverTimeTags(caster, sourceId, status, atkType, skill)
                : EffectTags(caster, sourceId, "overTime"),
            Endless = status == StatusId.Poison && skill?.Trait(SkillTrait.PoisonPersists) is not null,
        });
        if (status is { } applied)
        {
            var stacks = applied == StatusId.Poison ? target.PoisonStacks
                : applied == StatusId.Burn ? BurnsTold(target) : 1;
            _events.Add(new StatusApplyEvent(
                _now, caster.Id, target.Id, applied, sourceId, durationMs, 0, stacks));
            RaiseStatus(caster, target, applied, sourceId);
        }
    }

    private void TickOverTimes()
    {
        foreach (var unit in _units)
        {
            // A copy, since a beat can trigger effects that change the list.
            foreach (var effect in unit.OverTimes.ToArray())
            {
                if (!unit.Alive || unit.FrozenUntil > 0)
                {
                    break;
                }

                if (!unit.OverTimes.Contains(effect))
                {
                    continue;
                }

                var amount = effect.NextAmount();
                effect.Done++;
                if (amount > 0)
                {
                    if (effect.Kind == OverTimeKind.Heal)
                    {
                        Heal(effect.Source, unit, effect.SourceId, amount);
                    }
                    else
                    {
                        DamageOverTime(effect, unit, amount);
                    }
                }

                // The dead keep theirs, so that what happens on death can still see it.
                if (unit.Alive && !effect.Endless && effect.Done >= effect.Beats && unit.OverTimes.Remove(effect) && effect.Status is { } status)
                {
                    StatusEnded(unit, status, effect.Source);
                }
            }
        }
    }

    // Sleep that drains: a share of max HP each beat, without waking.
    private void DrainSleepers()
    {
        foreach (var unit in _units)
        {
            var sleep = unit.Statuses.FirstOrDefault(s => s.Status == StatusId.Sleep && s.DrainBp > 0);
            if (sleep is null || !unit.Alive || unit.FrozenUntil > 0)
            {
                continue;
            }

            var caster = _units.First(u => u.Id == sleep.CasterId);
            var amount = (int)Math.Max(1, Bp.Mul(unit.MaxHp, sleep.DrainBp));
            var broken = ApplyDamage(
                caster, unit, sleep.SourceId, amount, false, AtkType.M,
                OverTimeTags(caster, sleep.SourceId, StatusId.Sleep, AtkType.M, null));
            AfterDamage(caster, unit, broken, unit.Hp <= 0);
        }
    }

    /// <summary>Removes up to count harmful statuses, oldest first.</summary>
    private void Cleanse(BattleUnit unit, int count)
    {
        var harmful = unit.Statuses.Select(s => s.Status)
            .Concat(unit.OverTimes.Where(o => o.Kind == OverTimeKind.Damage && o.Status != null)
                .Select(o => o.Status!.Value))
            .Where(s => s != StatusId.Stealth)
            .Distinct()
            .Take(count)
            .ToList();
        foreach (var status in harmful)
        {
            unit.Statuses.RemoveAll(s => s.Status == status);
            unit.OverTimes.RemoveAll(o => o.Status == status);
            StatusEnded(unit, status);
        }
    }

    // No hit, crit or variance rolls; it neither wakes a sleeper nor gains the wake bonus.
    private void DamageOverTime(ActiveOverTime effect, BattleUnit target, int amount, string? sourceId = null)
    {
        var defense = Defense(target, effect.AtkType);
        var source = effect.Source;
        if (_probe is not null)
        {
            NotePeriodic(effect, target, amount, defense, sourceId ?? effect.SourceId);
            return;
        }

        var crit = effect.CanCrit && _rng.Roll(source.Stats.CritChanceBp + source.Sum(Stat.CritChance));
        var damage = DamageFormula.Damage(
            _config, amount, Bp.One, effect.DamageDealtBp + source.Filtered(Stat.DamageDealt, effect.Tags),
            target.Sum(Stat.DamageTaken) + target.Filtered(Stat.DamageTaken, effect.Tags), crit,
            source.Stats.CritDamageBp + source.Sum(Stat.CritDamage), Bp.One, defense);
        var broken = ApplyDamage(
            source, target, sourceId ?? effect.SourceId, damage, crit, effect.AtkType, effect.Tags);
        AfterDamage(effect.Source, target, broken, target.Hp <= 0);
    }

    private static int Defense(BattleUnit target, AtkType type)
    {
        var (value, stat) = type == AtkType.M
            ? (target.Stats.MagicResist, Stat.MagicResist)
            : (target.Stats.Armor, Stat.Armor);
        value += target.Sum(type == AtkType.M ? Stat.FlatMagicResist : Stat.FlatArmor);
        return (int)Math.Max(0, Bp.Mul(value, Bp.One + target.Sum(stat)));
    }

    // ---- Lingering areas ----

    internal void CreateArea(
        BattleUnit caster, EquippedSkill skill, AreaEffect effect, IReadOnlyList<HexCell> cells)
    {
        var area = new AreaZone(++_nextAreaId, caster, skill, effect, cells, _now + effect.DurationMs)
        {
            NextPulseAt = _now + effect.IntervalMs,
            DamageBonusBp = ActionBonusBp(caster),
            // Forward is toward the other side, wherever the cast was aimed.
            Direction = caster.Side == Side.Player ? PlayerFacing : EnemyFacing,
        };
        _areas.Add(area);
        _events.Add(new AreaCreateEvent(_now, caster.Id, skill.Def.Id, area.Id, cells, effect.DurationMs));
    }

    // Who is standing there is checked at every pulse.
    private void PulseAreas()
    {
        for (var i = 0; i < _areas.Count; i++)
        {
            var area = _areas[i];
            var interval = Math.Max(_config.TickMs, area.Effect.IntervalMs);
            var onEntry = area.Skill.Def.Trait(SkillTrait.StrikesOnEntry) is not null;
            if (area.Skill.Def.Trait(SkillTrait.FollowsCaster) is not null)
            {
                area = Follow(area);
                _areas[i] = area;
            }

            var pulse = !onEntry && area.NextPulseAt <= _now && area.NextPulseAt <= area.ExpiresAt;
            if (onEntry && _now > area.ExpiresAt - area.Effect.DurationMs && _now <= area.ExpiresAt)
            {
                // Standing in it or walking through it: once per interval for each unit.
                foreach (var target in InArea(area)
                    .Where(u => !area.StruckAt.TryGetValue(u.Id, out var at) || _now - at >= interval))
                {
                    area.StruckAt[target.Id] = _now;
                    StrikeWithArea(area, target);
                }
            }
            else if (pulse)
            {
                area.NextPulseAt += interval;
                _areaPulse = new object();
                foreach (var target in InArea(area))
                {
                    StrikeWithArea(area, target);
                }

                _areaPulse = null;
            }

            var spent = onEntry || area.NextPulseAt > area.ExpiresAt;
            if (spent && area.ExpiresAt <= _now)
            {
                _events.Add(new AreaExpireEvent(_now, area.Caster.Id, area.Skill.Def.Id, area.Id));
                _areas.RemoveAt(i--);
            }
            else if (pulse && area.Skill.Def.Trait(SkillTrait.DriftsForward) is not null)
            {
                var cells = area.Cells.Select(c => c.Offset(area.Direction)).ToArray();
                _areas[i] = area with { Cells = cells };
                _events.Add(new AreaCreateEvent(
                    _now, area.Caster.Id, area.Skill.Def.Id, area.Id, cells, area.ExpiresAt - _now));
            }
        }
    }

    // A mobility skill aims at its user; the ground it leaves behind is against enemies.
    private static Affects AreaAffects(AreaZone area) =>
        area.Skill.Def.Mobility is not null ? Affects.Enemies : area.Skill.Def.Targeting!.Affects;

    private List<BattleUnit> InArea(AreaZone area)
    {
        var affects = AreaAffects(area);
        return _units.Where(u => IsAffected(area.Caster, u, affects) && area.Cells.Contains(u.Cell)).ToList();
    }

    private void StrikeWithArea(AreaZone area, BattleUnit target)
    {
        // Keeps the bonus the cast had; pulses are not hits of an action.
        _action = new GaugeAction(area.Caster, countsHits: false) { DamageBonusBp = area.DamageBonusBp, Direct = false };
        var context = new EffectContext(this, area.Caster, target, area.Skill, area.Cells);
        var origin = _origin;
        _origin = "area";
        foreach (var effect in area.Effect.Effects)
        {
            if (target.Hp <= 0 || context.Missed)
            {
                break;
            }

            _effects.Find(effect)?.Apply(context, effect);
        }

        _origin = origin;
        _action = null;
    }

    // ---- Triggers ----

    internal void AddTrigger(BattleUnit caster, BattleUnit holder, EquippedSkill skill, TriggerEffect effect)
    {
        if (!_config.Events.Has(effect.On))
        {
            Debug($"t={_now} {skill.Def.Id}: unknown trigger '{effect.On}', no effect");
        }

        holder.Triggers.RemoveAll(t => t.Effect == effect && t.Caster == caster);
        var expiresAt = effect.DurationMs is { } ms ? _now + ms : ActiveModifier.Never;
        var filter = effect.Filter is { } written ? _config.Tags.Compile(written) : TagFilter.Everything;
        holder.Triggers.Add(new ActiveTrigger(effect, caster, skill, expiresAt) { Filter = filter });
    }

    // A struck hit has told of its damage already; any other damage is told of here.
    private void AfterDamage(BattleUnit source, BattleUnit target, Dealt dealt, bool killed, bool struck = false)
    {
        if (!struck)
        {
            RaiseDamage(source, target, dealt, false);
        }

        for (var i = 0; i < dealt.BrokenShields; i++)
        {
            Raise(source, target, OnShieldBreak, dealt.Tags);
        }

        if (killed)
        {
            Raise(source, target, OnKill, dealt.Tags);
        }
    }

    // ---- Expiry (tick step 1) ----

    private void ExpireStatusesAndModifiers(BattleUnit unit)
    {
        for (var i = 0; i < unit.Statuses.Count; i++)
        {
            var status = unit.Statuses[i];
            if (status.ExpiresAt <= _now)
            {
                unit.Statuses.RemoveAt(i--);
                StatusEnded(unit, status.Status);
            }
        }

        for (var i = 0; i < unit.Modifiers.Count; i++)
        {
            var modifier = unit.Modifiers[i];
            if (modifier.ExpiresAt <= _now)
            {
                unit.Modifiers.RemoveAt(i--);
                _events.Add(new ModifierExpireEvent(_now, unit.Id, modifier.SourceId, modifier.Stat));
            }
        }

        unit.Triggers.RemoveAll(t => t.ExpiresAt <= _now);
    }

    /// <summary>Whether something this caster did with this skill is still in effect.</summary>
    internal static bool StillActive(IReadOnlyList<BattleUnit> units, BattleUnit caster, string skillId) =>
        units.Any(u => u.Alive
            && (u.Shields.Any(s => s.CasterId == caster.Id && s.SourceId == skillId)
                || u.Statuses.Any(s => s.CasterId == caster.Id && s.SourceId == skillId)
                || (u.Side == caster.Side && u.Modifiers.Any(m => m.CasterId == caster.Id && m.SourceId == skillId))
                || (u.Side == caster.Side && u.OverTimes.Any(o => o.Source == caster && o.SourceId == skillId))
                || u.Triggers.Any(t => t.Caster == caster && t.Skill.Def.Id == skillId)));
}
