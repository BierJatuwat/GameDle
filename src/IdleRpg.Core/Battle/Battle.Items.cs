using System;
using System.Collections.Generic;
using System.Linq;

namespace IdleRpg.Core;

/// <summary>
/// What worn items need of a fight (task 31): modifiers for some tags or some moments, skills cast by a
/// trigger, the next action made stronger, extra copies, and the two burn rules. Nothing here rolls a die
/// or changes a fight where no unit has any of it.
/// </summary>
internal sealed partial class Battle
{
    // The skill an item is casting, which no unit has equipped.
    private EquippedSkill? _casting;

    // One pulse of one area, so that a trigger rolls once for all it strikes.
    private object? _areaPulse;

    // Who the extra copies of a skill may not strike again. Only asked, never walked.
    private HashSet<BattleUnit>? _struckByCopies;

    private void AddConditional(BattleUnit unit, string sourceId, ModifierEffect modifier, int value)
    {
        var baseStat = modifier.Stat.StartsWith(Stat.Flat, StringComparison.Ordinal) ? Stat.Flat : modifier.Stat;
        if (!Stat.IsKnown(baseStat))
        {
            Debug($"t={_now} {sourceId}: unknown stat '{modifier.Stat}', no effect");
            return;
        }

        var filter = modifier.Filter is { } written ? _config.Tags.Compile(written) : (TagFilter?)null;
        unit.Holds ??= when => _conditions.CasterAllows(unit, when, _units);
        unit.Conditional.Add(new ConditionalModifier(modifier.Stat, value, filter, modifier.While, sourceId));
        _events.Add(new ModifierApplyEvent(_now, unit.Id, unit.Id, sourceId, modifier.Stat, value, 0));
    }

    internal int FilteredHealBp(BattleUnit unit, string sourceId) => unit.Conditional.Count == 0
        ? 0
        : unit.Filtered(Stat.HealPower, EffectTags(unit, sourceId, _origin ?? "skill"));

    // ---- Skills cast by items ----

    /// <summary>False when there was nobody to cast it at.</summary>
    private bool CastFromItem(BattleUnit holder, BattleUnit other, CastSkillEffect cast, string itemSource)
    {
        // Named for the item and the skill, so the log says where it came from.
        var def = cast.Skill with { Id = itemSource + "/" + cast.Skill.Id };
        var skill = new EquippedSkill(def, cast.Level);
        var casting = _casting;
        var action = _action;
        _casting = skill;
        var aim = ItemAim(holder, other, skill);
        if (aim is not null)
        {
            WentOut(holder, def.Id, aim, AutoCastReason.Item);
            _action = new GaugeAction(holder, countsHits: false) { Direct = false };
            var first = aim.Primary ?? (aim.Targets.Count > 0 ? aim.Targets[0] : holder);
            var perCast = new EffectContext(this, holder, first, skill, aim.Cells);
            var perTarget = new List<(EffectDef Effect, IEffectHandler Handler)>();
            foreach (var effect in def.Effects)
            {
                var handler = _effects.Find(effect);
                if (handler is null)
                {
                    Debug($"t={_now} {def.Id}: no handler for {effect.GetType().Name}, skipped");
                }
                else if (handler.PerCast(effect))
                {
                    handler.Apply(perCast, effect);
                }
                else
                {
                    perTarget.Add((effect, handler));
                }
            }

            var scale = def.Copies?.DamageScaleBp ?? Bp.One;
            ApplyTo(holder, skill, aim.Targets, aim.Cells, perTarget, scale);
            if (def.Copies is { } copies)
            {
                ExtraCopies(holder, skill, copies, aim, perTarget, () => ItemAim(holder, other, skill));
            }

            var self = new EffectContext(this, holder, holder, skill, aim.Cells);
            foreach (var effect in def.SelfEffects)
            {
                _effects.Find(effect)?.Apply(self, effect);
            }
        }

        _action = action;
        _casting = casting;
        return aim is not null;
    }

