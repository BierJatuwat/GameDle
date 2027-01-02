using System;
using System.Collections.Generic;
using System.Linq;

namespace IdleRpg.Core;

/// <summary>Cooldowns, aiming, casting and what effects do to units.</summary>
internal sealed partial class Battle
{
    // Tick step 1.
    private void ExpireEffects()
    {
        for (var index = 0; index < _units.Count; index++)
        {
            var unit = _units[index];
            if (!unit.Alive)
            {
                continue;
            }

            if (unit.ExpiresAt <= _now)
            {
                unit.Hp = 0;
                continue;
            }

            if (unit.FrozenUntil <= _now)
            {
                unit.FrozenUntil = 0;
            }

            for (var i = 0; i < unit.Shields.Count; i++)
            {
                if (unit.Shields[i].ExpiresAt <= _now)
                {
                    var source = unit.Shields[i].SourceId;
                    var faded = unit.Shields[i];
                    unit.Shields.RemoveAt(i--);
                    _events.Add(new ShieldBreakEvent(_now, unit.Id, source, true, ShieldOf(unit)));
                    FadedShield(unit, faded);
                }
            }

            ExpireStatusesAndModifiers(unit);
        }
    }

    // Tick step 2.
    private void ApplyPeriodicEffects()
    {
        if (_now == 0 || _now % _config.OverTimeIntervalMs != 0)
        {
            return;
        }

        TickOverTimes();
        DrainSleepers();
        RegenerateWounded();
    }

    // Tick step 3.
    private void ResolveCasts()
    {
        foreach (var unit in _units)
        {
            if (!unit.Alive || unit.FrozenUntil > 0 || unit.Casting is not { } cast || cast.ResolveAt > _now)
            {
                continue;
            }

            unit.Casting = null;
            var aim = Reaim(unit, cast);
            if (aim is null)
            {
                _events.Add(new CastInterruptedEvent(_now, unit.Id, cast.Skill.Def.Id, CastInterruptReason.NoTarget));
                continue;
            }

            Release(unit, cast.Skill, aim);
        }
    }

    internal void CancelCast(BattleUnit unit, CastInterruptReason reason)
    {
        if (unit.Casting is not { } cast)
        {
            return;
        }

        unit.Casting = null;

        // An interrupted cooldown keeps part of its remaining time.
        var remaining = unit.SkillReadyAt[cast.SkillIndex] - _now;
        unit.SkillReadyAt[cast.SkillIndex] = _now + (int)Bp.Mul(Math.Max(0, remaining), _config.InterruptedCooldownBp);
        _events.Add(new CastInterruptedEvent(_now, unit.Id, cast.Skill.Def.Id, reason));
    }

    internal void Debug(string message) => _input.DebugLog?.Invoke(message);

    private bool TryUseSkill(BattleUnit unit)
    {
        if (TryEscapeFirst(unit))
        {
            return true;
        }

        for (var i = 0; i < unit.Spec.Skills.Count; i++)
        {
            var skill = unit.Spec.Skills[i];
            if (skill.Def.Kind != SkillKind.Active)
            {
                continue;
            }

            if (unit.SkillReadyAt[i] > _now)
            {
                unit.Blocked[i, 0]++;
                continue;
            }

            // An awake can cast a defense ahead of a big hit, whatever its usual condition says.
            var urgent = skill.Def.Trait(SkillTrait.CastBeforeBigHit) is not null && Threatened(unit);
            var aim = urgent ? Aim(unit, skill, checkConditions: false)
                : _conditions.CasterAllows(unit, skill, _units) ? Aim(unit, skill, checkConditions: true)
                : null;
            if (aim is null)
            {
                unit.Blocked[i, 1]++;
                continue;
            }

            StartCast(unit, i, skill, aim);
            return true;
        }

        return false;
    }

    private void StartCast(BattleUnit unit, int index, EquippedSkill skill, CastAim aim)
    {
        var def = skill.Def;
        unit.SkillReadyAt[index] = _now + Hastened(unit, def.CooldownAt(skill.Level));

        // Encore: the roll is made only by those who have it, so other fights keep their sequence.
        var encore = unit.Sum(Stat.Encore);
        if (encore > 0 && _rng.Roll(encore))
        {
            unit.SkillReadyAt[index] = _now;
        }

        unit.Facing = aim.Facing;

        var castMs = def.CastTimeMs > 0 ? def.CastTimeMs
            : def.IsBig && unit.Side == Side.Player ? _config.BigCastTimeMs : 0;
        if (castMs == 0)
        {
            Release(unit, skill, aim);
            return;
        }

        unit.Casting = new PendingCast(index, skill, aim, _now + castMs);
        _events.Add(new CastStartEvent(
            _now, unit.Id, def.Id, castMs, aim.Primary?.Id ?? 0, aim.Facing, aim.Cells));
    }

