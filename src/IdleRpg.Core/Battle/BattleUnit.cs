using System;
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
        MaxHp = spec.Stats.MaxHp;
        Hp = spec.StartHp ?? MaxHp;
        SkillReadyAt = spec.Skills.Select(s => s.InitialCooldownMs).ToArray();
        GaugeValues = new int[spec.Gauges.Count];
        Blocked = new int[spec.Skills.Count, 2];
        IsCharacter = spec.Side == Side.Player
            && !spec.Tags.Any(t => t == UnitTag.Companion || t == UnitTag.Summon);
    }

    public int Id { get; }

    public UnitSpec Spec { get; private set; }

    /// <summary>A companion's character.</summary>
    public BattleUnit? Owner { get; private set; }

    /// <summary>When a fallen companion comes back.</summary>
    public int? ReturnAt { get; set; }

    /// <summary>Who takes a share of the damage this unit would take.</summary>
    public (BattleUnit Unit, int ShareBp, int Until)? Guard { get; set; }

    public void Bond(BattleUnit owner, UnitStats stats)
    {
        Owner = owner;
        Spec = Spec with { Stats = stats };
        MaxHp = stats.MaxHp;
        Hp = System.Math.Min(MaxHp, Spec.StartHp ?? MaxHp);
    }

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

    public int[] SkillReadyAt { get; }

    /// <summary>Parallel to Spec.Gauges.</summary>
    public int[] GaugeValues { get; }

    /// <summary>Per skill: times passed over for cooldown and conditions.</summary>
    public int[,] Blocked { get; }

    /// <summary>The active skill cast before the current one, for Words of Creation.</summary>
    public EquippedSkill? PreviousSkill { get; set; }

    /// <summary>Lit targets that already gave their note. Never iterated.</summary>
    public HashSet<(int Target, int Until)> Glowed { get; } = new HashSet<(int, int)>();

    public PendingCast? Casting { get; set; }

    /// <summary>Kept ordered by expiry, so damage uses the soonest to expire first.</summary>
    public List<ActiveShield> Shields { get; } = new List<ActiveShield>();

    public List<ActiveStatus> Statuses { get; } = new List<ActiveStatus>();

    public List<ActiveModifier> Modifiers { get; } = new List<ActiveModifier>();

    /// <summary>Oldest first.</summary>
    public List<ActiveOverTime> OverTimes { get; } = new List<ActiveOverTime>();

    public List<ActiveTrigger> Triggers { get; } = new List<ActiveTrigger>();

    /// <summary>When a boss stops resisting each status, indexed by StatusId.</summary>
    public int[] ImmuneUntil { get; } = new int[(int)StatusId.Root + 1];

    /// <summary>Base value plus passives.</summary>
    public int MaxHp { get; set; }

    public bool IsImmuneTo(StatusId status, int now) => ImmuneUntil[(int)status] > now;

    // Plain loops: these are asked for every unit on every tick.
    public bool HasStatus(StatusId status)
    {
        if (Held(status))
        {
            return true;
        }

        for (var i = 0; i < OverTimes.Count; i++)
        {
            if (OverTimes[i].Status == status)
            {
                return true;
            }
        }

        return false;
    }

    private bool Held(StatusId status)
    {
        for (var i = 0; i < Statuses.Count; i++)
        {
            if (Statuses[i].Status == status)
            {
                return true;
            }
        }

        return false;
    }

    public int PoisonStacks => OverTimes.Count(o => o.Status == StatusId.Poison);

    /// <summary>Held where it stands, but free to attack and cast.</summary>
    public bool Rooted => Held(StatusId.Root);

    public bool Immobilized
    {
        get
        {
            if (FrozenUntil > 0)
            {
                return true;
            }

            for (var i = 0; i < Statuses.Count; i++)
            {
                if (StatusRules.IsImmobilizing(Statuses[i].Status))
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>The last way found into reach of a goal, good while nothing it was asked with has changed.</summary>
    public KnownWay Way;

    /// <summary>The strongest value of a status such as slow or blind.</summary>
    public int StatusValue(StatusId status)
    {
        var value = 0;
        foreach (var s in Statuses)
        {
            if (s.Status == status && s.ValueBp > value)
            {
                value = s.ValueBp;
            }
        }

        return value;
    }

    /// <summary>
    /// The total of one stat: the best temporary bonus and the worst temporary penalty only, plus
    /// every permanent value (docs/engine/02 section 10).
    /// </summary>
    public int Sum(string stat)
    {
        var permanent = 0;
        var bonus = 0;
        var penalty = 0;
        foreach (var m in Modifiers)
        {
            if (m.Stat != stat)
            {
                continue;
            }

            if (m.Permanent)
            {
                permanent += m.ValueBp;
            }
            else
            {
                bonus = Math.Max(bonus, m.ValueBp);
                penalty = Math.Min(penalty, m.ValueBp);
            }
        }

        foreach (var m in Conditional)
        {
            if (m.Filter is null && m.Stat == stat && Active(m.While))
            {
                permanent += m.ValueBp;
            }
        }

        return permanent + bonus + penalty;
    }

    /// <summary>What counts only for things with these tags, on top of Sum.</summary>
    public int Filtered(string stat, TagSet tags)
    {
        var total = 0;
        foreach (var m in Conditional)
        {
            if (m.Filter is { } filter && m.Stat == stat && Active(m.While) && filter.Matches(tags))
            {
                total += m.ValueBp;
            }
        }

        return total;
    }

    public bool Active(SkillConditions? when) => when is null || Holds is null || Holds(when);

    /// <summary>Modifiers for some tags or some moments; they last the whole fight.</summary>
    public List<ConditionalModifier> Conditional { get; } = new List<ConditionalModifier>();

    /// <summary>Whether a condition about this unit holds now.</summary>
    public Func<SkillConditions, bool>? Holds { get; set; }

    /// <summary>Next actions waiting to be spent.</summary>
    public List<NextActionEffect> Pending { get; } = new List<NextActionEffect>();

    /// <summary>How many of its own burns this unit can keep on one target.</summary>
    public int BurnStacks { get; set; } = 1;

    /// <summary>Set when its fire skills detonate burns: the source to log that under.</summary>
    public string? DetonateSource { get; set; }

    /// <summary>pAtkDelta changes the P.atk the unit has of its own, before what multiplies it.</summary>
    public int Atk(AtkType type, int pAtkDelta = 0) =>
        (int)Math.Max(0, type == AtkType.M
            ? Bp.Mul(Stats.MAtk + Sum(Stat.FlatMAtk), Bp.One + Sum(Stat.MAtk))
            : Bp.Mul(Stats.PAtk + pAtkDelta + Sum(Stat.FlatPAtk), Bp.One + Sum(Stat.PAtk)));

    public int StatusPowerBp => Stats.StatusPowerBp + Sum(Stat.StatusPower);

    public int StatusResistBp => Stats.StatusResistBp + Sum(Stat.StatusResist);

    public int HealPowerBp => Stats.HealPowerBp + Sum(Stat.HealPower);

    /// <summary>A duration stretched by slow.</summary>
    public int Slowed(int ms) => (int)((long)ms * (Bp.One + StatusValue(StatusId.Slow)) / Bp.One);

    public bool IsBoss => Spec.Tags.Contains(UnitTag.Boss);

    public int BusyUntil { get; set; }

    public int NextAttackAt { get; set; }

    /// <summary>How much sooner the attack after the next one comes; 0 for no hurry. It does not stack.</summary>
    public int FollowUpBp { get; set; }

    public int NextRetreatAt { get; set; }

    /// <summary>A flanker stops circling once it has been behind its target or has given up.</summary>
    public bool Positioned { get; set; }

    public int CircleSteps { get; set; }

    /// <summary>When the unit began waiting at a lingering area it cannot walk round.</summary>
    public int? HazardWaitSince { get; set; }

    /// <summary>It waited long enough and walks through lingering areas until in reach.</summary>
    public bool PushingThrough { get; set; }

    /// <summary>It walked into a lingering area to fight, so it does not walk back out.</summary>
    public bool HoldsInHazard { get; set; }

    /// <summary>The unit's class passive with this id, with its tier, if reached.</summary>
    public (TierPassiveDef Def, int Tier)? Passive(string id)
    {
        foreach (var gauge in Spec.Gauges)
        {
            foreach (var passive in gauge.Passives)
            {
                if (passive.Id == id)
                {
                    return (passive, gauge.Tier);
                }
            }
        }

        return null;
    }

    /// <summary>Enemies this unit has already attacked. Never iterated.</summary>
    public HashSet<int> Attacked { get; } = new HashSet<int>();

    /// <summary>Inspiration charges, oldest first.</summary>
    public List<Charge> Charges { get; } = new List<Charge>();

    public List<NoteType> Notes { get; } = new List<NoteType>();

    public string? LastSkill { get; set; }

    /// <summary>Different skills used lately, for Harmony.</summary>
    public List<RecentSkill> Recent { get; } = new List<RecentSkill>();

    public string? Song { get; set; }

    public int SongChangeAt { get; set; }

    /// <summary>Cutting Words cannot be used on this unit again before this.</summary>
    public int CutImmuneUntil { get; set; }

    public int InterceptReadyAt { get; set; }

    /// <summary>When Metamagic may shorten a cooldown again; one wait for all of the unit's spells.</summary>
    /// <summary>Whom a stacking hit last landed on, and how many times running.</summary>
    public (BattleUnit? Target, int Count) Stacks;

    /// <summary>Who does more to this unit for now.</summary>
    public (BattleUnit? By, int Bp, int Until) Rent;

    public int QuickenReadyAt { get; set; }

    /// <summary>Time stands still for this unit until then; 0 when it does not.</summary>
    public int FrozenUntil { get; set; }

    public int FreezeLeft(int now) => FrozenUntil > now ? FrozenUntil - now : 0;

    /// <summary>When a raised unit falls again.</summary>
    public int? ExpiresAt { get; set; }

    /// <summary>Set on a unit that a skill summoned to fight by its own rule.</summary>
    public SummonState? Summon { get; set; }

    /// <summary>Attacks against this unit that Guiding Bolt still helps.</summary>
    public int GuidedHits { get; set; }

    public int GuidedBp { get; set; }

    public int GuidedRadiantBp { get; set; }

    /// <summary>Revivify has been spent this fight.</summary>
    public bool ReviveUsed { get; set; }

    public int NextHitBp { get; set; }

    public bool NextHitCrit { get; set; }

    /// <summary>The next spell cast is stronger by this much.</summary>
    public int NextSpellBp { get; set; }

    /// <summary>Extra damage for the next damaging spell, until SurgeUntil.</summary>
    public int SurgeBp { get; set; }

    public int SurgeUntil { get; set; }

    /// <summary>The skill whose cooldown resets if the next direct hit kills.</summary>
    public string? ResetOnKill { get; set; }

    /// <summary>A direct hit has landed on this unit.</summary>
    public bool Struck { get; set; }

    public int NextSkillCritBp { get; set; }

    /// <summary>Set after a skill, for the next basic attack: whether it was a spell.</summary>
    public bool? Spellblade { get; set; }

    public long DamageDealt { get; set; }

    // Kept for the player side only, oldest first.
    private readonly System.Collections.Generic.Queue<(int At, int Amount)> _dealt =
        new System.Collections.Generic.Queue<(int At, int Amount)>();

    private long _dealtInQueue;

    public void NoteDamage(int at, int amount)
    {
        _dealt.Enqueue((at, amount));
        _dealtInQueue += amount;
    }

    /// <summary>Damage dealt after <paramref name="since"/>. Time only moves on, so older entries go.</summary>
    public long DamageSince(int since)
    {
        while (_dealt.Count > 0 && _dealt.Peek().At <= since)
        {
            _dealtInQueue -= _dealt.Dequeue().Amount;
        }

        return _dealtInQueue;
    }

    public long DamageTaken { get; set; }
}

/// <summary>
/// The answer to "how do I get within Range of Goal from From" at one version of the board. A default
/// value matches no question, since a board that holds a unit has a version above 0.
/// </summary>
internal struct KnownWay
{
    public int Version;
    public HexCell From;
    public HexCell Goal;
    public int Range;
    public IReadOnlyList<HexCell>? Path;

    /// <summary>Whether this was the question asked, with the board as it is now.</summary>
    public readonly bool Answers(int version, HexCell from, HexCell goal, int range) =>
        Version == version && From == from && Goal == goal && Range == range;
}
