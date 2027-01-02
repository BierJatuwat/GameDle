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

    /// <summary>Who else a basic attack with it strikes; null for the target alone.</summary>
    public AttackPattern? Pattern { get; init; }

    /// <summary>How much of the target's defence its basic attacks ignore.</summary>
    public int ArmorPierceBp { get; init; }

    /// <summary>What it does for skills that attack with it; null for none.</summary>
    public WeaponTrait? Trait { get; init; }
}

/// <summary>Sweep: enemies beside both the target and the attacker. Line: the cells behind the target.</summary>
public enum PatternType { Sweep, Line }

/// <summary>Extra targets of a basic attack. Cells is the length of a line, the target's cell included.</summary>
public sealed record AttackPattern(PatternType Type, int ScaleBp, int Cells = 0);
