using System;
using System.Collections.Generic;
using System.Linq;

namespace IdleRpg.Core;

/// <summary>Cleric tiers: Overheal, Channel Divinity and Shepherd.</summary>
internal sealed partial class Battle
{
    private const string OverhealSource = "overheal";

    private static readonly IReadOnlyList<SkillTrait> NoTraits = Array.Empty<SkillTrait>();

    /// <summary>Set while a channel is being spent, whose own work does not refill it.</summary>
    private bool _channeling;

    private static int OverhealCap(BattleUnit target, (TierPassiveDef Def, int Tier) overheal) =>
        (int)Bp.Mul(target.MaxHp, overheal.Def.ValueBp[overheal.Tier - 1]);

    private static int OverhealCap(BattleUnit caster, BattleUnit target, (TierPassiveDef Def, int Tier) overheal) =>
        OverhealCap(target, overheal) + (int)Bp.Mul(target.MaxHp, caster.Sum(Stat.OverhealCap));

    // Healing that does not fit becomes a shield, up to the cap.
    private void Overheal(BattleUnit caster, BattleUnit target, int excess)
    {
        if (excess <= 0 || caster.Passive("overheal") is not { } overheal)
        {
            return;
        }

        var held = target.Shields
            .Where(s => s.CasterId == caster.Id && s.SourceId == OverhealSource)
            .Sum(s => s.Amount);
        AddOverhealShield(caster, target, Math.Min(OverhealCap(caster, target, overheal), held + excess), overheal);
    }

    private void StartShield(BattleUnit unit)
    {
        if (unit.Passive("startShield") is { } start && unit.Passive("overheal") is { } overheal)
        {
            var amount = (int)Bp.Mul(OverhealCap(unit, unit, overheal), start.Def.Param("capShareBp"));
            AddOverhealShield(unit, unit, amount, overheal);
        }
    }

    private void AddOverhealShield(
        BattleUnit caster, BattleUnit target, int amount, (TierPassiveDef Def, int Tier) overheal)
    {
        var duration = caster.Passive("lastingShield") is not null
            ? _config.MaxDurationMs
            : overheal.Def.Param("durationMs");
        AddShield(caster, target, OverhealSource, amount, duration, NoTraits);
    }

    private void CountChannel(BattleUnit unit, int amount)
    {
        if (_channeling || amount <= 0)
        {
            return;
        }

        for (var i = 0; i < unit.Spec.Gauges.Count; i++)
        {
            var gauge = unit.Spec.Gauges[i];
            if (gauge.Def.CountsOn != GaugeCount.HealAndDamage)
            {
                continue;
            }

            var full = Full(unit, gauge);
            if (unit.GaugeValues[i] < full)
            {
                unit.GaugeValues[i] = Math.Min(full, unit.GaugeValues[i] + amount);
                _events.Add(new GaugeChangeEvent(_now, unit.Id, gauge.Def.Id, unit.GaugeValues[i], full));
            }
        }
    }

    // A full channel is held until one of its uses wants it.
    private void SpendFullChannels()
    {
        foreach (var unit in _units)
        {
            for (var i = 0; i < unit.Spec.Gauges.Count && unit.Alive; i++)
            {
                var gauge = unit.Spec.Gauges[i];
                if (gauge.Def.CountsOn == GaugeCount.HealAndDamage && unit.GaugeValues[i] >= Full(unit, gauge))
                {
                    _channeling = true;
                    TrySpend(unit, i, null);
                    _channeling = false;
                }
            }
        }
    }

    private int ShepherdBp(BattleUnit unit)
    {
        if (!unit.Spec.Tags.Any(t => t is UnitTag.Companion or UnitTag.Summon))
        {
            return 0;
        }

        var best = 0;
        foreach (var other in _units)
        {
            if (other.Alive && other.Side == unit.Side && other.Passive("shepherd") is { } shepherd)
            {
                best = Math.Max(best, shepherd.Def.Param("allyBp"));
            }
        }

        return best;
    }

    /// <summary>Healing bonus from class mechanics, on top of the unit's healing power.</summary>
    internal int ClassHealBp(BattleUnit unit) => ShepherdBp(unit) + HarmonyBp(unit) + SongBp(unit, HealSong);

    private IEnumerable<BattleUnit> Friends(BattleUnit unit) => _units.Where(u => u.Alive && u.Side == unit.Side);

    internal bool FriendHurt(BattleUnit unit, int radius, int hpBelowBp) =>
        Friends(unit).Any(f => f.Cell.DistanceTo(unit.Cell) <= radius
            && (long)f.Hp * Bp.One < (long)f.MaxHp * hpBelowBp);

    internal void HealAround(BattleUnit unit, int radius, int skillBp, string sourceId)
    {
        var amount = (int)Bp.Mul(Bp.Mul(unit.Atk(AtkType.M), skillBp), Bp.One + unit.HealPowerBp + ClassHealBp(unit));
        foreach (var friend in Friends(unit).Where(f => f.Cell.DistanceTo(unit.Cell) <= radius).ToList())
        {
            Heal(unit, friend, sourceId, amount);
        }
    }

    /// <summary>The enemy around which the most enemies stand, and how many that is.</summary>
    internal (BattleUnit? Centre, int Count) Crowd(BattleUnit unit, int radius)
    {
        BattleUnit? best = null;
        var most = 0;
        foreach (var enemy in Enemies(unit))
        {
            var count = Enemies(unit).Count(e => e.Cell.DistanceTo(enemy.Cell) <= radius);
            if (count > most)
            {
                best = enemy;
                most = count;
            }
        }

        return (best, most);
    }

    internal int LivingEnemies(BattleUnit unit) => Enemies(unit).Count();

    internal void Burst(BattleUnit unit, HexCell centre, int radius, int skillBp, string sourceId)
    {
        var action = _action;
        _action = null;
        foreach (var target in Enemies(unit).Where(e => e.Cell.DistanceTo(centre) <= radius).ToList())
        {
            _blast = true;
            Strike(unit, target, AtkType.M, skillBp, sourceId, neverMiss: true);
            _blast = false;
        }

        _action = action;
    }

    internal bool EnemyCastingBig(BattleUnit unit) =>
        Enemies(unit).Any(e => e.Casting?.Skill.Def.IsBig == true);

    // The one a big skill is aimed at, else whoever is worst off.
    internal void ShieldThreatened(BattleUnit unit, int skillBp, int durationMs, string sourceId)
    {
        var target = ChoosesAllies(unit)
            ? Ranked(unit, BuffPurpose.Protect, sourceId, Friends(unit).Where(WorthATurn))[0]
            : Enemies(unit)
                .Where(e => e.Casting?.Skill.Def.IsBig == true)
                .Select(e => e.Casting!.Aim.Primary)
                .FirstOrDefault(p => p is { Alive: true } && p.Side == unit.Side)
                ?? Weakest(unit);
        AddShield(unit, target, sourceId, (int)Bp.Mul(unit.Atk(AtkType.M), skillBp), durationMs, NoTraits);
    }

    /// <summary>The friend with the lowest share of HP left, ties by id.</summary>
    private BattleUnit Weakest(BattleUnit unit)
    {
        var weakest = unit;
        foreach (var friend in Friends(unit))
        {
            if ((long)friend.Hp * weakest.MaxHp < (long)weakest.Hp * friend.MaxHp)
            {
                weakest = friend;
            }
        }

        return weakest;
    }
}
