using System;
using System.Collections.Generic;
using System.Linq;

namespace IdleRpg.Core;

/// <summary>A summoned unit's own rule of attack.</summary>
internal sealed class SummonState
{
    public SummonState(BattleUnit owner, EquippedSkill skill, SummonEffect effect)
    {
        Owner = owner;
        Skill = skill;
        Effect = effect;
    }

    public BattleUnit Owner { get; }

    public EquippedSkill Skill { get; }

    public SummonEffect Effect { get; }

    /// <summary>Enemies already struck by a once-per-enemy summon. Never iterated.</summary>
    public HashSet<int> Struck { get; } = new HashSet<int>();

    public int StrikeBp
    {
        get
        {
            var total = Effect.Total.At(Skill.Level);
            return Effect.OncePerEnemy
                ? total
                : total / Math.Max(1, Effect.DurationMs / Math.Max(1, Effect.IntervalMs));
        }
    }
}

/// <summary>A summon without a body: it takes no cell and cannot be attacked.</summary>
internal sealed class Sentinel
{
    public Sentinel(SummonState state, int nextAt, int expiresAt)
    {
        State = state;
        NextAt = nextAt;
        ExpiresAt = expiresAt;
    }

    public SummonState State { get; }

    public int NextAt { get; set; }

    public int ExpiresAt { get; }
}

/// <summary>Rules that some Cleric skills need beyond the common effects.</summary>
internal sealed partial class Battle
{
    private readonly List<Sentinel> _sentinels = new List<Sentinel>();

    private readonly List<SummonState> _summoning = new List<SummonState>();

    internal bool HasSummon(BattleUnit owner, string skillId) =>
        _sentinels.Any(s => s.State.Owner == owner && s.State.Skill.Def.Id == skillId)
        || _summoning.Any(s => s.Owner == owner && s.Skill.Def.Id == skillId)
        || _units.Any(u => u.Alive && u.Summon is { } state && state.Owner == owner && state.Skill.Def.Id == skillId);

    // Units join after everyone has acted, so the turn order is not disturbed.
    internal void QueueSummon(BattleUnit owner, EquippedSkill skill, SummonEffect effect)
    {
        for (var i = 0; i < effect.Count; i++)
        {
            var state = new SummonState(owner, skill, effect);
            if (effect.HpShareBp > 0)
            {
                _summoning.Add(state);
            }
            else
            {
                _sentinels.Add(new Sentinel(state, _now + effect.IntervalMs, _now + effect.DurationMs));
            }
        }
    }

    private void PlaceSummons()
    {
        foreach (var state in _summoning)
        {
            if (SummonCell(state) is not { } cell)
            {
                continue;
            }

            var owner = state.Owner;
            var hp = (int)Math.Max(1, Bp.Mul(owner.MaxHp, state.Effect.HpShareBp));
            var spec = new UnitSpec(
                owner.Side, state.Effect.UnitId,
                owner.Stats with
                {
                    MaxHp = hp, AttackRange = state.Effect.Range,
                    PAtk = owner.Atk(AtkType.P), MAtk = owner.Atk(AtkType.M),
                },
                Behavior.Frontline, AtkType.M, new[] { UnitTag.Summon });
            var unit = new BattleUnit(_units.Count + 1, spec)
            {
                Summon = state,
                ExpiresAt = _now + state.Effect.DurationMs,
            };
            _units.Add(unit);
            Place(unit, cell);
            _events.Add(SpawnOf(unit));
        }

        _summoning.Clear();
    }

    // A summon that walks starts in front, near the enemy; one that stands guards the back.
    private HexCell? SummonCell(SummonState state)
    {
        var owner = state.Owner;
        var enemies = Enemies(owner).Select(e => e.Cell).ToList();
        int Nearest(HexCell cell) => enemies.Count == 0 ? 0 : enemies.Min(e => e.DistanceTo(cell));
        var free = _board.Cells().Where(c => _board.IsFree(c));
        var wanted = state.Effect.Moves
            ? free.Where(c => c.DistanceTo(owner.Cell) <= 4).OrderBy(Nearest).ThenBy(c => c.DistanceTo(owner.Cell))
            : free.OrderBy(c => c.DistanceTo(owner.Cell)).ThenByDescending(Nearest);
        return wanted.Cast<HexCell?>().FirstOrDefault();
    }

