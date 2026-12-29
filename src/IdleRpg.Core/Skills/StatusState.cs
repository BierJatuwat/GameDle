using System.Collections.Generic;

namespace IdleRpg.Core;

/// <summary>One application of a status. The unit has the status while any application remains.</summary>
internal sealed record ActiveStatus(StatusId Status, int ValueBp, int ExpiresAt, int CasterId, string SourceId)
{
    /// <summary>Sleep only: the bonus of the waking hit, 0 for the usual one.</summary>
    public int WakeBonusBp { get; init; }

    /// <summary>Sleep only: max HP lost per periodic beat without waking.</summary>
    public int DrainBp { get; init; }
}

/// <summary>Temporary and permanent modifiers follow different stacking rules.</summary>
internal sealed record ActiveModifier(string Stat, int ValueBp, int ExpiresAt, int CasterId, string SourceId)
{
    public const int Never = int.MaxValue;

    public bool Permanent => ExpiresAt == Never;
}

internal sealed record ConditionalModifier(
    string Stat, int ValueBp, TagFilter? Filter, SkillConditions? While, string SourceId);

/// <summary>Damage or healing delivered in equal beats; the last beat carries the remainder.</summary>
internal sealed class ActiveOverTime
{
    public ActiveOverTime(
        BattleUnit source, string sourceId, OverTimeKind kind, StatusId? status, AtkType atkType,
        int total, int beats, int damageDealtBp)
    {
        Source = source;
        SourceId = sourceId;
        Kind = kind;
        Status = status;
        AtkType = atkType;
        Total = total;
        Beats = beats;
        DamageDealtBp = damageDealtBp;
    }

    public BattleUnit Source { get; }

    public string SourceId { get; }

    public OverTimeKind Kind { get; }

    public StatusId? Status { get; }

    public AtkType AtkType { get; }

    public int Total { get; }

    public int Beats { get; }

    /// <summary>Locked when the effect is applied, like the attack value.</summary>
    public int DamageDealtBp { get; }

    public bool CanCrit { get; init; }

    /// <summary>What every beat is, settled when the effect is applied.</summary>
    public TagSet Tags { get; init; }

    /// <summary>Keeps beating for the whole fight.</summary>
    public bool Endless { get; init; }

    public int Done { get; set; }

    public int NextAmount() => !Endless && Done == Beats - 1 ? Total - Total / Beats * (Beats - 1) : Total / Beats;
}

internal sealed class ActiveTrigger
{
    public ActiveTrigger(TriggerEffect effect, BattleUnit caster, EquippedSkill skill, int expiresAt)
    {
        Effect = effect;
        Caster = caster;
        Skill = skill;
        ExpiresAt = expiresAt;
    }

    public TriggerEffect Effect { get; }

    public TagFilter Filter { get; init; } = TagFilter.Everything;

    public BattleUnit Caster { get; }

    public EquippedSkill Skill { get; }

    public int ExpiresAt { get; }

    public int ReadyAt { get; set; }

    /// <summary>Occurrences seen, for a trigger that goes off on every so many.</summary>
    public int Seen { get; set; }

    /// <summary>The action it last weighed, for a trigger that weighs each action once.</summary>
    public object? LastAction { get; set; }
}

internal sealed record AreaZone(
    int Id, BattleUnit Caster, EquippedSkill Skill, AreaEffect Effect, IReadOnlyList<HexCell> Cells, int ExpiresAt)
{
    public int NextPulseAt { get; set; }

    /// <summary>The way a drifting area moves.</summary>
    public int Direction { get; init; }

    /// <summary>When each unit was last struck by an area that hits on entry. Looked up, never iterated.</summary>
    public Dictionary<int, int> StruckAt { get; } = new Dictionary<int, int>();

    public int DamageBonusBp { get; init; }
}

