using System;
using System.Collections.Generic;
using System.Linq;

namespace IdleRpg.Core;

/// <summary>Runs a fight from start to finish. The same input and seed give the same events.</summary>
public static class BattleEngine
{
    public static BattleResult Run(BattleInput input) => new Battle(input).Run();
}

/// <summary>State and tick loop of one fight. Skill handling is in Battle.Skills.cs.</summary>
internal sealed partial class Battle
{
    private const string BasicAttackSource = "basic";

    // Facing toward the other side: direction 1 goes up a row, direction 4 down a row.
    private const int PlayerFacing = 1;
    private const int EnemyFacing = 4;

    private const int MaxCircleSteps = HexCell.DirectionCount / 2;

    private readonly BattleInput _input;
    private readonly CombatConfig _config;
    private readonly Board _board;
    private readonly Pcg32 _rng;
    private readonly EffectRegistry _effects;
    private readonly ConditionEvaluator _conditions;
    private readonly Queue<UnitSpec> _reserves;
    private readonly Queue<BattleWave> _waves;
    private readonly List<BattleUnit> _units = new List<BattleUnit>(); // index = id - 1
    private readonly List<BattleEvent> _events = new List<BattleEvent>();
    private int _wave;
    private int _now;

    public Battle(BattleInput input)
    {
        _input = input;
        _observer = input.Observer;
        _config = input.Config;
        _board = new Board(_config.Board.Cols, _config.Board.Rows);
        _rng = new Pcg32(input.Seed);
        _conditions = new ConditionEvaluator(_config, InDanger);
        _reserves = new Queue<UnitSpec>(input.Reserves);
        _waves = new Queue<BattleWave>(input.Waves);
        _effects = input.Effects as EffectRegistry ?? EffectRegistry.CreateDefault();
        _gaugeUses = input.GaugeUses as GaugeRegistry ?? GaugeRegistry.CreateDefault();
        if (_config.TickMs <= 0)
        {
            throw new ArgumentException("tickMs must be positive.", nameof(input));
        }

        if (input.Reserves.Concat(input.Waves.SelectMany(w => w.Units)).Any(r => r.Side != Side.Enemy))
        {
            throw new ArgumentException("Reserves must be enemies.", nameof(input));
        }
    }

    public BattleResult Run()
    {
        PlaceStartingUnits();
        StartClassMechanics();
        for (_now = 0; _now < _config.MaxDurationMs; _now += _config.TickMs)
        {
            ExpireEffects();
            ApplyPeriodicEffects();
            PulseAreas();
            TickSentinels();
            ReturnCompanions();
            ResolveCasts();
            HurrySkills();
            SingSongs();
            SpendCharges();
            Act();
            SpendFullChannels();
            RemoveDead();
            SpawnReserves();

            var outcome = CheckOutcome();
            if (outcome is not null)
            {
                return Finish(outcome.Value, EndReason.Elimination);
            }
        }

        _now = _config.MaxDurationMs;
        return Finish(BattleOutcome.Defeat, EndReason.Timeout);
    }

    private void Act()
    {
        foreach (var unit in _units)
        {
            if (unit.Alive && !unit.Immobilized && unit.Casting is null && unit.BusyUntil <= _now)
            {
                Decide(unit);
            }
        }
    }

    private void Decide(BattleUnit unit)
    {
        var target = UpdateTarget(unit);
        if (unit.Summon is not null)
        {
            SummonAct(unit, target);
            return;
        }

        // A dodge skill first, then out of a lingering area, then the rest of the queue.
        if (TryEscapeFirst(unit) || TryLeaveHazard(unit, target) || TryUseSkill(unit))
        {
            return;
        }

        if (unit.Spec.Behavior == Behavior.StayByOwner)
        {
            StayByOwner(unit, target);
            return;
        }

        if (target is null)
        {
            return;
        }

        target = LeaveBlockedTarget(unit, target);

        if (unit.Spec.Behavior == Behavior.KeepDistance && TryRetreat(unit, target))
        {
            return;
        }

        if (unit.Spec.Behavior == Behavior.Flanker && TryCircle(unit, target))
        {
            return;
        }

        if (unit.Cell.DistanceTo(target.Cell) <= unit.Stats.AttackRange)
        {
            Arrived(unit);
            if (unit.NextAttackAt <= _now)
            {
                BasicAttack(unit, target);
                return;
            }

            if (unit.Spec.Behavior == Behavior.GuardBack)
            {
                TryReturnToWard(unit, target);
            }

            return;
        }

        Approach(unit, target);
    }

