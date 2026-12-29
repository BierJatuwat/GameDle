namespace IdleRpg.Core;

/// <summary>
/// A weapon a build can hold instead of its class's own. Not an item: there is no slot, price or drop.
/// </summary>
public sealed record WeaponDef(
    string Id, string Name, bool TwoHanded, int AttackRange, AtkType BasicAttackAtk, Behavior DefaultBehavior,
    StatId PAtkStat)
{
    /// <summary>Which form of a skill it brings out.</summary>
    public string Group { get; init; } = WeaponGroups.Melee;

    /// <summary>How much weaker a direct P hit is while an enemy stands beside the holder.</summary>
    public int CrowdedPenaltyBp { get; init; }

    /// <summary>Held only as the weapon of an item; a build cannot name it, and tools do not offer it.</summary>
    public bool ItemOnly { get; init; }
}
