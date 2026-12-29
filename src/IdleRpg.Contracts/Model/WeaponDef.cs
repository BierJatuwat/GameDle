namespace IdleRpg.Core;

/// <summary>Who else a basic attack hits besides its target.</summary>
public enum BasicPattern
{
    /// <summary>The target alone.</summary>
    Single,

    /// <summary>Also the enemies beside both the target and the holder.</summary>
    Adjacent,

    /// <summary>Also the enemies behind the target in a straight line, as far as the attack reaches.</summary>
    Line,
}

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

    /// <summary>Its own tag on the weapon axis; the group's tag when the data writes none.</summary>
    public string Tag { get; init; } = WeaponGroups.Melee;

    public BasicPattern Pattern { get; init; }

    /// <summary>What the units hit besides the target take, against the target's share.</summary>
    public int SecondaryDamageBp { get; init; }

    /// <summary>Armor its basic attacks ignore.</summary>
    public int ArmorPierceBp { get; init; }
}
