using System;
using System.Collections.Generic;
using System.Linq;

namespace IdleRpg.Core;

/// <summary>One part of a damage share, with what put it there.</summary>
public sealed record ProbeBonus(string SourceId, int ValueBp);

/// <summary>
/// One blow as the fight would work it out. The steps are at the top of the damage roll, not a critical;
/// Low and High are the ends of the roll, Crit the top of the roll as a critical. A periodic one is the
/// damage over its whole time and does not roll.
/// </summary>
public sealed record ProbeStrike(
    string SourceId, bool OffHand, bool Periodic, int HitChanceBp, int CritChanceBp, AtkType Type,
    DamageSteps Steps, int Low, int High, int Crit, IReadOnlyList<ProbeBonus> Dealt,
    IReadOnlyList<ProbeBonus> Taken)
{
    /// <summary>What the fight's own passives add to the attack the blow was made with.</summary>
    public IReadOnlyList<ProbeBonus> AtkFlat { get; init; } = Array.Empty<ProbeBonus>();

    public IReadOnlyList<ProbeBonus> AtkPercent { get; init; } = Array.Empty<ProbeBonus>();

    public IReadOnlyList<ProbeBonus> CritChance { get; init; } = Array.Empty<ProbeBonus>();

    public IReadOnlyList<ProbeBonus> CritDamage { get; init; } = Array.Empty<ProbeBonus>();
}

/// <summary>A unit as it stands when the fight starts, after its passives.</summary>
public sealed record ProbeUnit(int MaxHp, int Shield, int EvasionBp, int Armor, int MagicResist);

/// <summary>WaitMs is the time to the next use: the attack interval, or the skill's cooldown.</summary>
public sealed record ProbeResult(
    IReadOnlyList<ProbeStrike> Strikes, ProbeUnit Attacker, ProbeUnit Target, int WaitMs);

/// <summary>
/// Tries one attack or skill of one unit on another and tells what each blow comes to, with the fight's own
/// code and no dice. Triggers stay quiet: what only sometimes happens is for the caller to ask about.
/// </summary>
public static class DamageProbe
{
    /// <param name="input">Its first unit strikes its second; both need a start cell.</param>
    /// <param name="skillId">The active skill to use; null for the basic attack.</param>
    /// <param name="assume">Take every "only while" of a passive or an item as holding.</param>
    public static ProbeResult Run(BattleInput input, string? skillId, bool assume = false) =>
        new Battle(input).Probe(skillId, assume);
}

internal sealed partial class Battle
{
    private List<ProbeStrike>? _probe;
    private int _probeHitBp;

    public ProbeResult Probe(string? skillId, bool assume)
    {
        _probe = new List<ProbeStrike>();
        PlaceStartingUnits();
        var attacker = _units.First(u => ReferenceEquals(u.Spec, _input.Units[0]));
        var target = _units.First(u => ReferenceEquals(u.Spec, _input.Units[1]));
        attacker.Target = target;
        var (from, to) = (Standing(attacker), Standing(target));
        if (assume)
        {
            attacker.Holds = target.Holds = _ => true;
        }

        int wait;
        if (skillId is null)
        {
            wait = AttackInterval(attacker);
            BasicAttack(attacker, target);
        }
        else
        {
            var skill = attacker.Spec.Skills.First(s => s.Def.Id == skillId && s.Def.Kind == SkillKind.Active);
            var self = skill.Def.Targeting?.Affects == Affects.Self;
            var on = self ? attacker : target;
            var facing = attacker.Cell.DirectionTo(target.Cell);
            wait = Hastened(attacker, skill.Def.CooldownAt(skill.Level));
            Release(attacker, skill, new CastAim(on, new[] { on }, new[] { on.Cell }, facing));
            foreach (var area in _areas.ToList())
            {
                StrikeWithArea(area, target);
            }

            foreach (var effect in target.OverTimes.Where(o => o.Kind == OverTimeKind.Damage).ToList())
            {
                DamageOverTime(effect, target, effect.Total);
            }
        }

        return new ProbeResult(_probe, from, to, wait);
    }

    private ProbeUnit Standing(BattleUnit unit) => new ProbeUnit(
        unit.MaxHp, unit.Shields.Sum(s => s.Amount),
        Math.Min(_config.EvasionCapBp, unit.Stats.EvasionBp + unit.Sum(Stat.Evasion)),
        Defense(unit, AtkType.P), Defense(unit, AtkType.M));

    private void Note(
        BattleUnit unit, BattleUnit target, SkillDef? skill, string sourceId, TagSet tags, AtkType type,
        string? element, int hitBp, int critBp, int lowest, Func<(bool Crit, int Variance), DamageSteps> sum)
    {
        var steps = sum((false, _config.VarianceMaxBp));
        var dealt = Parts(unit, Stat.DamageDealt, tags);
        if (skill != null)
        {
            foreach (var tag in skill.Tags)
            {
                dealt.AddRange(Parts(unit, ElementStat(tag), tags));
            }
        }

        _probe!.Add(new ProbeStrike(
            sourceId, _hand == 2, false, Math.Max(0, Math.Min(Bp.One, hitBp)), Math.Max(0, Math.Min(Bp.One, critBp)),
            type, steps, sum((false, lowest)).Result, steps.Result, sum((true, _config.VarianceMaxBp)).Result, dealt,
            Parts(target, Stat.DamageTaken, tags))
        {
            AtkFlat = Parts(unit, type == AtkType.P ? Stat.FlatPAtk : Stat.FlatMAtk, tags),
            AtkPercent = Parts(unit, type == AtkType.P ? Stat.PAtk : Stat.MAtk, tags),
            CritChance = Parts(unit, Stat.CritChance, tags),
            CritDamage = Parts(unit, Stat.CritDamage, tags),
        });
    }

    private void NotePeriodic(ActiveOverTime effect, BattleUnit target, int amount, int defense, string sourceId)
    {
        var source = effect.Source;
        var steps = DamageFormula.Explain(
            _config, amount, Bp.One, effect.DamageDealtBp + source.Filtered(Stat.DamageDealt, effect.Tags),
            target.Sum(Stat.DamageTaken) + target.Filtered(Stat.DamageTaken, effect.Tags), false, 0, Bp.One, defense);
        _probe!.Add(new ProbeStrike(
            sourceId, false, true, Bp.One, 0, effect.AtkType, steps, steps.Result, steps.Result, steps.Result,
            Parts(source, Stat.DamageDealt, effect.Tags), Parts(target, Stat.DamageTaken, effect.Tags)));
    }

    // The same modifiers Sum and Filtered count, kept apart by where each came from.
    private static List<ProbeBonus> Parts(BattleUnit unit, string stat, TagSet tags) =>
        unit.Modifiers.Where(m => m.Stat == stat).Select(m => (m.SourceId, m.ValueBp))
            .Concat(unit.Conditional
                .Where(m => m.Stat == stat && unit.Active(m.While) && (m.Filter is null || m.Filter.Matches(tags)))
                .Select(m => (m.SourceId, m.ValueBp)))
            .Select(m => new ProbeBonus(m.SourceId, m.ValueBp))
            .ToList();
}
