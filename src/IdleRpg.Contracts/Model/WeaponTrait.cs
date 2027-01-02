namespace IdleRpg.Core;

/// <summary>
/// What a kind of weapon does besides its own attack, for the skills that attack with it (task 52).
/// Sweep reaches beside the target or widens an area, Pierce reaches behind it or lengthens one, ArmorBreak
/// ignores defence, FollowUp hurries the next basic attack, BackStrike adds critical damage from behind.
/// </summary>
public enum WeaponTraitKind { Sweep, Pierce, ArmorBreak, FollowUp, BackStrike }

/// <summary>Bp is the strength of the added tiles, the defence ignored, the time saved or the damage added.</summary>
public sealed record WeaponTrait(string Weapon, WeaponTraitKind Kind, int Bp);