    /// <summary>The aim at the moment the cast goes off, or null if nothing is left to hit.</summary>
    private CastAim? Reaim(BattleUnit unit, PendingCast cast)
    {
        // A locked area stays where it was drawn and hits whoever is in it now, maybe no one.
        var targeting = cast.Skill.Def.Targeting!;
        if (targeting.LockCellAtCastStart)
        {
            var inside = _units.Where(u => IsAffected(unit, u, targeting.Affects) && cast.Aim.Cells.Contains(u.Cell));
            return cast.Aim with { Targets = inside.ToArray() };
        }

        // A chosen unit stays the target while it lives; areas are aimed again.
        var primary = cast.Aim.Primary;
        if (primary is null)
        {
            return Aim(unit, cast.Skill, checkConditions: false);
        }

        var hidden = primary.Side != unit.Side && primary.HasStatus(StatusId.Stealth);
        if (!primary.Alive || hidden || cast.Skill.Def.Targeting!.Shape.Type == ShapeType.Chain)
        {
            return Aim(unit, cast.Skill, checkConditions: false, preferred: primary);
        }

        // The target may have moved during the cast.
        var facing = primary == unit ? unit.Facing : unit.Cell.DirectionTo(primary.Cell);
        return cast.Aim with { Cells = new[] { primary.Cell }, Facing = facing };
    }

    private static bool DealsDamage(SkillDef skill) =>
        skill.Effects.Any(x => x is DamageEffect or OverTimeEffect { Kind: OverTimeKind.Damage } or AreaEffect);

