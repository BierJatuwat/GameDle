using System;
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

/// <summary>The swing of the other hand, straight after the basic attack.</summary>
public sealed record OffHandAttackEvent(int T, int UnitId, int TargetId, int Facing) : BattleEvent(T);

public sealed record MissEvent(int T, int UnitId, int TargetId, string SourceId) : BattleEvent(T);

/// <summary>Amount is before shields; Absorbed is the part shields took; ShieldLeft is what remains.</summary>
public sealed record DamageEvent(
    int T, int UnitId, int TargetId, string SourceId, int Amount, int Absorbed, int HpLeft,
    bool Crit, AtkType AtkType, int ShieldLeft = 0) : BattleEvent(T)
{
    /// <summary>What kind of hit this was. Not part of the event log, nor of equality.</summary>
    public TagSet Tags { get; init; }

    public bool Equals(DamageEvent? other) =>
        other is not null && T == other.T && UnitId == other.UnitId && TargetId == other.TargetId
        && SourceId == other.SourceId && Amount == other.Amount && Absorbed == other.Absorbed && HpLeft == other.HpLeft
        && Crit == other.Crit && AtkType == other.AtkType && ShieldLeft == other.ShieldLeft;

    public override int GetHashCode() => (T, UnitId, TargetId, SourceId, Amount, HpLeft).GetHashCode();
}

public sealed record DeathEvent(int T, int UnitId) : BattleEvent(T);

/// <summary>TargetId is 0 when the skill aims at an area rather than a unit.</summary>
public sealed record CastStartEvent(
    int T, int UnitId, string SkillId, int CastMs, int TargetId, int Facing,
    IReadOnlyList<HexCell> Cells) : BattleEvent(T);

public enum CastInterruptReason { Interrupted, NoTarget, Death }

public sealed record CastInterruptedEvent(
    int T, int UnitId, string SkillId, CastInterruptReason Reason) : BattleEvent(T);

public sealed record CastEvent(
    int T, int UnitId, string SkillId, int TargetId, int Facing, IReadOnlyList<HexCell> Cells) : BattleEvent(T)
{
    /// <summary>What kind of skill this was. Not part of the event log, nor of equality.</summary>
    public TagSet Tags { get; init; }

    public bool Equals(CastEvent? other) =>
        other is not null && T == other.T && UnitId == other.UnitId && SkillId == other.SkillId
        && TargetId == other.TargetId && Facing == other.Facing && Equals(Cells, other.Cells);

    public override int GetHashCode() => (T, UnitId, SkillId, TargetId).GetHashCode();
}

/// <summary>The tiles a weapon adds to a skill, beyond those the skill has itself. Before the damage on them.</summary>
public sealed record WeaponReachEvent(int T, int UnitId, string SkillId, IReadOnlyList<HexCell> Cells) : BattleEvent(T);

/// <summary>Item is a worn item or set doing what it does; Copy is a skill going out again after its first time.</summary>
public enum AutoCastReason { Item, Copy }

/// <summary>
/// Something went out that nobody chose to use. A record of what happened and nothing more: it is no use of a
/// skill (that is <see cref="CastEvent"/>) and sets nothing off. It comes before what it does. SkillId is the
/// SourceId of what it does. TargetId is 0 when it aims at an area, or at one who has just fallen. The first of
/// the Cells of an attack an item sends out is the one it starts from.
/// </summary>
public sealed record AutoCastEvent(
    int T, int UnitId, string SkillId, int TargetId, int Facing, IReadOnlyList<HexCell> Cells,
    AutoCastReason Reason) : BattleEvent(T);

public sealed record HealEvent(
    int T, int UnitId, int TargetId, string SourceId, int Amount, int Hp) : BattleEvent(T)
{
    /// <summary>What the heal was worth, including what full HP wasted. Not part of the event log.</summary>
    public int Offered { get; init; }

    /// <summary>What kind of heal this was. Not part of the event log, nor of equality.</summary>
    public TagSet Tags { get; init; }

    public bool Equals(HealEvent? other) =>
        other is not null && T == other.T && UnitId == other.UnitId && TargetId == other.TargetId
        && SourceId == other.SourceId && Amount == other.Amount && Hp == other.Hp && Offered == other.Offered;

    public override int GetHashCode() => (T, UnitId, TargetId, SourceId, Amount, Hp).GetHashCode();
}