    private void SummonAct(BattleUnit unit, BattleUnit? target)
    {
        var state = unit.Summon!;
        if (state.Effect.OncePerEnemy)
        {
            foreach (var enemy in Enemies(unit)
                .Where(e => e.Cell.DistanceTo(unit.Cell) <= state.Effect.Range && !state.Struck.Contains(e.Id))
                .ToList())
            {
                state.Struck.Add(enemy.Id);
                SummonStrike(state, unit, enemy);
            }

            return;
        }

        if (state.Effect.Moves && TryLeaveHazard(unit, target))
        {
            return;
        }

        if (target is null)
        {
            return;
        }

        if (state.Effect.Moves)
        {
            target = LeaveBlockedTarget(unit, target);
        }

        if (unit.Cell.DistanceTo(target.Cell) > unit.Stats.AttackRange)
        {
            if (state.Effect.Moves)
            {
                Approach(unit, target);
            }

            return;
        }

        if (unit.NextAttackAt <= _now)
        {
            unit.Facing = unit.Cell.DirectionTo(target.Cell);
            unit.NextAttackAt = _now + state.Effect.IntervalMs;
            _events.Add(new BasicAttackEvent(_now, unit.Id, target.Id, unit.Facing));
            SummonStrike(state, unit, target);
        }
    }

    private void SummonStrike(SummonState state, BattleUnit attacker, BattleUnit target)
    {
        // A body gets Shepherd through its tag; a bodiless one through its owner's side here.
        var bonus = attacker == state.Owner ? SummonBonusBp(state.Owner) : 0;
        _summonStrike = true;
        Strike(
            attacker, target, state.Effect.StatsFrom == "casterMax" ? AtkType.Max : AtkType.M, state.StrikeBp, state.Skill.Def.Id,
            damageDealtBp: bonus + state.Skill.SynergyBp);
        _summonStrike = false;
    }

    private int SummonBonusBp(BattleUnit owner)
    {
        var best = 0;
        foreach (var other in _units)
        {
            if (other.Alive && other.Side == owner.Side && other.Passive("shepherd") is { } shepherd)
            {
                best = Math.Max(best, shepherd.Def.Param("allyBp"));
            }
        }

        return best;
    }

    private void TickSentinels()
    {
        for (var i = 0; i < _sentinels.Count; i++)
        {
            var sentinel = _sentinels[i];
            var owner = sentinel.State.Owner;
            if (!owner.Alive || sentinel.ExpiresAt < _now)
            {
                _sentinels.RemoveAt(i--);
                continue;
            }

            if (sentinel.NextAt > _now)
            {
                continue;
            }

            sentinel.NextAt += sentinel.State.Effect.IntervalMs;
            var target = Enemies(owner)
                .Where(e => !e.HasStatus(StatusId.Stealth)
                    && e.Cell.DistanceTo(owner.Cell) <= sentinel.State.Effect.Range)
                .OrderBy(e => e.Cell.DistanceTo(owner.Cell)).ThenBy(e => e.Id)
                .FirstOrDefault();
            if (target is not null)
            {
                SummonStrike(sentinel.State, owner, target);
            }
        }
    }

    private AreaZone Follow(AreaZone area)
    {
        if (!area.Caster.Alive)
        {
            return area with { Cells = Array.Empty<HexCell>() };
        }

        var cells = HexShapes.Circle(_board, area.Caster.Cell, area.Skill.Def.Targeting!.Shape.Radius);
        if (cells.SequenceEqual(area.Cells))
        {
            return area;
        }

        _events.Add(new AreaCreateEvent(
            _now, area.Caster.Id, area.Skill.Def.Id, area.Id, cells, area.ExpiresAt - _now));
        return area with { Cells = cells };
    }

    // A ward holds its owner at 1 HP through one deadly hit, and is used up.
    private static bool SpendDeathWard(BattleUnit target, int damage) =>
        damage >= target.Hp && target.Hp > 0 && target.Modifiers.RemoveAll(m => m.Stat == Stat.DeathWard) > 0;