    private BattleUnit? UpdateTarget(BattleUnit unit)
    {
        var target = unit.Target;
        var leash = unit.Stats.AttackRange * _config.Behavior.RetargetRangeMultiplier;
        var next = Taunter(unit) ?? OwnersTarget(unit);
        if (next is null)
        {
            next = target is null || !target.Alive || target.HasStatus(StatusId.Stealth)
                || unit.Cell.DistanceTo(target.Cell) > leash
                    ? Targeting.Choose(unit, _units, _config.Behavior)
                    : target;
        }

        unit.Target = next;
        if (next != target)
        {
            unit.Positioned = false;
            unit.CircleSteps = 0;
        }

        return unit.Target;
    }

    /// <summary>
    /// A target out of reach that no walk leads to is dropped for the nearest enemy already in attack
    /// range. A taunted unit stays on its taunter, and with nobody in range the target is kept.
    /// </summary>
    private BattleUnit LeaveBlockedTarget(BattleUnit unit, BattleUnit target)
    {
        var range = unit.Stats.AttackRange;
        if (unit.Cell.DistanceTo(target.Cell) <= range
            || Taunter(unit) is not null
            || WayInto(unit, target.Cell, range) is not null
            || Targeting.NearestInReach(unit, _units) is not { } next)
        {
            return target;
        }

        unit.Target = next;
        unit.Positioned = false;
        unit.CircleSteps = 0;
        return next;
    }

    /// <summary>The living, visible enemy that taunted this unit most recently.</summary>
    private BattleUnit? Taunter(BattleUnit unit)
    {
        for (var i = unit.Statuses.Count - 1; i >= 0; i--)
        {
            if (unit.Statuses[i].Status != StatusId.Taunt)
            {
                continue;
            }

            var taunter = _units[unit.Statuses[i].CasterId - 1];
            if (taunter.Alive && taunter.Side != unit.Side && !taunter.HasStatus(StatusId.Stealth))
            {
                return taunter;
            }
        }

        return null;
    }

    private bool TryRetreat(BattleUnit unit, BattleUnit target)
    {
        if (unit.Rooted || unit.NextRetreatAt > _now
            || !Enemies(unit).Any(e => e.Cell.DistanceTo(unit.Cell) == 1))
        {
            return false;
        }

        HexCell? best = null;
        for (var direction = 0; direction < HexCell.DirectionCount; direction++)
        {
            var cell = unit.Cell.Neighbor(direction);
            if (!_board.IsFree(cell) || Barred(unit, cell) || Enemies(unit).Any(e => e.Cell.DistanceTo(cell) < 2))
            {
                continue;
            }

            // Prefer a cell that can still reach the target, else the first safe one.
            if (cell.DistanceTo(target.Cell) <= unit.Stats.AttackRange)
            {
                best = cell;
                break;
            }

            best ??= cell;
        }

        if (best is null)
        {
            return false;
        }

        unit.NextRetreatAt = _now + _config.Behavior.RetreatCooldownMs;
        Move(unit, best.Value, target);
        return true;
    }

    /// <summary>Walks a flanker round to the target's rear before it starts attacking.</summary>
    private bool TryCircle(BattleUnit unit, BattleUnit target)
    {
        if (unit.Cell.IsBehind(target.Cell, target.Facing))
        {
            unit.Positioned = true;
        }

        var inRange = unit.Cell.DistanceTo(target.Cell) <= unit.Stats.AttackRange;
        if (unit.Positioned || !inRange || unit.Rooted)
        {
            return false;
        }

        bool Behind(HexCell c) => c.IsBehind(target.Cell, target.Facing);
        var ground = DangerousGround(unit);
        var path = _board.FindPath(unit.Cell, Behind, ground);
        // Kept off by dangerous ground: try again once it is gone.
        if (path is null && ground is not null && unit.CircleSteps < MaxCircleSteps
            && _board.FindPath(unit.Cell, Behind) is not null)
        {
            return false;
        }

        if (path is null || path.Count == 0 || unit.CircleSteps >= MaxCircleSteps)
        {
            unit.Positioned = true;
            return false;
        }

        unit.CircleSteps++;
        Move(unit, path[0], target);
        return true;
    }

