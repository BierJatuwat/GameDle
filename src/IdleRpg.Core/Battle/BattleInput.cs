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
    int MoveMsPerHex);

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
    int? StartHp = null);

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
    ulong Seed);