    // For the log alone. It is no cast: nothing listens to it and nothing counts it.
    private void WentOut(BattleUnit unit, string sourceId, CastAim aim, AutoCastReason reason) =>
        _events.Add(new AutoCastEvent(
            _now, unit.Id, sourceId, aim.Primary?.Id ?? 0, aim.Facing, aim.Cells, reason));

    // An attack starts from whom it was set off against, carrying on away from the holder, even from the
    // cell of one just killed; set off by no enemy, it takes the nearest one the skill reaches. Help starts
    // from the holder.
    private CastAim? ItemAim(BattleUnit holder, BattleUnit other, EquippedSkill skill)
    {
        var targeting = skill.Def.Targeting
            ?? throw new ArgumentException($"Active skill '{skill.Def.Id}' has no targeting.");
        if (targeting.Affects != Affects.Enemies)
        {
            return Aim(holder, skill, checkConditions: false);
        }

        // A skill around the caster has no range of its own, yet reaches the cells beside it.
        var reach = Math.Max(1, targeting.Range);
        var target = other.Side != holder.Side ? other
            : Enemies(holder)
                .Where(e => !Excluded(e) && !e.HasStatus(StatusId.Stealth) && e.Cell.DistanceTo(holder.Cell) <= reach)
                .OrderBy(e => e.Cell.DistanceTo(holder.Cell)).ThenBy(e => e.Id).FirstOrDefault();
        if (target is null)
        {
            return null;
        }

        var shape = targeting.Shape;
        var facing = holder.Cell.DirectionTo(target.Cell);
        var enemies = _units.Where(u => IsAffected(holder, u, Affects.Enemies) && !Excluded(u)).ToList();
        IEnumerable<HexCell> cells = shape.Type switch
        {
            ShapeType.Cone => HexShapes.Cone(_board, target.Cell, facing, shape.Depth),
            ShapeType.Line => HexShapes.Line(_board, target.Cell, facing, shape.Length),
            ShapeType.Circle => HexShapes.Circle(_board, target.Cell, shape.Radius),
            ShapeType.Wall => HexShapes.Wall(_board, target.Cell, shape.Width),
            ShapeType.Chain => HexShapes.Chain(
                _board, target.Cell, enemies.Select(u => u.Cell).ToList(), shape.Count, _config.ChainHopRange),
            _ => Array.Empty<HexCell>(),
        };
        var all = new[] { target.Cell }.Concat(cells).Distinct().ToArray();
        var targets = enemies.Where(u => all.Contains(u.Cell)).ToArray();
        var primary = target.Alive && !Excluded(target) ? target : null;
        return new CastAim(primary, targets, all, facing);
    }

    private bool Excluded(BattleUnit unit) => _struckByCopies is not null && _struckByCopies.Contains(unit);

    private void ApplyTo(
        BattleUnit caster, EquippedSkill skill, IReadOnlyList<BattleUnit> targets, IReadOnlyList<HexCell> cells,
        List<(EffectDef Effect, IEffectHandler Handler)> perTarget, int scaleBp)
    {
        for (var index = 0; index < targets.Count; index++)
        {
            var target = targets[index];
            var context = new EffectContext(this, caster, target, skill, cells)
            {
                TargetIndex = index,
                TargetCount = targets.Count,
                ScaleBp = scaleBp,
            };
            foreach (var (effect, handler) in perTarget)
            {
                if (target.Hp <= 0 || context.Missed)
                {
                    break;
                }

                handler.Apply(context, effect);
            }
        }
    }