    private void Approach(BattleUnit unit, BattleUnit target)
    {
        if (unit.Cell.DistanceTo(target.Cell) <= unit.Stats.AttackRange)
        {
            Arrived(unit);
        }

        if (unit.Rooted)
        {
            return;
        }

        var ground = DangerousGround(unit);
        var path = Route(unit, target, ground);
        if (path is null && ground is not null && Route(unit, target, null) is not null)
        {
            // Only dangerous ground is in the way.
            WaitAtHazard(unit, target);
            return;
        }

        unit.HazardWaitSince = null;
        if (path is null)
        {
            if (unit.Spec.Behavior == Behavior.GuardBack)
            {
                TryReturnToWard(unit, target);
            }

            return;
        }

        if (path.Count > 0)
        {
            Move(unit, path[0], target);
        }
    }

    private void WaitAtHazard(BattleUnit unit, BattleUnit target) =>
        Wait(unit, heldByHazard: Route(unit, target, c => BigCastBars(unit, c)) is not null);

    /// <summary>
    /// The way over open ground to within range of the goal. It stands until somebody takes or frees a
    /// cell, so it is kept: a unit waiting its turn would otherwise search again on every tick. Ways that
    /// keep out of dangerous ground are never kept, for that ground changes without the board changing.
    /// </summary>
    private IReadOnlyList<HexCell>? WayInto(BattleUnit unit, HexCell goal, int range)
    {
        ref var way = ref unit.Way;
        if (!way.Answers(_board.Version, unit.Cell, goal, range))
        {
            way = new KnownWay
            {
                Version = _board.Version,
                From = unit.Cell,
                Goal = goal,
                Range = range,
                Path = FindWayInto(unit.Cell, goal, range, null),
            };
        }

        return way.Path;
    }

    private IReadOnlyList<HexCell>? FindWayInto(HexCell from, HexCell goal, int range, Func<HexCell, bool>? barred) =>
        // A goal with no free cell round it cannot be walked to, which is known without searching.
        from.DistanceTo(goal) > range && !AnyFreeWithin(goal, range)
            ? null
            : SearchWayInto(from, goal, range, barred);

    private bool AnyFreeWithin(HexCell goal, int range)
    {
        var cells = _board.Within(goal, range);
        for (var i = 0; i < cells.Count; i++)
        {
            if (_board.IsFree(cells[i]))
            {
                return true;
            }
        }

        return false;
    }

    private IReadOnlyList<HexCell>? SearchWayInto(HexCell from, HexCell goal, int range, Func<HexCell, bool>? barred) =>
        _board.FindPath(from, c => c.DistanceTo(goal) <= range, barred);

    // The way to where the unit's habit wants to fight this target from.
    private IReadOnlyList<HexCell>? Route(BattleUnit unit, BattleUnit target, Func<HexCell, bool>? barred)
    {
        switch (unit.Spec.Behavior)
        {
            case Behavior.Flanker:
                return WayBehind(unit, target, barred) ?? WayToStrike(unit, target, barred);
            case Behavior.GuardBack when Targeting.Ward(unit, _units) is { } ward:
                return WayByWard(unit, target, ward, barred);
            default:
                return WayToStrike(unit, target, barred);
        }
    }

    private IReadOnlyList<HexCell>? WayToStrike(BattleUnit unit, BattleUnit target, Func<HexCell, bool>? barred) =>
        barred is null
            ? WayInto(unit, target.Cell, unit.Stats.AttackRange)
            : FindWayInto(unit.Cell, target.Cell, unit.Stats.AttackRange, barred);

    private IReadOnlyList<HexCell>? WayBehind(BattleUnit unit, BattleUnit target, Func<HexCell, bool>? barred) =>
        _board.FindPath(unit.Cell, c => c.IsBehind(target.Cell, target.Facing), barred);

    private IReadOnlyList<HexCell>? WayByWard(
        BattleUnit unit, BattleUnit target, BattleUnit ward, Func<HexCell, bool>? barred) =>
        _board.FindPath(
            unit.Cell, c => c.DistanceTo(target.Cell) <= unit.Stats.AttackRange && NearWard(c, ward), barred);

    private bool NearWard(HexCell cell, BattleUnit ward) =>
        cell.DistanceTo(ward.Cell) <= _config.Behavior.GuardBackMaxDistance;

    private void TryReturnToWard(BattleUnit unit, BattleUnit target)
    {
        var ward = Targeting.Ward(unit, _units);
        if (ward is null || unit.Rooted || NearWard(unit.Cell, ward))
        {
            return;
        }

        var path = _board.FindPath(unit.Cell, c => NearWard(c, ward), DangerousGround(unit));
        if (path is { Count: > 0 })
        {
            Move(unit, path[0], target);
        }
    }

