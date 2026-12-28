namespace IdleRpg.Core;

public enum ClassId { Fighter, Rogue, Sorcerer, Cleric, Bard }

public enum SkillKind { Active, Passive }

public enum SkillCategory { AoeDamage, SingleDamage, Finisher, Heal, Control, Buff, Defense, Summon, Mobility }

public enum NoteType { Attack, Heal, Control, Buff }

public enum SkillTag
{
    Spell, Physical, Fire, Cold, Lightning, Radiant, Necrotic, Thunder, Force, Psychic, Poison,
}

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

public enum Behavior { Frontline, KeepDistance, Flanker, GuardBack, StayByOwner }

public enum UnitTag { Humanoid, Undead, Boss, Summon, Companion }

/// <summary>What a mobility skill is for, and so when it is used without a player condition.</summary>
public enum MobilityPurpose { Escape, Engage, Rescue }

/// <summary>How the cell to move to is chosen, and who moves.</summary>
public enum MobilityMode { SafeCell, DashLine, LeapToCluster, PullAlly, ShootThenRetreat, RetreatThenShoot }

/// <summary>How a move looks. It changes no rule.</summary>
public enum MobilityStyle { Dash, Leap, Roll, Blink, Pull }
