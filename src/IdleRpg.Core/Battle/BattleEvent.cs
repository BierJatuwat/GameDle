using System.Collections.Generic;

namespace IdleRpg.Core;

public enum BattleOutcome { Victory, Defeat }

public enum EndReason { Elimination, Timeout }

/// <summary>Events are listed in time order, then in the order they happened.</summary>
public abstract record BattleEvent(int T);

public sealed record SpawnEvent(
    int T, int UnitId, Side Side, string Name, HexCell Cell, int Facing, int Hp, int MaxHp) : BattleEvent(T);

public sealed record MoveEvent(
    int T, int UnitId, HexCell From, HexCell To, int DurationMs, int Facing) : BattleEvent(T);

public sealed record BasicAttackEvent(int T, int UnitId, int TargetId, int Facing) : BattleEvent(T);

public sealed record MissEvent(int T, int UnitId, int TargetId, string SourceId) : BattleEvent(T);

/// <summary>Amount is before shields; Absorbed is the part shields took.</summary>
public sealed record DamageEvent(
    int T, int UnitId, int TargetId, string SourceId, int Amount, int Absorbed, int HpLeft,
    bool Crit, AtkType AtkType) : BattleEvent(T);

public sealed record DeathEvent(int T, int UnitId) : BattleEvent(T);

/// <summary>Reserves entering; their spawn events follow.</summary>
public sealed record WaveEvent(int T, int Wave, int Count) : BattleEvent(T);

public sealed record EndEvent(int T, BattleOutcome Outcome, EndReason Reason) : BattleEvent(T);

public sealed record UnitBattleStats(int UnitId, long DamageDealt, long DamageTaken, int HpLeft);

public sealed record BattleResult(
    BattleOutcome Outcome,
    EndReason Reason,
    int DurationMs,
    IReadOnlyList<BattleEvent> Events,
    IReadOnlyList<UnitBattleStats> Stats);