    private void Move(BattleUnit unit, HexCell to, BattleUnit? target)
    {
        if (unit.Rooted)
        {
            return;
        }

        var from = unit.Cell;
        Relocate(unit, to);
        unit.Facing = target is null ? unit.Facing : to.DirectionTo(target.Cell);
        // Whole ticks, rounded up.
        var ms = (unit.Slowed(unit.Stats.MoveMsPerHex) + _config.TickMs - 1) / _config.TickMs * _config.TickMs;
        unit.BusyUntil = _now + ms;
        _events.Add(new MoveEvent(_now, unit.Id, from, to, ms, unit.Facing));
    }

    private void BasicAttack(BattleUnit unit, BattleUnit target)
    {
        unit.Facing = unit.Cell.DirectionTo(target.Cell);
        var interval = AttackInterval(unit);
        if (unit.FollowUpBp > 0)
        {
            interval = (int)Bp.Mul(interval, Bp.One - unit.FollowUpBp);
            unit.FollowUpBp = 0;
        }

        unit.NextAttackAt = _now + interval;
        _events.Add(new BasicAttackEvent(_now, unit.Id, target.Id, unit.Facing));
        var action = new GaugeAction(unit) { FromStealth = unit.HasStatus(StatusId.Stealth) };
        var next = TakeNext(unit, BasicAttackSource, "basic");
        var nextBp = next is null ? 0 : next.DamageScaleBp - Bp.One;
        _action = action;
        var spellblade = unit.Spellblade;
        unit.Spellblade = null;
        // Who else the weapon reaches is settled before anyone moves or falls.
        var others = PatternTargets(unit, target);
        SwingingHand(unit, 1);
        if (Strike(unit, target, unit.Spec.BasicAttackAtk, _config.BasicAttackBp, BasicAttackSource, damageDealtBp: nextBp)
            && spellblade is { } wasSpell)
        {
            SpellbladeHit(unit, target, wasSpell);
        }

        for (var copy = 1; copy < (next?.Copies ?? 1) && target.Alive; copy++)
        {
            Strike(
                unit, target, unit.Spec.BasicAttackAtk, _config.BasicAttackBp, BasicAttackSource, damageDealtBp: nextBp);
        }

        if (others.Count > 0)
        {
            var share = (int)Bp.Mul(_config.BasicAttackBp, unit.Spec.BasicPattern!.ScaleBp);
            foreach (var other in others)
            {
                if (unit.Alive && other.Alive)
                {
                    Strike(unit, other, unit.Spec.BasicAttackAtk, share, BasicAttackSource, damageDealtBp: nextBp);
                }
            }
        }

        OffHandSwing(unit, target);
        CountHits(unit, action, target);
        ResolveSneak(unit, action);
        SwingingHand(null, 0);
        _action = null;
    }

    // Whose weapons are swinging and which one, so that a weapon's trigger answers only its own swing.
    private void SwingingHand(BattleUnit? unit, int hand)
    {
        _swinging = unit;
        _hand = hand;
    }

    // The other hand follows at once. It is its own action for items, fills no gauge and spends nothing
    // that waits for the next attack.
    private void OffHandSwing(BattleUnit unit, BattleUnit target)
    {
        if (unit.Spec.OffHand is not { } other || !unit.Alive || !target.Alive)
        {
            return;
        }

        var action = _action;
        _action = new GaugeAction(unit, countsHits: false) { Direct = false };
        SwingingHand(unit, 2);
        _events.Add(new OffHandAttackEvent(_now, unit.Id, target.Id, unit.Facing));
        Strike(
            unit, target, unit.Spec.BasicAttackAtk, (int)Bp.Mul(_config.BasicAttackBp, other.ScaleBp),
            BasicAttackSource, atkDelta: other.PAtkDelta);
        SwingingHand(unit, 1);
        _action = action;
    }

    /// <summary>Whom a basic attack strikes besides its target, in id order.</summary>
    private IReadOnlyList<BattleUnit> PatternTargets(BattleUnit unit, BattleUnit target)
    {
        if (unit.Spec.BasicPattern is not { } pattern)
        {
            return Array.Empty<BattleUnit>();
        }

        var behind = pattern.Type == PatternType.Line
            ? HexShapes.Line(_board, target.Cell, unit.Cell.DirectionTo(target.Cell), pattern.Cells - 1)
            : null;
        return Enemies(unit)
            .Where(e => e != target && !e.HasStatus(StatusId.Stealth) && (behind is null
                ? e.Cell.DistanceTo(target.Cell) == 1 && e.Cell.DistanceTo(unit.Cell) == 1
                : behind.Contains(e.Cell)))
            .OrderBy(e => e.Id)
            .ToArray();
    }

