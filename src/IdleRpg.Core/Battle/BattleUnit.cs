using System.Collections.Generic;
using System.Linq;

namespace IdleRpg.Core;

/// <summary>Mutable state of one unit during a fight.</summary>
internal sealed class BattleUnit : IUnitView
{
    public BattleUnit(int id, UnitSpec spec)
    {
        Id = id;
        Spec = spec;
        Hp = spec.StartHp ?? spec.Stats.MaxHp;
        Mp = spec.StartMp ?? spec.Stats.MaxMp;
        SkillReadyAt = spec.Skills.Select(s => s.InitialCooldownMs).ToArray();
        IsCharacter = spec.Side == Side.Player
            && !spec.Tags.Any(t => t == UnitTag.Companion || t == UnitTag.Summon);
    }

    public int Id { get; }

    public UnitSpec Spec { get; }

    public Side Side => Spec.Side;

    public UnitStats Stats => Spec.Stats;

    public bool IsCharacter { get; }

    public HexCell Cell { get; set; }

    public int Facing { get; set; }

    public int Hp { get; set; }

    /// <summary>Set once the death has been processed and the cell freed.</summary>
    public bool Removed { get; set; }

    /// <summary>Able to act and be targeted.</summary>
    public bool Alive => Hp > 0 && !Removed;

    public BattleUnit? Target { get; set; }

    public int Mp { get; set; }

    /// <summary>MP regeneration below one point, in basis points of a point.</summary>
    public long MpFraction { get; set; }

    public int[] SkillReadyAt { get; }

    public PendingCast? Casting { get; set; }

    /// <summary>Kept ordered by expiry, so damage uses the soonest to expire first.</summary>
    public List<ActiveShield> Shields { get; } = new List<ActiveShield>();

    /// <summary>Empty until statuses are implemented.</summary>
    public List<StatusId> Statuses { get; } = new List<StatusId>();

    public int MaxHp => Spec.Stats.MaxHp;

    public bool IsBoss => Spec.Tags.Contains(UnitTag.Boss);

    public int BusyUntil { get; set; }

    public int NextAttackAt { get; set; }

    public int NextRetreatAt { get; set; }

    /// <summary>A flanker stops circling once it has been behind its target or has given up.</summary>
    public bool Positioned { get; set; }

    public int CircleSteps { get; set; }

    public long DamageDealt { get; set; }

    public long DamageTaken { get; set; }
}
