using System;
using System.Collections.Generic;
using System.Linq;

namespace IdleRpg.Core;

/// <summary>Rules that some Sorcerer spells need beyond the common effects.</summary>
internal sealed partial class Battle
{
    private readonly List<(BattleUnit Corpse, int DurationMs)> _rising = new List<(BattleUnit, int)>();

    /// <summary>Circles placed one after another, each where it reaches the most enemies not yet reached.</summary>
    private CastAim? SeveralCircles(
        BattleUnit caster, TargetingDef targeting, List<BattleUnit> candidates, int count)
    {
        var centers = _board.Cells().Where(c => c.DistanceTo(caster.Cell) <= targeting.Range).ToList();
        var cells = new List<HexCell>();
        var left = candidates.ToList();
        var facing = caster.Facing;
        for (var i = 0; i < count && left.Count > 0; i++)
        {
            HexCell? best = null;
            var most = 0;
            foreach (var center in centers)
            {
                var reached = left.Count(u => u.Cell.DistanceTo(center) <= targeting.Shape.Radius);
                if (reached > most)
                {
                    most = reached;
                    best = center;
                }
            }

            if (best is not { } chosen)
            {
                break;
            }

            if (i == 0 && chosen != caster.Cell)
            {
                facing = caster.Cell.DirectionTo(chosen);
            }

            var circle = HexShapes.Circle(_board, chosen, targeting.Shape.Radius);
            cells.AddRange(circle.Where(c => !cells.Contains(c)));
            left.RemoveAll(u => circle.Contains(u.Cell));
        }

        return cells.Count == 0 ? null : AreaCast(cells, candidates, facing);
    }

    private void QueueRaised(BattleUnit caster, EquippedSkill skill, IReadOnlyList<BattleUnit> targets)
    {
        if (skill.Def.Trait(SkillTrait.RaiseOnKill) is { } raise)
        {
            _rising.AddRange(targets.Where(t => t.Side != caster.Side && t.Hp <= 0).Select(t => (t, raise.Value)));
        }
    }

    // The corpse gets up where it fell, on the other side, with its body's strength but no skills.
    private void RaiseTheFallen()
    {
        foreach (var (corpse, durationMs) in _rising)
        {
            if (!_board.IsFree(corpse.Cell))
            {
                continue;
            }

            var spec = corpse.Spec with
            {
                Side = Side.Player,
                Tags = corpse.Spec.Tags.Append(UnitTag.Summon).ToArray(),
                Skills = Array.Empty<EquippedSkill>(),
                Gauges = Array.Empty<EquippedGauge>(),
                StartCell = null,
                StartHp = null,
                StartMp = null,
            };
            var unit = new BattleUnit(_units.Count + 1, spec) { ExpiresAt = _now + durationMs };
            _units.Add(unit);
            Place(unit, corpse.Cell);
            _events.Add(SpawnOf(unit));
        }

        _rising.Clear();
    }

    internal void StopTime(BattleUnit caster, int durationMs, int bossDurationMs)
    {
        foreach (var unit in Enemies(caster).ToList())
        {
            var duration = unit.IsBoss ? bossDurationMs : durationMs;

            // Stopping a stopped unit only adds what reaches further than before.
            var added = duration - unit.FreezeLeft(_now);
            if (added <= 0)
            {
                continue;
            }

            unit.FrozenUntil = _now + duration;
            for (var i = 0; i < unit.Statuses.Count; i++)
            {
                unit.Statuses[i] = unit.Statuses[i] with { ExpiresAt = unit.Statuses[i].ExpiresAt + added };
            }

            for (var i = 0; i < unit.Modifiers.Count; i++)
            {
                if (!unit.Modifiers[i].Permanent)
                {
                    unit.Modifiers[i] = unit.Modifiers[i] with { ExpiresAt = unit.Modifiers[i].ExpiresAt + added };
                }
            }

            for (var i = 0; i < unit.SkillReadyAt.Length; i++)
            {
                unit.SkillReadyAt[i] = Math.Max(unit.SkillReadyAt[i], _now) + added;
            }

            unit.NextAttackAt = Math.Max(unit.NextAttackAt, _now) + added;
            unit.BusyUntil = Math.Max(unit.BusyUntil, _now) + added;
            if (unit.Casting is { } cast)
            {
                unit.Casting = cast with { ResolveAt = cast.ResolveAt + added };
            }
        }
    }
}
