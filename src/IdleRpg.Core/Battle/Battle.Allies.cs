using System;
using System.Collections.Generic;
using System.Linq;

namespace IdleRpg.Core;

/// <summary>
/// Who on the player side gets a buff, a shield or a heal (docs/character/04, "เลือกคนรับ"). Enemies
/// choose as they always have, and so does a character with nobody beside it.
/// </summary>
internal sealed partial class Battle
{
    /// <summary>
    /// Whether there is a choice to make: a player unit that has, or has had, a companion, a summon or
    /// another character beside it.
    /// </summary>
    private bool ChoosesAllies(BattleUnit caster)
    {
        if (caster.Side != Side.Player)
        {
            return false;
        }

        var players = 0;
        for (var i = 0; i < _units.Count; i++)
        {
            if (_units[i].Side == Side.Player && ++players > 1)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>What the skill does for a friend: as its data says, else as its effects show.</summary>
    private static BuffPurpose? PurposeOf(SkillDef skill)
    {
        if (skill.Purpose is { } said)
        {
            return said;
        }

        if (skill.Category == SkillCategory.Heal || skill.Effects.Any(e => e is HealEffect
            || e is OverTimeEffect { Kind: OverTimeKind.Heal }))
        {
            return BuffPurpose.Heal;
        }

        if (skill.Effects.Any(e => e is ShieldEffect
            || e is ModifierEffect m && m.Target != Affects.Enemies && Protects(m.Stat)))
        {
            return BuffPurpose.Protect;
        }

        return skill.Effects.Any(e => e is ModifierEffect m && m.Target != Affects.Enemies && Strengthens(m.Stat))
            ? BuffPurpose.Damage
            : (BuffPurpose?)null;
    }

    private static bool Protects(string stat) =>
        stat is Stat.DamageTaken or Stat.Evasion or Stat.HitTaken or Stat.Armor or Stat.MagicResist
            or Stat.StatusResist or Stat.DeathWard or Stat.Undying or Stat.Reflect or Stat.FirstHitTaken
            or Stat.AreaTaken or Stat.CritTaken;

    private static bool Strengthens(string stat) =>
        stat is Stat.DamageDealt or Stat.PAtk or Stat.MAtk or Stat.Accuracy or Stat.CritChance
            or Stat.CritDamage or Stat.AttackSpeed or Stat.SkillSpeed
        || stat.StartsWith(Stat.ElementDamage, StringComparison.Ordinal);

    /// <summary>Negative when <paramref name="a"/> should get it before <paramref name="b"/>.</summary>
    private int CompareAllies(
        BattleUnit caster, BuffPurpose purpose, string sourceId, BattleUnit a, BattleUnit b)
    {
        var order = purpose switch
        {
            BuffPurpose.Damage => CompareForDamage(caster, sourceId, a, b),
            BuffPurpose.Protect => CompareForProtection(caster, sourceId, a, b),
            _ => CompareForHealing(caster, sourceId, a, b),
        };

        return order != 0 ? order : a.Id.CompareTo(b.Id);
    }

    // Whoever does not have it yet, then who has dealt the most of late, then who hits hardest.
    private int CompareForDamage(BattleUnit caster, string sourceId, BattleUnit a, BattleUnit b)
    {
        var order = Holds(a, caster, sourceId).CompareTo(Holds(b, caster, sourceId));
        if (order != 0)
        {
            return order;
        }

        var since = _now - _config.SkillConditions.DamageWindowMs;
        order = b.DamageSince(since).CompareTo(a.DamageSince(since));
        return order != 0 ? order : HigherAtk(b).CompareTo(HigherAtk(a));
    }

    // Who a big skill is aimed at, then a character low on HP, then whoever is worst off.
    private int CompareForProtection(BattleUnit caster, string sourceId, BattleUnit a, BattleUnit b)
    {
        var order = Holds(a, caster, sourceId).CompareTo(Holds(b, caster, sourceId));
        if (order != 0)
        {
            return order;
        }

        order = Threatened(b).CompareTo(Threatened(a));
        if (order != 0)
        {
            return order;
        }

        order = LowCharacter(b).CompareTo(LowCharacter(a));
        return order != 0 ? order : CompareHp(a, b);
    }

    // A character low on HP before anyone else: a companion that falls comes back.
    private int CompareForHealing(BattleUnit caster, string sourceId, BattleUnit a, BattleUnit b)
    {
        var order = LowCharacter(b).CompareTo(LowCharacter(a));
        if (order != 0)
        {
            return order;
        }

        order = Holds(a, caster, sourceId).CompareTo(Holds(b, caster, sourceId));
        if (order != 0)
        {
            return order;
        }

        order = CompareHp(a, b);
        return order != 0 ? order : b.IsCharacter.CompareTo(a.IsCharacter);
    }

    // The lower share of HP first, compared without division, then the lower HP.
    private static int CompareHp(BattleUnit a, BattleUnit b)
    {
        var order = ((long)a.Hp * b.MaxHp).CompareTo((long)b.Hp * a.MaxHp);
        return order != 0 ? order : a.Hp.CompareTo(b.Hp);
    }

    private bool LowCharacter(BattleUnit unit) =>
        unit.IsCharacter && (long)unit.Hp * Bp.One < (long)unit.MaxHp * _config.SkillConditions.AllyHpBelowBp;

    // The same skill from the same caster is still on it.
    private static bool Holds(BattleUnit unit, BattleUnit caster, string sourceId) =>
        unit.Modifiers.Any(m => m.CasterId == caster.Id && m.SourceId == sourceId)
        || unit.Shields.Any(s => s.CasterId == caster.Id && s.SourceId == sourceId)
        || unit.OverTimes.Any(o => o.Source == caster && o.SourceId == sourceId);

    /// <summary>The units in the order they should get it.</summary>
    private List<BattleUnit> Ranked(
        BattleUnit caster, BuffPurpose purpose, string sourceId, IEnumerable<BattleUnit> units)
    {
        var ranked = units.ToList();
        ranked.Sort((a, b) => CompareAllies(caster, purpose, sourceId, a, b));
        return ranked;
    }

    /// <summary>
    /// Whether this unit is reason enough to spend a heal, a shield or a protection meant for one ally. A
    /// companion is not: it comes back by itself, and the turn is better spent attacking. It can still get
    /// one as an extra target, from an area, or when the player's own condition asks.
    /// </summary>
    private static bool WorthATurn(BattleUnit unit) => unit.IsCharacter;

    // The candidates of a skill aimed at one ally, without those not worth the turn.
    private List<BattleUnit> WorthHelping(EquippedSkill skill, BuffPurpose? purpose, List<BattleUnit> candidates) =>
        purpose is BuffPurpose.Heal or BuffPurpose.Protect
            && skill.Conditions is null
            && skill.Def.Targeting!.Shape.Type == ShapeType.Single
            && skill.Def.Targeting.RequiresTag != UnitTag.Companion
                ? candidates.Where(WorthATurn).ToList()
                : candidates;

    /// <summary>The friend a heal that names nobody goes to.</summary>
    private BattleUnit HealFirst(BattleUnit caster, string sourceId) =>
        ChoosesAllies(caster)
            ? Ranked(caster, BuffPurpose.Heal, sourceId, Friends(caster))[0]
            : Weakest(caster);
}