    private void Release(BattleUnit unit, EquippedSkill skill, CastAim aim)
    {
        unit.Facing = aim.Facing;
        unit.BusyUntil = _now + _config.ActionLockMs;
        RecordSkill(unit, skill.Def);
        // Taken before the cast is heard, so a skill cannot spend what it sets up.
        var next = TakeNext(unit, skill.Def.Id, "skill");
        if (next is { NoCooldown: true })
        {
            unit.SkillReadyAt[IndexOfSkill(unit, skill)] = _now;
        }
        _events.Add(new CastEvent(
            _now, unit.Id, skill.Def.Id, aim.Primary?.Id ?? 0, aim.Facing, aim.Cells)
        {
            Tags = EffectTags(unit, skill.Def.Id, "skill"),
        });
        if (Listening(unit, aim.Primary ?? unit))
        {
            Raise(unit, aim.Primary, OnCast, EffectTags(unit, skill.Def.Id, "skill"));
        }

        var fromStealth = unit.HasStatus(StatusId.Stealth);
        if (DealsDamage(skill.Def))
        {
            RemoveStatus(unit, StatusId.Stealth);
        }

        if (skill.Def.Trait(SkillTrait.SpreadHits) is not null)
        {
            var everyone = _units.Where(u => IsAffected(unit, u, skill.Def.Targeting!.Affects)
                && !u.HasStatus(StatusId.Stealth)
                && u.Cell.DistanceTo(unit.Cell) <= skill.Def.Targeting!.Range).ToArray();
            if (everyone.Length > 0)
            {
                aim = aim with { Targets = everyone };
            }
        }

        var action = new GaugeAction(unit) { CritBonusBp = unit.NextSkillCritBp, FromStealth = fromStealth };
        unit.NextSkillCritBp = 0;
        if (next is not null)
        {
            action.DamageBonusBp += next.DamageScaleBp - Bp.One;
        }

        if (skill.Def.Tags.Contains("spell") && unit.NextSpellBp > 0)
        {
            action.DamageBonusBp += unit.NextSpellBp;
            unit.NextSpellBp = 0;
        }

        // A spell that deals damage takes the surge of a broken shield, once, while it lasts.
        if (skill.Def.Tags.Contains("spell") && unit.SurgeUntil >= _now && unit.SurgeBp > 0
            && DealsDamage(skill.Def))
        {
            action.DamageBonusBp += unit.SurgeBp;
            unit.SurgeBp = 0;
        }

        PayHpForDamage(unit, skill.Def, action);
        _action = action;
        var spent = SpendOnSpell(
            unit, skill.Def, aim.Primary ?? (aim.Targets.Count > 0 ? aim.Targets[0] : null));

        // A wider area is measured from where the skill was aimed, before its own move.
        var trait = TraitFor(unit, skill.Def);
        var areaExtra = AreaExtra(unit, skill.Def, aim);
        if (trait?.Kind == WeaponTraitKind.FollowUp)
        {
            unit.FollowUpBp = trait.Bp;
        }

        if (skill.Def.Mobility is not null)
        {
            aim = PerformMobility(unit, skill, aim);
        }

        var perCast = new EffectContext(
            this, unit, aim.Primary ?? (aim.Targets.Count > 0 ? aim.Targets[0] : unit), skill, aim.Cells);
        var perTarget = new List<(EffectDef Effect, IEffectHandler Handler)>();
        foreach (var effect in skill.Def.Effects)
        {
            var handler = _effects.Find(effect);
            if (handler is null)
            {
                Debug($"t={_now} {skill.Def.Id}: no handler for {effect.GetType().Name}, skipped");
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

        var targets = aim.Targets;
        var twin = action.TwinBp > 0 && targets.Count == 1 ? TwinTarget(unit, skill, targets[0]) : null;
        if (twin is not null)
        {
            targets = new[] { targets[0], twin };
        }

        targets = WithExtraTargets(unit, skill, aim.Primary, targets);

        // "The first one hit" of a line is the nearest.
        var lead = skill.Def.Trait(SkillTrait.FirstHitBonus) is null
            ? null
            : targets.OrderBy(t => t.Cell.DistanceTo(unit.Cell)).ThenBy(t => t.Id).FirstOrDefault();
        var struck = 0;

        // A repeated action may strike the same unit again; a skill's own copies may not unless it says.
        var copies = next is { Copies: > 1 }
            ? new CopiesDef(
                next.Copies + (skill.Def.Copies?.Count ?? 1) - 1, skill.Def.Copies?.DamageScaleBp ?? Bp.One, true)
            : skill.Def.Copies;
        var copyBp = copies?.DamageScaleBp ?? Bp.One;

        // Targets in id order; all of one target's effects before the next target.
        // A jump that was stopped on the way loses the rest of the cast.
        for (var index = 0; index < targets.Count && !action.Intercepted; index++)
        {
            var target = targets[index];
            var context = new EffectContext(this, unit, target, skill, aim.Cells)
            {
                TargetIndex = target == twin ? 0 : index,
                TargetCount = twin is null ? targets.Count : 1,
                ScaleBp = (int)Bp.Mul(target == twin ? action.TwinBp : Bp.One, copyBp),
                BonusBp = BonusAgainst(skill.Def, target, lead),
            };
            foreach (var (effect, handler) in perTarget)
            {
                if (target.Hp <= 0 || context.Missed)
                {
                    break;
                }

                handler.Apply(context, effect);
            }

            struck += context.Struck ? 1 : 0;

            if (!context.Missed && skill.Def.Trait(SkillTrait.InterruptsBig) is not null
                && target.Casting?.Skill.Def.IsBig == true)
            {
                CancelCast(target, CastInterruptReason.Interrupted);
            }
        }

        if (trait?.Kind is WeaponTraitKind.Sweep or WeaponTraitKind.Pierce && !action.Intercepted)
        {
            var primary = aim.Primary ?? (targets.Count > 0 ? targets[0] : null);
            var extra = areaExtra
                ?? (skill.Def.Targeting!.Shape.Type == ShapeType.Single && primary is { } one && one.Side != unit.Side
                    ? TargetExtra(unit, one, trait)
                    : Array.Empty<HexCell>());
            WeaponReach(unit, skill, trait, extra, targets, action);
        }

        if (copies is not null && skill.Def.Mobility is null && !action.Intercepted)
        {
            ExtraCopies(
                unit, skill, copies, aim with { Targets = targets }, perTarget,
                () => Aim(unit, skill, checkConditions: false));
        }

        var self = new EffectContext(this, unit, unit, skill, aim.Cells);
        foreach (var effect in skill.Def.SelfEffects)
        {
            _effects.Find(effect)?.Apply(self, effect);
        }

        if (skill.Def.Trait(SkillTrait.Cleanse) is { } cleanse)
        {
            Cleanse(unit, cleanse.Value);
        }

        if (skill.Def.Trait(SkillTrait.CooldownCutOnHits) is { } quicker && struck >= quicker.Count)
        {
            CutCooldown(unit, skill.Def.Id, quicker.Value);
        }

        if (skill.Def.Trait(SkillTrait.ResetCooldownOnKill) is not null
            && targets.Any(t => t.Side != unit.Side && t.Hp <= 0))
        {
            ResetCooldown(unit, skill.Def.Id);
        }

        Echo(unit, skill);
        ShareBuff(unit, skill, perTarget);
        DashOnKill(unit, skill, targets);
        AfterRogueSkill(unit, skill, action, targets, perTarget, aim);
        QueueRaised(unit, skill, targets);

        if (!spent)
        {
            CountSpell(unit, skill.Def);
        }

        CountHits(unit, action, aim.Primary);
        ResolveSneak(unit, action);
        _action = null;
        if (skill.Def.Mobility is not null)
        {
            AfterMobility(unit, IndexOfSkill(unit, skill), skill, aim, targets);
        }

        AfterSkill(unit, skill.Def);
    }

    // The nearest to the one aimed at, lower id first, passing over those who already have what
    // the skill would give.
    private IReadOnlyList<BattleUnit> WithExtraTargets(
        BattleUnit caster, EquippedSkill skill, BattleUnit? primary, IReadOnlyList<BattleUnit> targets)
    {
        if (primary is null || skill.Def.Trait(SkillTrait.ExtraTargets) is not { } extra)
        {
            return targets;
        }

        var targeting = skill.Def.Targeting!;
        var statuses = skill.Def.Effects.OfType<StatusEffect>().Select(e => e.Status).ToList();
        var near = _units
            .Where(u => IsAffected(caster, u, targeting.Affects) && !targets.Contains(u)
                && (targeting.RequiresTag is not { } tag || u.Spec.Tags.Contains(tag))
                && (u.Side == caster.Side || !u.HasStatus(StatusId.Stealth))
                && !statuses.Any(u.HasStatus)
                && u.Cell.DistanceTo(primary.Cell) <= extra.Radius)
            .OrderBy(u => u.Cell.DistanceTo(primary.Cell))
            .ThenBy(u => u.Id)
            .ToList();
        if (targeting.Affects == Affects.Allies && ChoosesAllies(caster) && PurposeOf(skill.Def) is { } purpose)
        {
            near = Ranked(caster, purpose, skill.Def.Id, near);
        }

        return targets.Concat(near.Take(extra.Value)).ToList();
    }

    private static int BonusAgainst(SkillDef skill, BattleUnit target, BattleUnit? lead)
    {
        var bonus = target == lead ? skill.Trait(SkillTrait.FirstHitBonus)!.Value : 0;
        if (skill.Trait(SkillTrait.BonusVsStatused) is { } marked
            && (target.Statuses.Count > 0 || target.OverTimes.Any(o => o.Status is not null)))
        {
            bonus += marked.Value;
        }

        return bonus;
    }

    private static int IndexOfSkill(BattleUnit unit, EquippedSkill skill)
    {
        for (var i = 0; i < unit.Spec.Skills.Count; i++)
        {
            if (unit.Spec.Skills[i] == skill)
            {
                return i;
            }
        }

        return 0;
    }

    private bool IsAffected(BattleUnit caster, BattleUnit unit, Affects affects)
    {
        if (!unit.Alive)
        {
            return false;
        }

        switch (affects)
        {
            case Affects.Enemies:
                return unit.Side != caster.Side;
            case Affects.Allies:
                return unit.Side == caster.Side;
            case Affects.Owner:
                return unit == caster.Owner;
            case Affects.Summons:
                return unit.Side == caster.Side && unit.Spec.Tags.Contains(UnitTag.Summon);
            default:
                return unit == caster;
        }
    }

    /// <summary>Picks targets for a skill, or null when it cannot (or should not) be used.</summary>
    private CastAim? Aim(BattleUnit caster, EquippedSkill skill, bool checkConditions, BattleUnit? preferred = null)
    {
        var targeting = skill.Def.Targeting
            ?? throw new ArgumentException($"Active skill '{skill.Def.Id}' has no targeting.");
        if (skill.Def.Mobility is not null)
        {
            return MobilityAim(caster, skill, checkConditions);
        }

        // With nobody near enough there is nothing to choose, so no list is built and no area drawn.
        if (targeting.Affects != Affects.Self && Reach(skill.Def, preferred) is { } reach
            && !AnyoneWithin(caster, targeting.Affects, reach + AimBonus(caster, skill.Def)))
        {
            return null;
        }

        var candidates = _units
            .Where(u => IsAffected(caster, u, targeting.Affects) && !Excluded(u)
                && (targeting.RequiresTag is not { } tag || u.Spec.Tags.Contains(tag)))
            .ToList();
        if (candidates.Count == 0)
        {
            return null;
        }

        var shape = targeting.Shape;
        var currentCell = (preferred ?? caster.Target) is { Alive: true } current ? current.Cell : (HexCell?)null;
        var cellsOf = candidates.Select(u => u.Cell).ToList();
        CastAim? aim;

        if (targeting.Affects == Affects.Self)
        {
            aim = new CastAim(caster, new[] { caster }, new[] { caster.Cell }, caster.Facing);
        }
        else if (shape.Type == ShapeType.Cone || shape.Type == ShapeType.Line)
        {
            var area = AreaAim.BestDirection(
                d => shape.Type == ShapeType.Cone
                    ? HexShapes.Cone(_board, caster.Cell, d, shape.Depth)
                    : HexShapes.Line(_board, caster.Cell, d, shape.Length),
                cellsOf, currentCell);
            aim = AreaCast(area.Cells, candidates, area.Choice);
        }
        else if (shape.Type == ShapeType.Circle && skill.Def.Trait(SkillTrait.Centers) is { } several)
        {
            aim = SeveralCircles(caster, targeting, candidates, several.Value);
        }
        else if (shape.Type == ShapeType.Circle || shape.Type == ShapeType.Wall)
        {
            // A locked area is drawn on the current target's cell, not wherever it would hit most.
            if (targeting.LockCellAtCastStart && currentCell is null)
            {
                return null;
            }

            var centers = CentersInRange(
                caster.Cell, targeting.Range + AimBonus(caster, skill.Def),
                targeting.LockCellAtCastStart ? currentCell : null);
            if (centers.Count == 0)
            {
                return null;
            }

            var area = AreaAim.BestCenter(
                centers,
                c => shape.Type == ShapeType.Circle
                    ? HexShapes.Circle(_board, c, shape.Radius)
                    : HexShapes.Wall(_board, c, shape.Width),
                cellsOf, currentCell)!;
            var facing = area.Choice == caster.Cell ? caster.Facing : caster.Cell.DirectionTo(area.Choice);
            aim = AreaCast(area.Cells, candidates, facing);
        }
        else
        {
            aim = UnitCast(caster, skill, candidates, checkConditions, preferred);
        }

        if (aim is null || aim.Targets.Count == 0)
        {
            return null;
        }

        if (checkConditions)
        {
            var area = aim.Primary is null || shape.Type == ShapeType.Chain;
            if (!aim.Targets.Any(t => _conditions.Qualifies(skill, t, _now))
                || ((area || skill.Conditions is not null) && !_conditions.EnoughHits(
                    skill, aim.Targets.Count,
                    _units.Count(u => u.Alive && u.Side != caster.Side), EnemiesToCome)))
            {
                return null;
            }

            foreach (var effect in skill.Def.Effects)
            {
                if (_effects.Find(effect) is { } handler
                    && !handler.CanUse(
                        new EffectContext(this, caster, aim.Primary ?? aim.Targets[0], skill, aim.Cells), effect))
                {
                    return null;
                }
            }
        }

        return aim;
    }

    // By (row, col); with only one given, that cell alone if it is in range.
    private IReadOnlyList<HexCell> CentersInRange(HexCell from, int range, HexCell? only)
    {
        var inRange = _board.Within(from, range);
        if (only is not { } wanted)
        {
            return inRange;
        }

        return inRange.Contains(wanted) ? new[] { wanted } : Array.Empty<HexCell>();
    }

    // How far from the caster the skill can touch anyone, or null when that is not settled by distance.
    private static int? Reach(SkillDef def, BattleUnit? preferred)
    {
        var targeting = def.Targeting!;
        var shape = targeting.Shape;
        switch (shape.Type)
        {
            case ShapeType.Cone:
                return shape.Depth;
            case ShapeType.Line:
                return shape.Length;
            case ShapeType.Circle when def.Trait(SkillTrait.Centers) is null:
                return targeting.Range + shape.Radius;
            case ShapeType.Wall:
                return targeting.Range + shape.Width;
            // One chosen unit, unless the skill picks it from anywhere on the board.
            case ShapeType.Single:
            case ShapeType.Chain:
                return preferred is null && def.Trait(SkillTrait.TargetsFarthest) is null && !JumpsToRearmost(def)
                    ? targeting.Range
                    : (int?)null;
            default:
                return null;
        }
    }

    private bool AnyoneWithin(BattleUnit caster, Affects affects, int reach)
    {
        for (var i = 0; i < _units.Count; i++)
        {
            var unit = _units[i];
            if (unit.Cell.DistanceTo(caster.Cell) <= reach && IsAffected(caster, unit, affects))
            {
                return true;
            }
        }

        return false;
    }

    private static bool JumpsToRearmost(SkillDef def)
    {
        foreach (var effect in def.Effects)
        {
            if (effect is DisplaceEffect { Mode: DisplaceMode.JumpToRearmost })
            {
                return true;
            }
        }

        return false;
    }

    private static CastAim AreaCast(IReadOnlyList<HexCell> cells, List<BattleUnit> candidates, int facing) =>
        new CastAim(null, candidates.Where(u => cells.Contains(u.Cell)).ToArray(), cells, facing);

    private CastAim? UnitCast(
        BattleUnit caster, EquippedSkill skill, List<BattleUnit> candidates,
        bool checkConditions, BattleUnit? preferred)
    {
        var targeting = skill.Def.Targeting!;
        if (targeting.Affects == Affects.Enemies)
        {
            // Choosing one enemy: a taunter must be chosen, and hidden units cannot be.
            var taunter = Taunter(caster);
            candidates = taunter is null
                ? candidates.Where(u => !u.HasStatus(StatusId.Stealth)).ToList()
                : candidates.Where(u => u == taunter).ToList();
        }

        if (skill.Def.Trait(SkillTrait.TargetsFarthest) is not null)
        {
            preferred = candidates.OrderByDescending(u => u.Cell.DistanceTo(caster.Cell))
                .ThenBy(u => u.Hp).ThenBy(u => u.Id).FirstOrDefault();
        }

        // An ambush goes for whoever stands furthest back, not for whoever the category would pick.
        if (JumpsToRearmost(skill.Def))
        {
            preferred = candidates.OrderByDescending(Targeting.Rearness)
                .ThenBy(u => u.Hp).ThenBy(u => u.Id).FirstOrDefault();
        }

        // Among friends the player side chooses by what the skill is for.
        var purpose = targeting.Affects == Affects.Allies && ChoosesAllies(caster) ? PurposeOf(skill.Def) : null;
        candidates = WorthHelping(skill, purpose, candidates);
        BattleUnit? best = preferred is { Alive: true } && candidates.Contains(preferred) ? preferred : null;
        if (best is null)
        {
            foreach (var unit in candidates)
            {
                if (unit.Cell.DistanceTo(caster.Cell) <= targeting.Range
                    && (!checkConditions || _conditions.Qualifies(skill, unit, _now))
                    && (best is null || (purpose is { } kind
                        ? CompareAllies(caster, kind, skill.Def.Id, unit, best) < 0
                        : _conditions.Prefer(skill, unit, best))))
                {
                    best = unit;
                }
            }
        }

        if (best is null)
        {
            return null;
        }

        var facing = best == caster ? caster.Facing : caster.Cell.DirectionTo(best.Cell);
        if (targeting.Shape.Type != ShapeType.Chain)
        {
            return new CastAim(best, new[] { best }, new[] { best.Cell }, facing);
        }

        var cells = HexShapes.Chain(
            _board, best.Cell, candidates.Select(u => u.Cell).ToList(),
            targeting.Shape.Count, _config.ChainHopRange);
        var targets = candidates.Where(u => cells.Contains(u.Cell)).ToArray();
        return new CastAim(best, targets, cells, facing);
    }

    internal BattleUnit? NextTargetInRange(BattleUnit caster, EquippedSkill skill) =>
        _units.FirstOrDefault(u => IsAffected(caster, u, skill.Def.Targeting!.Affects)
            && (u.Side == caster.Side || !u.HasStatus(StatusId.Stealth))
            && u.Cell.DistanceTo(caster.Cell) <= skill.Def.Targeting!.Range);

    private bool Threatened(BattleUnit unit) =>
        _units.Any(u => u.Alive && u.Side != unit.Side && u.Casting is { } cast && cast.Skill.Def.IsBig
            && (cast.Aim.Primary == unit || cast.Aim.Cells.Contains(unit.Cell)));

    internal void SplashHeal(BattleUnit caster, BattleUnit centre, string sourceId, int amount)
    {
        foreach (var ally in _units.Where(u =>
            u.Alive && u != centre && u.Side == centre.Side && u.Cell.DistanceTo(centre.Cell) == 1))
        {
            Heal(caster, ally, sourceId, amount);
        }
    }

    /// <summary>A fixed hit from an awake on every enemy of the caster around a cell.</summary>
    private void Explode(BattleUnit caster, HexCell centre, SkillTrait blast, string sourceId)
    {
        foreach (var target in _units
            .Where(u => u.Alive && u.Side != caster.Side && u.Cell.DistanceTo(centre) <= blast.Radius)
            .ToList())
        {
            if (target.Alive)
            {
                _blast = true;
                Strike(caster, target, AtkType.M, blast.Value, sourceId, neverMiss: true);
                _blast = false;
            }
        }
    }

    private void ShieldBroken(BattleUnit holder, ActiveShield shield)
    {
        var caster = _units.First(u => u.Id == shield.CasterId);
        foreach (var trait in shield.Traits)
        {
            if (trait.Name == SkillTrait.NextSpellOnShieldBreak && caster.Alive)
            {
                caster.SurgeBp = trait.Value;
                caster.SurgeUntil = _now + trait.DurationMs;
            }
            else if (trait.Name == SkillTrait.ExplodeOnShieldBreak)
            {
                Explode(caster, holder.Cell, trait, shield.SourceId);
            }
        }
    }

    private static int ShieldOf(BattleUnit unit) => unit.Shields.Sum(s => s.Amount);

    private Dealt ApplyDamage(
        BattleUnit source, BattleUnit target, string sourceId, int amount, bool crit, AtkType type, TagSet tags,
        bool pierce = false, bool redirected = false)
    {
        if (!redirected)
        {
            amount = Rended(source, target, amount);
            amount -= Redirect(source, target, sourceId, amount, crit, type, tags, pierce);
        }

        var remaining = amount;
        var broken = new List<ActiveShield>();
        while (!pierce && remaining > 0 && target.Shields.Count > 0)
        {
            var shield = target.Shields[0];
            var taken = Math.Min(remaining, shield.Amount);
            shield.Amount -= taken;
            remaining -= taken;
            if (shield.Amount == 0)
            {
                broken.Add(shield);
                target.Shields.RemoveAt(0);
            }
        }

        var floor = target.Sum(Stat.Undying) > 0 || SpendDeathWard(target, remaining) ? 1 : 0;
        var lost = Math.Min(remaining, Math.Max(0, target.Hp - floor));
        target.Hp -= lost;
        source.DamageDealt += lost;
        if (source.Side == Side.Player && source != target)
        {
            // What a shield took counts as done.
            source.NoteDamage(_now, lost + amount - remaining);
        }
        target.DamageTaken += lost;
        _events.Add(new DamageEvent(
            _now, source.Id, target.Id, sourceId, amount, amount - remaining, target.Hp, crit, type, ShieldOf(target))
        {
            Tags = Flagged(tags, crit, amount > remaining, redirected),
        });
        CountChannel(source, amount);
        var flagged = Flagged(tags, crit, amount > remaining, redirected);
        foreach (var shield in broken)
        {
            _events.Add(new ShieldBreakEvent(_now, target.Id, shield.SourceId, false, ShieldOf(target)));
        }

        foreach (var shield in broken)
        {
            ShieldBroken(target, shield);
        }

        return new Dealt(broken.Count, lost > 0, amount > remaining, flagged);
    }

    internal void Heal(BattleUnit caster, BattleUnit target, string sourceId, int amount)
    {
        amount = (int)Bp.Mul(amount, Math.Max(0, Bp.One + target.Sum(Stat.HealTaken)));
        var healed = Math.Max(0, Math.Min(amount, target.MaxHp - target.Hp));
        target.Hp += healed;
        _events.Add(new HealEvent(_now, caster.Id, target.Id, sourceId, healed, target.Hp) { Offered = amount, Tags = EffectTags(caster, sourceId, _origin ?? "skill") });
        RaiseEffect(caster, target, OnHealed, sourceId);
        CountChannel(caster, amount);
        var scale = caster.Spec.Skills.FirstOrDefault(s => s.Def.Id == sourceId)?.Def.Trait(SkillTrait.OverhealScale);
        Overheal(caster, target, (int)Bp.Mul(amount - healed, scale?.Value ?? Bp.One));
    }

    /// <summary>The same skill from the same caster replaces its earlier shield.</summary>
    internal void AddShield(
        BattleUnit caster, BattleUnit target, string sourceId, int amount, int durationMs,
        IReadOnlyList<SkillTrait> traits)
    {
        if (target.Sum(Stat.ShieldTaken) is var taken && taken != 0)
        {
            amount = (int)Bp.Mul(amount, Math.Max(0, Bp.One + taken));
        }

        if (amount <= 0)
        {
            return;
        }

        target.Shields.RemoveAll(s => s.CasterId == caster.Id && s.SourceId == sourceId);
        var expiresAt = _now + durationMs;
        var index = target.Shields.FindIndex(s => s.ExpiresAt > expiresAt);
        target.Shields.Insert(
            index < 0 ? target.Shields.Count : index, new ActiveShield(caster.Id, sourceId, amount, expiresAt) { Traits = traits });
        _events.Add(new ShieldGainEvent(
            _now, caster.Id, target.Id, sourceId, amount, durationMs, ShieldOf(target))
        {
            Tags = EffectTags(caster, sourceId, _origin ?? "skill"),
        });
        RaiseEffect(caster, target, OnShielded, sourceId);
    }

    /// <summary>Moves the target one cell at a time away from (or toward) the caster.</summary>
    internal void Push(BattleUnit caster, BattleUnit target, int distance, bool pull)
    {
        if (target.IsBoss || target == caster)
        {
            return;
        }

        var direction = caster.Cell.DirectionTo(target.Cell);
        if (pull)
        {
            direction = HexCell.WrapDirection(direction + HexCell.DirectionCount / 2);
        }

        for (var i = 0; i < distance; i++)
        {
            var from = target.Cell;
            var to = from.Neighbor(direction);
            if (!_board.IsFree(to))
            {
                return;
            }

            Relocate(target, to);
            _events.Add(new MoveEvent(_now, target.Id, from, to, 0, target.Facing));
        }
    }

    /// <summary>
    /// The wanted cell is directly behind the target (JumpBehind) or any neighbor of the farthest
    /// enemy (JumpToFarthest); if taken, the free neighbor of the target closest to it.
    /// </summary>
    internal (HexCell Cell, BattleUnit Target)? JumpDestination(
        BattleUnit caster, BattleUnit target, DisplaceEffect jump)
    {
        var mode = jump.Mode;
        if (mode == DisplaceMode.EmergeBehind)
        {
            return EmergeDestination(caster, target, jump.MinDistance, jump.Distance);
        }

        HexCell wanted;
        if (mode == DisplaceMode.JumpToFarthest)
        {
            BattleUnit? farthest = null;
            foreach (var enemy in Enemies(caster))
            {
                var further = farthest is null
                    ? 1
                    : enemy.Cell.DistanceTo(caster.Cell) - farthest.Cell.DistanceTo(caster.Cell);
                if (further > 0 || (further == 0 && enemy.Hp < farthest!.Hp))
                {
                    farthest = enemy;
                }
            }

            if (farthest is null)
            {
                return null;
            }

            target = farthest;
            wanted = caster.Cell;
        }
        else if (mode == DisplaceMode.JumpToRearmost)
        {
            // Any free cell beside the target; the nearest to where the jumper started.
            wanted = caster.Cell;
        }
        else
        {
            wanted = target.Cell.Offset(target.Facing + HexCell.DirectionCount / 2);
        }

        // Someone already beside the target may simply stay.
        var stay = mode is DisplaceMode.JumpBehind or DisplaceMode.JumpToRearmost;
        HexCell? best = null;
        for (var direction = 0; direction < HexCell.DirectionCount; direction++)
        {
            var cell = target.Cell.Neighbor(direction);
            if (((_board.IsFree(cell) && !Barred(caster, cell) && !caster.Rooted) || (stay && cell == caster.Cell)) && (best is null || cell.DistanceTo(wanted) < best.Value.DistanceTo(wanted)))
            {
                best = cell;
            }
        }

        return best is { } found ? (found, target) : null;
    }

    /// <summary>
    /// A cell from min to max away from the target with no enemy beside it: nearest to the cell that
    /// far behind the target, then nearest to the caster. Staying put counts when it qualifies.
    /// </summary>
    private (HexCell Cell, BattleUnit Target)? EmergeDestination(
        BattleUnit caster, BattleUnit target, int min, int max)
    {
        var behind = target.Cell;
        for (var i = 0; i < min; i++)
        {
            behind = behind.Neighbor((target.Facing + HexCell.DirectionCount / 2) % HexCell.DirectionCount);
        }

        var found = _board.Cells()
            .Where(c => (c == caster.Cell || (!caster.Rooted && _board.IsFree(c) && !Barred(caster, c)))
                && c.DistanceTo(target.Cell) >= min && c.DistanceTo(target.Cell) <= max
                && AdjacentEnemies(caster, c) == 0)
            .OrderBy(c => c.DistanceTo(behind))
            .ThenBy(c => c.DistanceTo(caster.Cell))
            .ThenBy(c => c.Row)
            .ThenBy(c => c.Col)
            .Take(1)
            .ToList();
        return found.Count == 0 ? null : (found[0], target);
    }

    internal void Jump(BattleUnit caster, BattleUnit target, DisplaceEffect jump)
    {
        if (JumpDestination(caster, target, jump) is not { } destination)
        {
            return;
        }

        var from = caster.Cell;
        if (destination.Cell == from)
        {
            Ambushed(caster, destination.Target, jump);
            caster.Facing = from.DirectionTo(destination.Target.Cell);
            return;
        }

        if (Intercept(caster, from, destination.Cell))
        {
            if (_action?.Unit == caster)
            {
                _action.Intercepted = true;
            }

            return;
        }

        Relocate(caster, destination.Cell);
        caster.Facing = destination.Cell.DirectionTo(destination.Target.Cell);
        _events.Add(new JumpEvent(_now, caster.Id, from, destination.Cell, caster.Facing));
        Ambushed(caster, destination.Target, jump);
    }

    // Who an ambush lands on stays the target, by the usual rules for keeping one.
    private static void Ambushed(BattleUnit caster, BattleUnit target, DisplaceEffect jump)
    {
        if (jump.Mode == DisplaceMode.JumpToRearmost)
        {
            caster.Target = target;
        }
    }

    private void Relocate(BattleUnit unit, HexCell to)
    {
        _board.Release(unit.Cell);
        if (!_board.TryOccupy(to, unit.Id))
        {
            throw new InvalidOperationException("Moved into a cell that is not free.");
        }

        unit.Cell = to;
    }
}