public sealed record ShieldGainEvent(
    int T, int UnitId, int TargetId, string SourceId, int Amount, int DurationMs, int ShieldTotal) : BattleEvent(T)
{
    /// <summary>What kind of shield this was. Not part of the event log, nor of equality.</summary>
    public TagSet Tags { get; init; }

    public bool Equals(ShieldGainEvent? other) =>
        other is not null && T == other.T && UnitId == other.UnitId && TargetId == other.TargetId
        && SourceId == other.SourceId && Amount == other.Amount && DurationMs == other.DurationMs
        && ShieldTotal == other.ShieldTotal;

    public override int GetHashCode() => (T, UnitId, TargetId, SourceId, Amount).GetHashCode();
}

/// <summary>A shield is gone, either used up or (Expired) timed out. UnitId is its holder.</summary>
public sealed record ShieldBreakEvent(
    int T, int UnitId, string SourceId, bool Expired, int ShieldTotal) : BattleEvent(T);

public sealed record JumpEvent(int T, int UnitId, HexCell From, HexCell To, int Facing) : BattleEvent(T);

/// <summary>A unit moved by a mobility skill: its own, or one that pulled or carried it.</summary>
public sealed record MobilityEvent(
    int T, int UnitId, string SkillId, MobilityStyle Style, HexCell From, HexCell To, int Facing) : BattleEvent(T);

/// <summary>Reserves entering; their spawn events follow.</summary>
public sealed record WaveEvent(int T, int Wave, int Count) : BattleEvent(T);

/// <summary>Stacks counts poison stacks, and is 1 for every other status.</summary>
public sealed record StatusApplyEvent(
    int T, int UnitId, int TargetId, StatusId Status, string SourceId, int DurationMs, int ValueBp,
    int Stacks) : BattleEvent(T);

/// <summary>Immune is a boss shrugging it off; otherwise the roll failed.</summary>
public sealed record StatusResistEvent(
    int T, int UnitId, int TargetId, StatusId Status, string SourceId, bool Immune) : BattleEvent(T);

/// <summary>UnitId is the holder. Stacks is what is left, 0 when the status is gone.</summary>
public sealed record StatusExpireEvent(int T, int UnitId, StatusId Status, int Stacks) : BattleEvent(T);

/// <summary>DurationMs is 0 for a permanent modifier.</summary>
public sealed record ModifierApplyEvent(
    int T, int UnitId, int TargetId, string SourceId, string Stat, int ValueBp, int DurationMs) : BattleEvent(T);

public sealed record ModifierExpireEvent(int T, int UnitId, string SourceId, string Stat) : BattleEvent(T);

public sealed record AreaCreateEvent(
    int T, int UnitId, string SourceId, int AreaId, IReadOnlyList<HexCell> Cells, int DurationMs) : BattleEvent(T);

public sealed record AreaExpireEvent(int T, int UnitId, string SourceId, int AreaId) : BattleEvent(T);

public sealed record GaugeChangeEvent(int T, int UnitId, string GaugeId, int Value, int Max) : BattleEvent(T);

public sealed record GaugeUseEvent(int T, int UnitId, string GaugeId, string UseId) : BattleEvent(T);

/// <summary>The unit stopped an enemy that was jumping past.</summary>
public sealed record InterceptEvent(int T, int UnitId, int TargetId, string SourceId) : BattleEvent(T);

public sealed record EndEvent(int T, BattleOutcome Outcome, EndReason Reason) : BattleEvent(T);

public sealed record UnitBattleStats(
    int UnitId, long DamageDealt, long DamageTaken, int HpLeft, int MaxHp);

/// <summary>
/// How often an active skill was passed over when its unit was free to act, by the first reason
/// that applied. Skills behind the one chosen are not examined.
/// </summary>
public sealed record SkillBlockStats(int UnitId, string SkillId, int Cooldown, int Condition);

public sealed record BattleResult(
    BattleOutcome Outcome,
    EndReason Reason,
    int DurationMs,
    IReadOnlyList<BattleEvent> Events,
    IReadOnlyList<UnitBattleStats> Stats)
{
    /// <summary>By unit id, then loadout order.</summary>
    public IReadOnlyList<SkillBlockStats> SkillBlocks { get; init; } = Array.Empty<SkillBlockStats>();
}
