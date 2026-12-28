namespace IdleRpg.Core;

/// <summary>
/// What a character can carry (task 23). The pool is Base plus PerCharacterLevelBp of a point for each
/// character level, rounded down, plus IntPoolBp of a point for each point of INT, summed before
/// rounding down, plus what passives give. STR makes physical skills that unlock at StatDiscountFromUnlock
/// or later cheaper, by this much a point; all discounts together stop at DiscountCapBp.
/// </summary>
public sealed record CapacityConfig(
    int Base, int PerCharacterLevelBp, int DiscountCapBp, int StatDiscountFromUnlock,
    int StrDiscountBp, int IntPoolBp);
