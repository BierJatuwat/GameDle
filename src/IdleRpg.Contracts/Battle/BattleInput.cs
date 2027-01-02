using System;
using System.Collections.Generic;

namespace IdleRpg.Core;

public enum Side { Player, Enemy }

public sealed record UnitStats(
    int MaxHp,
    int PAtk,
    int MAtk,
    int AccuracyBp,
    int EvasionBp,
    int Armor,
    int MagicResist,
    int CritChanceBp,
    int CritDamageBp,
    int AttackRange,
    int AttackIntervalMs,
    int MoveMsPerHex,
    int StatusPowerBp = 0,
    int StatusResistBp = 0,
    int HealPowerBp = 0)
{
    /// <summary>Cooldowns take time * 10000 / (10000 + this).</summary>
    public int CooldownSpeedBp { get; init; }

    /// <summary>Raises the low end of the damage roll, never past its high end.</summary>
    public int VarianceMinBonusBp { get; init; }

    /// <summary>Kept for loot; nothing reads it yet.</summary>
    public int DropChanceBp { get; init; }
}

/// <summary>An active skill in a unit's loadout. Null Conditions means the category default.</summary>
public sealed record EquippedSkill(
    SkillDef Def, int Level, SkillConditions? Conditions = null, int InitialCooldownMs = 0)
{
    /// <summary>Damage and healing bonus from the skill's prerequisites.</summary>
    public int SynergyBp { get; init; }

    /// <summary>The player's element for a passive that asks for one.</summary>
    public string? Element { get; init; }
}

/// <summary>
/// One unit entering the fight. A null StartCell on an enemy means a random free spawn cell;
/// a null StartHp means full health.
/// </summary>
public sealed record UnitSpec(
    Side Side,
    string Name,
    UnitStats Stats,
    Behavior Behavior,
    AtkType BasicAttackAtk,
    IReadOnlyList<UnitTag> Tags,
    HexCell? StartCell = null,
    int? StartHp = null)
{
    /// <summary>Active skills in priority order.</summary>
    public IReadOnlyList<EquippedSkill> Skills { get; init; } = Array.Empty<EquippedSkill>();

    /// <summary>How much weaker its direct P hits are while an enemy stands beside it.</summary>
    public int CrowdedPenaltyBp { get; init; }

    /// <summary>The group of the weapon held, for tags; null to go by the attack range.</summary>
    public string? WeaponGroup { get; init; }

    /// <summary>The kind of weapon held. Its own tag, when the registry has one, stands in for the group's.</summary>
    public string? WeaponId { get; init; }

    /// <summary>Extra targets of its basic attacks.</summary>
    public AttackPattern? BasicPattern { get; init; }

    /// <summary>The trait of the weapon in the first hand.</summary>
    public WeaponTrait? WeaponTrait { get; init; }

    /// <summary>How much of a target's defence its basic attacks ignore.</summary>
    public int BasicPierceBp { get; init; }

    /// <summary>The weapon in the other hand, which follows each basic attack.</summary>
    public OffHandSpec? OffHand { get; init; }

    /// <summary>Set for a companion; the fight works its stats out from the owner's.</summary>
    public CompanionLink? Companion { get; init; }

    public IReadOnlyList<EquippedGauge> Gauges { get; init; } = Array.Empty<EquippedGauge>();
}

/// <summary>PAtkDelta is what its swing has of P.atk that the first hand's has not, before bonuses.</summary>
public sealed record OffHandSpec(string WeaponId, int ScaleBp, int PAtkDelta);

/// <summary>One thing that happened, under every event name it goes by.</summary>
public sealed record Occurrence(
    int T, int? DoerId, int? ReceiverId, IReadOnlyList<string> Events, TagSet Tags);

/// <summary>
/// Enemies that come in together once no more than EnterWhenLeft enemies are left, counting the
/// ones still waiting for room.
/// </summary>
public sealed record BattleWave(int EnterWhenLeft, IReadOnlyList<UnitSpec> Units);

/// <summary>
/// Units are on the board from the start. Reserves are enemies that enter, in order, whenever
/// fewer than MaxEnemiesOnBoard are alive and a spawn row has a free cell.
/// </summary>
public sealed record BattleInput(
    CombatConfig Config,
    IReadOnlyList<UnitSpec> Units,
    IReadOnlyList<UnitSpec> Reserves,
    IReadOnlyList<int> SpawnRows,
    int MaxEnemiesOnBoard,
    ulong Seed)
{
    /// <summary>Later waves, in order. Empty for a fight that is all there from the start.</summary>
    public IReadOnlyList<BattleWave> Waves { get; init; } = Array.Empty<BattleWave>();

    /// <summary>Told of every occurrence a trigger could hear. For tests and tools; changes nothing.</summary>
    public Action<Occurrence>? Observer { get; init; }

    /// <summary>Effect handlers; null means the built-in set.</summary>
    public IEffectRegistry? Effects { get; init; }

    /// <summary>Gauge use handlers; null means the built-in set.</summary>
    public IGaugeRegistry? GaugeUses { get; init; }

    /// <summary>Diagnostics only. It never affects the fight and is not part of the event log.</summary>
    public Action<string>? DebugLog { get; init; }
}
