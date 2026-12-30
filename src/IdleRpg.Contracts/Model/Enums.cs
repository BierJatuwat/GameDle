namespace IdleRpg.Core;

/// <summary>
/// A class, by the name the data gives it. Which classes there are, and in what order, is
/// <see cref="ProgressionConfig.Classes"/>: nothing in the code lists them.
/// </summary>
public readonly struct ClassId : System.IEquatable<ClassId>
{
    private readonly string? _name;

    public ClassId(string name) => _name = name;

    public string Name => _name ?? "";

    public bool Equals(ClassId other) => string.Equals(Name, other.Name, System.StringComparison.Ordinal);

    public override bool Equals(object? obj) => obj is ClassId other && Equals(other);

    public override int GetHashCode() => System.StringComparer.Ordinal.GetHashCode(Name);

    public override string ToString() => Name;

    public static bool operator ==(ClassId left, ClassId right) => left.Equals(right);

    public static bool operator !=(ClassId left, ClassId right) => !left.Equals(right);
}

public enum SkillKind { Active, Passive }

public enum SkillCategory { AoeDamage, SingleDamage, Finisher, Heal, Control, Buff, Defense, Summon, Mobility }

public enum NoteType { Attack, Heal, Control, Buff }

/// <summary>What a skill does for a friend, and so how the player side chooses who gets it.</summary>
public enum BuffPurpose { Damage, Protect, Heal }

public enum Affects { Enemies, Allies, Self, Summons, Owner }

public enum ShapeType { Single, Circle, Cone, Line, Wall, Chain }

/// <summary>Which attack value an effect scales from; Max takes the higher of the two.</summary>
public enum AtkType { P, M, Max }

public enum OverTimeKind { Damage, Heal }

public enum StatusId
{
    Stun, Knockdown, Hold, Sleep, Daze, Dance, Blind, Slow, Taunt, Stealth,
    Poison, Bleed, Burn, Phantasm, Curse, DeathMark, Exposed,
    /// <summary>Cannot walk or move itself; still attacks and casts.</summary>
    Root,
}

/// <summary>
/// EmergeBehind appears behind the target at a distance, never beside an enemy. JumpToRearmost goes
/// for the enemy furthest to the back of its side and keeps attacking it.
/// </summary>
public enum DisplaceMode { Push, Pull, JumpBehind, JumpToFarthest, EmergeBehind, JumpToRearmost }

public enum Behavior { Frontline, KeepDistance, Flanker, GuardBack, StayByOwner, OwnerTarget }

public enum UnitTag { Humanoid, Undead, Boss, Summon, Companion }

/// <summary>What a mobility skill is for, and so when it is used without a player condition.</summary>
public enum MobilityPurpose { Escape, Engage, Rescue }

/// <summary>How the cell to move to is chosen, and who moves.</summary>
public enum MobilityMode { SafeCell, DashLine, LeapToCluster, PullAlly, ShootThenRetreat, RetreatThenShoot }

/// <summary>How a move looks. It changes no rule.</summary>
public enum MobilityStyle { Dash, Leap, Roll, Blink, Pull }