    /// <summary>One hit on one target. Roll order: hit, crit, variance.</summary>
    internal bool Strike(
        BattleUnit unit, BattleUnit target, AtkType atkType, int skillBp, string sourceId,
        bool neverMiss = false, int damageDealtBp = 0, SkillDef? skill = null, int hit = 0, string? element = null,
        int atkDelta = 0, bool collateral = false)
    {
        var sure = unit.Sum(Stat.SureStrike) > 0
            || (!collateral && skill?.Trait(SkillTrait.CritBeforeMs) is { } early && _now < early.Value);
        neverMiss |= unit.Sum(Stat.SureStrike) > 0;
        var direct = _action is { Direct: true } swing && swing.Unit == unit;
        if (direct && (unit.NextHitBp > 0 || unit.NextHitCrit))
        {
            damageDealtBp += unit.NextHitBp;
            sure |= unit.NextHitCrit;
            unit.NextHitBp = 0;
            unit.NextHitCrit = false;
        }

        // Only the first direct hit after the move counts, kill or not.
        var resetOnKill = direct ? unit.ResetOnKill : null;
        if (direct)
        {
            unit.ResetOnKill = null;
        }

        var sneakBp = SneakBonusBp(unit, target);

        // Attacking gives a hidden unit away.
        RemoveStatus(unit, StatusId.Stealth);

        // Guiding Bolt helps this many direct attacks, hit or miss.
        var guided = direct && target.GuidedHits > 0;
        _probeHitBp = Bp.One;
        var radiantBp = guided && skill?.Tags.Contains("radiant") == true ? target.GuidedRadiantBp : 0;
        if (!neverMiss && !target.Statuses.Any(s => StatusRules.AlwaysHit(s.Status) || s.Status == StatusId.Exposed))
        {
            var accuracy = unit.Stats.AccuracyBp + unit.Sum(Stat.Accuracy) - unit.StatusValue(StatusId.Blind);
            var evasion = target.HasStatus(StatusId.Dance)
                ? 0
                : Math.Min(_config.EvasionCapBp, target.Stats.EvasionBp + target.Sum(Stat.Evasion));
            var hitBp = Math.Max(
                DamageFormula.HitChanceBp(
                    _config, accuracy, target.Sum(Stat.HitTaken) + (direct && target.GuidedHits > 0 ? target.GuidedBp : 0), evasion),
                _config.HitMinBp + unit.Sum(Stat.HitFloor));
            if (guided)
            {
                target.GuidedHits--;
                guided = false;
            }

            if (_probe is not null)
            {
                _probeHitBp = hitBp;
            }
            else if (!_rng.Roll(hitBp))
            {
                _events.Add(new MissEvent(_now, unit.Id, target.Id, sourceId));
                // An enemy next to you that misses with its own attack, while you can act.
                if (Listening(unit, target))
                {
                    var melee = direct && !target.Immobilized && unit.Cell.DistanceTo(target.Cell) == 1;
                    Raise(unit, target, melee ? OnMeleeMiss : OnMiss, StrikeTags(unit, skill, sourceId, atkType, element));
                }

                FireAttacked(direct, target, unit);
                FreeCastOnEvade(target);
                return false;
            }
        }

        // Attacks and skills crit a held target from any range; areas and triggers only from beside it.
        var held = target.HasStatus(StatusId.Hold) && (direct || unit.Cell.DistanceTo(target.Cell) == 1);
        var bonusCrit = skill != null && _action?.Unit == unit ? _action.CritBonusBp : 0;
        var critBp = unit.Stats.CritChanceBp + unit.Sum(Stat.CritChance) + bonusCrit + target.Sum(Stat.CritTaken);
        var crit = held || sure || (_probe is null && _rng.Roll(critBp));
        var lowest = Math.Min(_config.VarianceMinBp + unit.Stats.VarianceMinBonusBp, _config.VarianceMaxBp);
        var variance = _probe is null ? _rng.NextInt(lowest, _config.VarianceMaxBp) : _config.VarianceMaxBp;
        var type = DamageFormula.SelectAtk(atkType, unit.Atk(AtkType.P), unit.Atk(AtkType.M)).Type;
        // A bow is awkward with an enemy beside its holder.
        if (direct && type == AtkType.P && unit.Spec.CrowdedPenaltyBp > 0
            && Enemies(unit).Any(x => x.Cell.DistanceTo(unit.Cell) == 1))
        {
            damageDealtBp -= unit.Spec.CrowdedPenaltyBp;
        }

        var asleep = target.HasStatus(StatusId.Sleep);
        var wake = 0;
        if (asleep)
        {
            var own = target.Statuses.Where(s => s.Status == StatusId.Sleep).Max(s => s.WakeBonusBp);
            wake = own > 0 ? own : _config.SleepWakeBonusBp;
        }

        if (guided)
        {
            target.GuidedHits--;
        }

        var takenBp = target.Sum(Stat.DamageTaken) + wake + radiantBp;
        if (direct && !target.Struck)
        {
            target.Struck = true;
            takenBp += target.Sum(Stat.FirstHitTaken);
        }

        if (skill?.Targeting?.Shape.Type is ShapeType.Cone or ShapeType.Line or ShapeType.Circle or ShapeType.Wall)
        {
            takenBp += target.Sum(Stat.AreaTaken);
        }

        // The weapon and the skill do not add up: the better of the two counts.
        var weapon = TraitFor(unit, skill);
        var pierce = Math.Max(
            skill?.Trait(SkillTrait.ArmorPierce)?.Value ?? 0,
            sourceId == BasicAttackSource ? unit.Spec.BasicPierceBp
                : weapon?.Kind == WeaponTraitKind.ArmorBreak ? weapon.Bp
                : 0);
        var tags = StrikeTags(unit, skill, sourceId, type, element);
        damageDealtBp += unit.Filtered(Stat.DamageDealt, tags);
        takenBp += target.Filtered(Stat.DamageTaken, tags);
        var atk = unit.Atk(type, type == AtkType.P ? atkDelta : 0) + CrossAtkBonus(unit, skill, type);
        var dealtBp = DamageDealtBp(unit, skill) + damageDealtBp + sneakBp;
        var critDamageBp = unit.Stats.CritDamageBp + unit.Sum(Stat.CritDamage);
        var back = sourceId == BasicAttackSource && _hand != 2 ? unit.Spec.WeaponTrait : weapon;
        if (back?.Kind == WeaponTraitKind.BackStrike && unit.Cell.IsBehind(target.Cell, target.Facing))
        {
            critDamageBp += back.Bp;
        }

        var defense = (int)Bp.Mul(Defense(target, type), Bp.One - pierce);
        if (_probe is not null)
        {
            Note(
                unit, target, skill, sourceId, tags, type, element,
                neverMiss ? Bp.One : _probeHitBp, held || sure ? Bp.One : critBp, lowest,
                v => DamageFormula.Explain(_config, atk, skillBp, dealtBp, takenBp, v.Crit, critDamageBp, v.Variance, defense));
            return true;
        }

        var amount = DamageFormula.Damage(
            _config, atk, skillBp, dealtBp, takenBp, crit, critDamageBp, variance, defense);

        // Hits of one number count once, unless an awake counts each target.
        if (!collateral)
        {
            CountPAtkHit(unit, type, skill?.Trait(SkillTrait.GaugePerTarget) is null ? hit : target.Id * 1000 + hit);
        }
        var broken = ApplyDamage(
            unit, target, sourceId, amount, crit, type, tags, skill?.Trait(SkillTrait.PiercesShields) is not null);
        if (!collateral && crit && skill?.Trait(SkillTrait.ResetCooldownOnCrit) is not null)
        {
            ResetCooldown(unit, skill.Id);
        }

        if (!collateral && crit && skill?.Trait(SkillTrait.CooldownCutOnCrit) is { } cut
            && _action is { CooldownCut: false } cast && cast.Unit == unit)
        {
            cast.CooldownCut = true;
            CutCooldown(unit, skill.Id, cut.Value);
        }

        if (!collateral && skill?.Trait(SkillTrait.Lifesteal) is { } drain && unit.Alive)
        {
            Heal(unit, unit, skill.Id, (int)Bp.Mul(amount, drain.Value));
        }

        ReflectDamage(unit, target, amount, type, tags, crit);
        var killed = target.Hp <= 0;
        if (killed && resetOnKill is not null)
        {
            ResetCooldown(unit, resetOnKill);
        }

        if (asleep)
        {
            RemoveStatus(target, StatusId.Sleep);
        }

        if (sneakBp > 0)
        {
            _action!.SneakTarget ??= target;
        }

        if (!collateral)
        {
            RaiseDamage(unit, target, broken, true);
        }

        FireAttacked(direct, target, unit);
        GlowNote(unit, target);
        AfterDamage(unit, target, broken, killed, struck: true);
        if (skill is not null && unit.DetonateSource is not null && target.Alive
            && _config.Tags.Has(tags, "element", "fire"))
        {
            Detonate(unit, target);
        }

        return true;
    }