    // Checked before a death counts, and so before the fight can be lost.
    private bool TryRevive(BattleUnit fallen)
    {
        if (fallen.Spec.Tags.Contains(UnitTag.Summon))
        {
            return false;
        }

        foreach (var healer in _units)
        {
            if (healer.Side != fallen.Side || healer.ReviveUsed || (healer != fallen && !healer.Alive))
            {
                continue;
            }

            foreach (var skill in healer.Spec.Skills)
            {
                var rule = skill.Def.Effects.OfType<CustomEffect>()
                    .FirstOrDefault(e => e.Handler == ReviveHandler.Name);
                if (rule is null
                    // A companion comes back by itself; the one revival waits for a character.
                    || (fallen.Side == Side.Player && fallen.Spec.Tags.Contains(UnitTag.Companion)
                        && skill.Conditions is null)
                    || healer.Cell.DistanceTo(fallen.Cell) > skill.Def.Targeting!.Range)
                {
                    continue;
                }

                var context = new EffectContext(this, healer, fallen, skill, new[] { fallen.Cell });
                var bp = context.Param(rule, "hpBp") + context.Param(rule, "perLevelBp") * (skill.Level - 1);
                healer.ReviveUsed = true;
                CancelCast(fallen, CastInterruptReason.Death);

                // It gets up free of what was on it.
                fallen.Statuses.Clear();
                fallen.OverTimes.Clear();
                fallen.Hp = (int)Math.Max(1, Bp.Mul(fallen.MaxHp, bp));
                var tags = EffectTags(healer, skill.Def.Id, "skill");
                _events.Add(new CastEvent(
                    _now, healer.Id, skill.Def.Id, fallen.Id, healer.Facing, new[] { fallen.Cell }) { Tags = tags });
                _events.Add(new HealEvent(_now, healer.Id, fallen.Id, skill.Def.Id, fallen.Hp, fallen.Hp)
                {
                    Offered = fallen.Hp,
                    Tags = tags,
                });
                if (Listening(healer, fallen))
                {
                    Raise(healer, fallen, OnCast, tags);
                    Raise(healer, fallen, OnHealed, tags);
                }
                return true;
            }
        }

        return false;
    }

    internal void CutMaxHp(BattleUnit caster, BattleUnit target, string sourceId, int bp)
    {
        if (target.Modifiers.Any(m => m.SourceId == sourceId && m.Stat == Stat.MaxHp))
        {
            return;
        }

        AddModifier(caster, target, sourceId, Stat.MaxHp, -bp, null);
        target.MaxHp = (int)Math.Max(1, Bp.Mul(target.Stats.MaxHp, Bp.One + target.Sum(Stat.MaxHp)));
        target.Hp = Math.Min(target.Hp, target.MaxHp);
    }

    internal void MassHeal(BattleUnit caster, BattleUnit target, string sourceId)
    {
        Heal(caster, target, sourceId, target.MaxHp - target.Hp);
        if (caster.Passive("overheal") is { } overheal)
        {
            AddOverhealShield(caster, target, OverhealCap(caster, target, overheal), overheal);
        }
    }

    internal bool AnyOtherSkillCooling(BattleUnit unit, string skillId) =>
        unit.Spec.Skills
            .Select((skill, index) => (skill.Def, index))
            .Any(x => x.Def.Id != skillId && x.Def.Kind == SkillKind.Active && unit.SkillReadyAt[x.index] > _now);

    internal void ResetOtherCooldowns(BattleUnit unit, string skillId)
    {
        for (var i = 0; i < unit.Spec.Skills.Count; i++)
        {
            if (unit.Spec.Skills[i].Def.Id != skillId)
            {
                unit.SkillReadyAt[i] = _now;
            }
        }
    }

    // What an awake adds after a heal lands.
    internal void AfterHeal(BattleUnit caster, BattleUnit target, EquippedSkill skill)
    {
        if (skill.Def.Trait(SkillTrait.CleanseTarget) is { } cleanse)
        {
            Cleanse(target, cleanse.Value);
        }

        if (skill.Def.Trait(SkillTrait.SmiteAfterHeal) is { } smite)
        {
            var enemy = Enemies(caster)
                .Where(e => !e.HasStatus(StatusId.Stealth))
                .OrderBy(e => e.Cell.DistanceTo(caster.Cell)).ThenBy(e => e.Id)
                .FirstOrDefault();
            if (enemy is not null)
            {
                Strike(caster, enemy, AtkType.M, smite.Value, skill.Def.Id, neverMiss: true);
            }
        }
    }

    /// <summary>A cast bought with HP hits harder; a caster low on HP keeps it and hits as usual.</summary>
    private void PayHpForDamage(BattleUnit unit, SkillDef skill, GaugeAction action)
    {
        if (skill.Trait(SkillTrait.HpForDamage) is not { } trade
            || (long)unit.Hp * Bp.One < (long)unit.MaxHp * trade.FloorBp)
        {
            return;
        }

        var cost = (int)Math.Max(1, Bp.Mul(unit.MaxHp, trade.CostBp));
        if (unit.Hp <= cost)
        {
            return;
        }

        unit.Hp -= cost;
        action.DamageBonusBp += trade.Value;
        if (Listening(unit, unit))
        {
            Raise(unit, null, OnHpPaid, EffectTags(unit, skill.Id, "skill"));
        }
    }

    private void CastStartingSkills()
    {
        foreach (var unit in _units.ToList())
        {
            foreach (var skill in unit.Spec.Skills.Where(s => s.Def.Trait(SkillTrait.CastAtStart) is not null))
            {
                if (Aim(unit, skill, checkConditions: false) is { } aim)
                {
                    Release(unit, skill, aim);
                    unit.BusyUntil = 0;
                }
            }
        }
    }
}
