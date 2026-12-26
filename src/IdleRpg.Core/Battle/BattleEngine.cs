using System;
using System.Collections.Generic;
using System.Linq;

namespace IdleRpg.Core;

/// <summary>Runs a fight from start to finish. The same input and seed give the same events.</summary>
public static class BattleEngine
{
    public static BattleResult Run(BattleInput input) => new Battle(input).Run();

    private sealed class Battle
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
        private readonly Queue<UnitSpec> _reserves;
        private readonly List<BattleUnit> _units = new List<BattleUnit>(); // index = id - 1
        private readonly List<BattleEvent> _events = new List<BattleEvent>();
        private int _wave;
        private int _now;

        public Battle(BattleInput input)
        {
            _input = input;
            _config = input.Config;
            _board = new Board(_config.Board.Cols, _config.Board.Rows);
            _rng = new Pcg32(input.Seed);
            _reserves = new Queue<UnitSpec>(input.Reserves);
            if (_config.TickMs <= 0)
            {
                throw new ArgumentException("tickMs must be positive.", nameof(input));
            }

            if (input.Reserves.Any(r => r.Side != Side.Enemy))
            {
                throw new ArgumentException("Reserves must be enemies.", nameof(input));
            }
        }

        public BattleResult Run()
        {
            PlaceStartingUnits();
            for (_now = 0; _now < _config.MaxDurationMs; _now += _config.TickMs)
            {
                ExpireEffects();
                ApplyPeriodicEffects();
                ResolveCasts();
                Act();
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

        // Tick steps 1-3 have nothing to do until skills and statuses exist.
        private void ExpireEffects()
        {
        }

        private void ApplyPeriodicEffects()
        {
        }

        private void ResolveCasts()
        {
        }

        private bool TryUseSkill(BattleUnit unit) => false;

        private void Act()
        {
            foreach (var unit in _units)
            {
                if (unit.Alive && unit.BusyUntil <= _now)
                {
                    Decide(unit);
                }
            }
        }

        private void Decide(BattleUnit unit)
        {
            var target = UpdateTarget(unit);
            if (TryUseSkill(unit) || target is null)
            {
                return;
            }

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
            if (target is null || !target.Alive || unit.Cell.DistanceTo(target.Cell) > leash)
            {
                unit.Target = Targeting.Choose(unit, _units, _config.Behavior);
                if (unit.Target != target)
                {
                    unit.Positioned = false;
                    unit.CircleSteps = 0;
                }
            }

            return unit.Target;
        }

        private bool TryRetreat(BattleUnit unit, BattleUnit target)
        {
            if (unit.NextRetreatAt > _now
                || !Enemies(unit).Any(e => e.Cell.DistanceTo(unit.Cell) == 1))
            {
                return false;
            }

            HexCell? best = null;
            for (var direction = 0; direction < HexCell.DirectionCount; direction++)
            {
                var cell = unit.Cell.Neighbor(direction);
                if (!_board.IsFree(cell) || Enemies(unit).Any(e => e.Cell.DistanceTo(cell) < 2))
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
            if (unit.Positioned || !inRange)
            {
                return false;
            }

            var path = _board.FindPath(unit.Cell, c => c.IsBehind(target.Cell, target.Facing));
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
            bool InRange(HexCell c) => c.DistanceTo(target.Cell) <= unit.Stats.AttackRange;

            IReadOnlyList<HexCell>? path = null;
            switch (unit.Spec.Behavior)
            {
                case Behavior.Flanker:
                    path = _board.FindPath(unit.Cell, c => c.IsBehind(target.Cell, target.Facing))
                        ?? _board.FindPath(unit.Cell, InRange);
                    break;
                case Behavior.GuardBack:
                    var ward = Targeting.Ward(unit, _units);
                    if (ward is null)
                    {
                        path = _board.FindPath(unit.Cell, InRange);
                        break;
                    }

                    path = _board.FindPath(unit.Cell, c => InRange(c) && NearWard(c, ward));
                    if (path is null)
                    {
                        TryReturnToWard(unit, target);
                        return;
                    }

                    break;
                default:
                    path = _board.FindPath(unit.Cell, InRange);
                    break;
            }

            if (path is { Count: > 0 })
            {
                Move(unit, path[0], target);
            }
        }

        private bool NearWard(HexCell cell, BattleUnit ward) =>
            cell.DistanceTo(ward.Cell) <= _config.Behavior.GuardBackMaxDistance;

        private void TryReturnToWard(BattleUnit unit, BattleUnit target)
        {
            var ward = Targeting.Ward(unit, _units);
            if (ward is null || NearWard(unit.Cell, ward))
            {
                return;
            }

            var path = _board.FindPath(unit.Cell, c => NearWard(c, ward));
            if (path is { Count: > 0 })
            {
                Move(unit, path[0], target);
            }
        }

        private void Move(BattleUnit unit, HexCell to, BattleUnit target)
        {
            var from = unit.Cell;
            _board.Release(from);
            if (!_board.TryOccupy(to, unit.Id))
            {
                throw new InvalidOperationException("Moved into a cell that is not free.");
            }

            unit.Cell = to;
            unit.Facing = to.DirectionTo(target.Cell);
            unit.BusyUntil = _now + unit.Stats.MoveMsPerHex;
            _events.Add(new MoveEvent(_now, unit.Id, from, to, unit.Stats.MoveMsPerHex, unit.Facing));
        }

        private void BasicAttack(BattleUnit unit, BattleUnit target)
        {
            unit.Facing = unit.Cell.DirectionTo(target.Cell);
            unit.NextAttackAt = _now + unit.Stats.AttackIntervalMs;
            _events.Add(new BasicAttackEvent(_now, unit.Id, target.Id, unit.Facing));
            Strike(unit, target, unit.Spec.BasicAttackAtk, _config.BasicAttackBp, BasicAttackSource);
        }

        /// <summary>One hit on one target. Roll order: hit, crit, variance.</summary>
        private void Strike(BattleUnit unit, BattleUnit target, AtkType atkType, int skillBp, string sourceId)
        {
            var hitBp = DamageFormula.HitChanceBp(_config, unit.Stats.AccuracyBp, 0, target.Stats.EvasionBp);
            if (!_rng.Roll(hitBp))
            {
                _events.Add(new MissEvent(_now, unit.Id, target.Id, sourceId));
                return;
            }

            var crit = _rng.Roll(unit.Stats.CritChanceBp);
            var variance = _rng.NextInt(_config.VarianceMinBp, _config.VarianceMaxBp);
            var (atk, type) = DamageFormula.SelectAtk(atkType, unit.Stats.PAtk, unit.Stats.MAtk);
            var defense = type == AtkType.M ? target.Stats.MagicResist : target.Stats.Armor;
            var amount = DamageFormula.Damage(
                _config, atk, skillBp, 0, 0, crit, unit.Stats.CritDamageBp, variance, defense);

            var lost = Math.Min(amount, target.Hp);
            target.Hp -= lost;
            unit.DamageDealt += lost;
            target.DamageTaken += lost;
            _events.Add(new DamageEvent(_now, unit.Id, target.Id, sourceId, amount, 0, target.Hp, crit, type));
        }

        private void RemoveDead()
        {
            foreach (var unit in _units)
            {
                if (!unit.Removed && unit.Hp <= 0)
                {
                    unit.Removed = true;
                    _board.Release(unit.Cell);
                    _events.Add(new DeathEvent(_now, unit.Id));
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

            if (_reserves.Count == 0 && !_units.Any(u => u.Side == Side.Enemy && u.Alive))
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

            foreach (var unit in _units)
            {
                EmitSpawn(unit);
            }
        }

        private static int SpawnGroup(UnitSpec spec) =>
            spec.Side == Side.Enemy ? 2 : spec.Tags.Contains(UnitTag.Companion) ? 1 : 0;

        private void SpawnReserves()
        {
            var alive = _units.Count(u => u.Side == Side.Enemy && u.Alive);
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

                    cell = free[_rng.NextInt(0, free.Count - 1)];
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
                EmitSpawn(unit);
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

        private void EmitSpawn(BattleUnit unit) =>
            _events.Add(new SpawnEvent(
                _now, unit.Id, unit.Side, unit.Spec.Name, unit.Cell, unit.Facing, unit.Hp, unit.Stats.MaxHp));

        private BattleResult Finish(BattleOutcome outcome, EndReason reason)
        {
            _events.Add(new EndEvent(_now, outcome, reason));
            var stats = _units
                .Select(u => new UnitBattleStats(u.Id, u.DamageDealt, u.DamageTaken, Math.Max(0, u.Hp)))
                .ToArray();
            return new BattleResult(
                outcome, reason, _now, _events.AsReadOnly(), Array.AsReadOnly(stats));
        }
    }
}