    // After the attack is resolved, so what it sets off only helps against the next one.
    private void FireAttacked(bool direct, BattleUnit target, BattleUnit attacker)
    {
        if (direct)
        {
            Raise(attacker, target, OnAttacked, TagSet.Empty);
        }
    }

    // A unit's own cooldown speed; a part of a tick rounds up when the cooldown is checked.
    private static int Hastened(BattleUnit unit, int cooldownMs) =>
        (int)((long)cooldownMs * Bp.One / (Bp.One + unit.Stats.CooldownSpeedBp));

    private void ResetCooldown(BattleUnit unit, string skillId)
    {
        for (var i = 0; i < unit.Spec.Skills.Count; i++)
        {
            if (unit.Spec.Skills[i].Def.Id == skillId)
            {
                unit.SkillReadyAt[i] = _now;
            }
        }
    }

    /// <summary>Leaves this share of what is still to wait.</summary>
    private void KeepCooldown(BattleUnit unit, string skillId, int shareBp)
    {
        for (var i = 0; i < unit.Spec.Skills.Count; i++)
        {
            if (unit.Spec.Skills[i].Def.Id == skillId)
            {
                unit.SkillReadyAt[i] = _now + (int)Bp.Mul(Math.Max(0, unit.SkillReadyAt[i] - _now), shareBp);
            }
        }
    }