public static class StatusRules
{
    /// <summary>Statuses that stop a unit from moving, attacking and casting.</summary>
    public static bool IsImmobilizing(StatusId status) =>
        status is StatusId.Stun or StatusId.Knockdown or StatusId.Hold
            or StatusId.Sleep or StatusId.Daze or StatusId.Dance;

    /// <summary>Attacks against these never miss. Daze is not among them.</summary>
    public static bool AlwaysHit(StatusId status) =>
        status is StatusId.Stun or StatusId.Knockdown or StatusId.Hold or StatusId.Sleep or StatusId.Dance;
}

/// <summary>Names of the modifier stats the engine reads.</summary>
internal static class Stat
{
    public const string DamageDealt = "damageDealtBp";
    public const string DamageTaken = "damageTakenBp";
    public const string ElementDamage = "elementDamageBp";
    public const string PAtk = "pAtkBp";
    public const string MAtk = "mAtkBp";
    public const string Accuracy = "accuracyBp";
    public const string Evasion = "evasionBp";
    public const string HitTaken = "hitTakenBp";
    public const string Armor = "armorBp";
    public const string MagicResist = "magicResistBp";
    public const string CritChance = "critChanceBp";
    public const string CritDamage = "critDamageBp";
    public const string StatusPower = "statusPowerBp";
    public const string StatusResist = "statusResistBp";
    public const string HealPower = "healPowerBp";
    public const string MaxHp = "maxHpBp";
    public const string AttackSpeed = "attackSpeedBp";
    public const string SkillSpeed = "skillSpeedBp";
    public const string Reflect = "reflectBp";
    public const string Undying = "undyingBp";
    public const string FreeAttack = "freeAttackBp";
    public const string MomentumFull = "momentumFullAt";
    public const string HealTaken = "healTakenBp";
    public const string SneakBonus = "sneakBonusBp";
    public const string FirstHitTaken = "firstHitTakenBp";
    public const string AreaTaken = "areaTakenBp";
    public const string HitFloor = "hitFloorBp";
    public const string SureStrike = "sureStrikeBp";
    public const string Clone = "cloneBp";
    public const string MetamagicAll = "metamagicAllBp";
    public const string DeathWard = "deathWardBp";
    public const string OverhealCap = "overhealCapBp";
    public const string InspireBonus = "inspireBonusBp";
    public const string CrossAtk = "crossAtkBp";
    public const string Encore = "encoreBp";
    public const string AllSongs = "allSongsBp";
    public const string Echo = "echoBp";
    public const string CritTaken = "critTakenBp";
    public const string ShieldTaken = "shieldTakenBp";
    public const string StatusDuration = "statusDurationBp";

    /// <summary>The holder's timed modifiers on its own side last longer.</summary>
    public const string BuffDuration = "buffDurationBp";

    /// <summary>A flat amount that counts only at some moments: "flat." and the stat.</summary>
    public const string Flat = "flat.";

    public const string FlatPAtk = "flat.pAtk";
    public const string FlatMAtk = "flat.mAtk";
    public const string FlatArmor = "flat.armor";
    public const string FlatMagicResist = "flat.magicResist";

    /// <summary>Stats that are fixed for the fight, so only passives may change them.</summary>
    public static bool PermanentOnly(string stat) => stat == MaxHp;

    public static bool IsKnown(string stat) =>
        stat is DamageDealt or DamageTaken or ElementDamage or PAtk or MAtk or Accuracy or Evasion
            or HitTaken or Armor or MagicResist or CritChance or CritDamage or StatusPower
            or StatusResist or HealPower or MaxHp or AttackSpeed
            or SkillSpeed or Reflect or Undying or FreeAttack or MomentumFull
            or HealTaken or SneakBonus or FirstHitTaken or AreaTaken or HitFloor or SureStrike or Clone
            or MetamagicAll or DeathWard or OverhealCap
            or InspireBonus or CrossAtk or Encore or AllSongs or Echo or CritTaken
            or ShieldTaken or StatusDuration or BuffDuration or Flat;
}