    // The copies after the first. Unless they may repeat, one unit takes only one of them.
    private void ExtraCopies(
        BattleUnit caster, EquippedSkill skill, CopiesDef copies, CastAim first,
        List<(EffectDef Effect, IEffectHandler Handler)> perTarget, Func<CastAim?> aimAgain)
    {
        var struck = new HashSet<BattleUnit>(first.Targets);
        for (var copy = 1; copy < copies.Count; copy++)
        {
            _struckByCopies = copies.RepeatTargets ? null : struck;
            var aim = aimAgain();
            _struckByCopies = null;
            var targets = aim?.Targets.Where(t => t.Alive && (copies.RepeatTargets || !struck.Contains(t))).ToArray();
            if (targets is null || targets.Length == 0)
            {
                return;
            }

            WentOut(caster, skill.Def.Id, aim!, AutoCastReason.Copy);
            ApplyTo(caster, skill, targets, aim!.Cells, perTarget, copies.DamageScaleBp);
            struck.UnionWith(targets);
        }
    }

    // ---- The next action ----

    private NextActionEffect? TakeNext(BattleUnit unit, string sourceId, string source)
    {
        if (unit.Pending.Count == 0)
        {
            return null;
        }

        var tags = EffectTags(unit, sourceId, source);
        for (var i = 0; i < unit.Pending.Count; i++)
        {
            var next = unit.Pending[i];
            if (next.Filter is null || _config.Tags.Compile(next.Filter).Matches(tags))
            {
                unit.Pending.RemoveAt(i);
                return next;
            }
        }

        return null;
    }

    // ---- Burns ----

    // Damage still to come from every burn on the target lands at once.
    private void Detonate(BattleUnit unit, BattleUnit target)
    {
        var any = false;
        var told = false;
        foreach (var burn in target.OverTimes.Where(o => o.Status == StatusId.Burn && !o.Endless).ToArray())
        {
            if (!target.Alive || !target.OverTimes.Remove(burn))
            {
                break;
            }

            any = true;
            var remaining = burn.Total - (burn.Total / burn.Beats * burn.Done);
            if (remaining > 0)
            {
                if (!told)
                {
                    told = true;
                    var facing = unit == target ? unit.Facing : unit.Cell.DirectionTo(target.Cell);
                    WentOut(
                        unit, unit.DetonateSource!, new CastAim(target, new[] { target }, new[] { target.Cell }, facing),
                        AutoCastReason.Item);
                }

                DamageOverTime(burn, target, remaining, unit.DetonateSource);
            }
        }

        if (any && target.Alive)
        {
            StatusEnded(target, StatusId.Burn);
        }
    }

    // ---- Statuses an item changes ----

    private TagSet StatusTags(BattleUnit caster, string sourceId, StatusId status)
    {
        var name = status.ToString();
        return EffectTags(caster, sourceId, _origin ?? "skill")
            .Union(_config.Tags.With("status", char.ToLowerInvariant(name[0]) + name.Substring(1)));
    }

    // How much longer or shorter the caster's statuses on others last.
    private int StatusDurationBp(BattleUnit caster, BattleUnit target, string sourceId, StatusId status)
    {
        if (caster.Side == target.Side)
        {
            return 0;
        }

        var bp = caster.Sum(Stat.StatusDuration);
        return caster.Conditional.Count == 0
            ? bp
            : bp + caster.Filtered(Stat.StatusDuration, StatusTags(caster, sourceId, status));
    }
}

/// <summary>The holder keeps this many of its own burns on one target.</summary>
internal sealed class BurnStacksHandler : IEffectHandler
{
    public bool PerCast(EffectDef effect) => true;

    public bool CanUse(EffectContext context, EffectDef effect) => true;

    public void Apply(EffectContext context, EffectDef effect) =>
        context.SetBurnStacks(context.Param((CustomEffect)effect, "stacks"));
}

/// <summary>The holder's fire skills set off what is left of the burns on whom they hit.</summary>
internal sealed class DetonateBurnHandler : IEffectHandler
{
    public bool PerCast(EffectDef effect) => true;

    public bool CanUse(EffectContext context, EffectDef effect) => true;

    public void Apply(EffectContext context, EffectDef effect) => context.DetonateBurns();
}