    private void CutCooldown(BattleUnit unit, string skillId, int ms)
    {
        for (var i = 0; i < unit.Spec.Skills.Count; i++)
        {
            if (unit.Spec.Skills[i].Def.Id == skillId)
            {
                unit.SkillReadyAt[i] = Math.Max(_now, unit.SkillReadyAt[i] - ms);
            }
        }
    }

    // Repeats while deaths cause more deaths (docs/engine/02 section 5).
    private void RemoveDead()
    {
        bool removed;
        do
        {
            removed = false;
            foreach (var unit in _units)
            {
                if (!unit.Removed && unit.Hp <= 0 && !TryRevive(unit))
                {
                    unit.Removed = true;
                    removed = true;
                    AwaitReturn(unit);
                    _board.Release(unit.Cell);
                    CancelCast(unit, CastInterruptReason.Death);
                    _events.Add(new DeathEvent(_now, unit.Id));
                    ExplodeIfBurning(unit);
                    SpreadPlague(unit);
                    RaiseDeath(unit);
                }
            }
        }
        while (removed);

        RaiseTheFallen();
        PlaceSummons();
    }

    private void ExplodeIfBurning(BattleUnit dead)
    {
        foreach (var burn in dead.OverTimes.Where(o => o.Status == StatusId.Burn).ToList())
        {
            var blast = burn.Source.Spec.Skills
                .FirstOrDefault(s => s.Def.Id == burn.SourceId)?.Def.Trait(SkillTrait.ExplodeOnBurningDeath);
            if (blast is not null)
            {
                Explode(burn.Source, dead.Cell, blast, burn.SourceId);
            }
        }
    }

    private BattleOutcome? CheckOutcome()
    {
        // Defeat first: both sides falling together counts as a loss.
        if (!_units.Any(u => u.IsCharacter && u.Alive))
        {
            return BattleOutcome.Defeat;
        }

        if (!EnemiesToCome && !_units.Any(u => u.Side == Side.Enemy && u.Alive))
        {
            return BattleOutcome.Victory;
        }

        return null;
    }

    private IEnumerable<BattleUnit> Enemies(BattleUnit unit) =>
        _units.Where(u => u.Alive && u.Side != unit.Side);

    private void PlaceStartingUnits()
    {
        // Ids go to characters, then companions, then enemies (stable within each group).
        var ordered = _input.Units.OrderBy(SpawnGroup).ToList();
        foreach (var spec in ordered)
        {
            _units.Add(new BattleUnit(_units.Count + 1, spec));
        }

        // Fixed cells are taken first so random spawns cannot claim them.
        foreach (var unit in _units.Where(u => u.Spec.StartCell is not null))
        {
            Place(unit, unit.Spec.StartCell!.Value);
        }

        foreach (var unit in _units.Where(u => u.Spec.StartCell is null))
        {
            if (unit.Side != Side.Enemy)
            {
                throw new ArgumentException($"Player unit '{unit.Spec.Name}' needs a start cell.");
            }

            var free = FreeSpawnCells();
            if (free.Count == 0)
            {
                throw new ArgumentException("No free spawn cell for a starting enemy.");
            }

            Place(unit, free[_rng.NextInt(0, free.Count - 1)]);
        }

        var at = _events.Count;
        ApplyPassives();
        BondCompanions();
        foreach (var unit in _units)
        {
            _events.Insert(at++, SpawnOf(unit));
        }
    }

    private static int SpawnGroup(UnitSpec spec) =>
        spec.Side == Side.Enemy ? 2 : spec.Tags.Contains(UnitTag.Companion) ? 1 : 0;

    /// <summary>Enemies that are not on the board yet.</summary>
    private bool EnemiesToCome => _reserves.Count > 0 || _waves.Count > 0;

    // A wave whose turn has come queues up behind whatever is still waiting for room.
    private void AdmitWaves(int alive)
    {
        while (_waves.Count > 0 && alive + _reserves.Count <= _waves.Peek().EnterWhenLeft)
        {
            foreach (var spec in _waves.Dequeue().Units)
            {
                _reserves.Enqueue(spec);
            }
        }
    }

    private void SpawnReserves()
    {
        var alive = _units.Count(u => u.Side == Side.Enemy && u.Alive);
        AdmitWaves(alive);
        var spawned = new List<BattleUnit>();
        while (_reserves.Count > 0 && alive < _input.MaxEnemiesOnBoard)
        {
            var spec = _reserves.Peek();
            HexCell cell;
            if (spec.StartCell is { } fixedCell && _board.IsFree(fixedCell))
            {
                cell = fixedCell;
            }
            else
            {
                var free = FreeSpawnCells();
                if (free.Count == 0)
                {
                    break;
                }

                // In a fight of waves a taken cell gives the free spawn cell nearest to it.
                cell = spec.StartCell is { } wanted && _input.Waves.Count > 0
                    ? free.OrderBy(c => c.DistanceTo(wanted)).First()
                    : free[_rng.NextInt(0, free.Count - 1)];
            }

            var unit = new BattleUnit(_units.Count + 1, _reserves.Dequeue());
            _units.Add(unit);
            Place(unit, cell);
            spawned.Add(unit);
            alive++;
        }

        if (spawned.Count == 0)
        {
            return;
        }

        _events.Add(new WaveEvent(_now, ++_wave, spawned.Count));
        foreach (var unit in spawned)
        {
            var at = _events.Count;
            ApplyPassives(unit);
            _events.Insert(at, SpawnOf(unit));
        }
    }

    private List<HexCell> FreeSpawnCells() =>
        _board.Cells().Where(c => _input.SpawnRows.Contains(c.Row) && _board.IsFree(c)).ToList();

    private void Place(BattleUnit unit, HexCell cell)
    {
        if (!_board.TryOccupy(cell, unit.Id))
        {
            throw new ArgumentException($"Start cell of '{unit.Spec.Name}' is outside the board or taken.");
        }

        unit.Cell = cell;
        unit.Facing = unit.Side == Side.Player ? PlayerFacing : EnemyFacing;
    }

    private SpawnEvent SpawnOf(BattleUnit unit) =>
        new SpawnEvent(
            _now, unit.Id, unit.Side, unit.Spec.Name, unit.Cell, unit.Facing, unit.Hp, unit.MaxHp);

    private BattleResult Finish(BattleOutcome outcome, EndReason reason)
    {
        _events.Add(new EndEvent(_now, outcome, reason));
        var stats = _units
            .Select(u => new UnitBattleStats(
                u.Id, u.DamageDealt, u.DamageTaken, Math.Max(0, u.Hp), u.MaxHp))
            .ToArray();
        var blocks = _units
            .SelectMany(u => u.Spec.Skills
                .Select((s, i) => (Skill: s, Index: i))
                .Where(x => x.Skill.Def.Kind == SkillKind.Active)
                .Select(x => new SkillBlockStats(
                    u.Id, x.Skill.Def.Id, u.Blocked[x.Index, 0], u.Blocked[x.Index, 1])))
            .ToArray();
        return new BattleResult(
            outcome, reason, _now, _events.AsReadOnly(), Array.AsReadOnly(stats))
        {
            SkillBlocks = Array.AsReadOnly(blocks),
        };
    }
}
