using System;
using System.Collections.Generic;
using System.Linq;

namespace IdleRpg.Core;

/// <summary>A place things are worn; Positions is how many of them there are.</summary>
public sealed record SlotDef(string Id, string Name, int Positions)
{
    /// <summary>The weapon worn here is the character's weapon.</summary>
    public bool HoldsWeapon { get; init; }

    /// <summary>A two-handed weapon leaves nothing to put here.</summary>
    public bool TakenByTwoHanded { get; init; }

    /// <summary>A second one-handed weapon may be worn here by a build that is allowed two.</summary>
    public bool TakesSecondWeapon { get; init; }

    /// <summary>The key of one position in a build: the slot id, or "id:n" when there are several.</summary>
    public string Key(int position) => Positions == 1 ? Id : Id + ":" + (position + 1);
}

/// <summary>How the rows of one kind of item come out.</summary>
public sealed record ItemKindDef(string Id, string Name, int Rows, bool RollByTier, bool AllowsProcTriggers);

/// <summary>A tier of a rolled item: how many rows it has and how often it comes up.</summary>
public sealed record ItemTierDef(int Rows, int ChanceBp);

public sealed record RowGroupDef(string Id, string Name, int Weight);

/// <summary>A possible row. Its value runs from Min to Max in steps of Step.</summary>
public sealed record ItemRowDef(string Id, string Group, ItemEffect Effect, int Min, int Max, int Step);

public sealed record ItemDef(
    string Id,
    string Name,
    string Description,
    string Kind,
    string Slot,
    IReadOnlyList<ItemEffect> Base,
    IReadOnlyList<ItemRowDef> Rows,
    IReadOnlyList<ItemEffect> Powers)
{
    /// <summary>For weapons, the id in the weapons data.</summary>
    public string? Weapon { get; init; }

    public IReadOnlyList<string> Tags { get; init; } = Array.Empty<string>();

    public string? Set { get; init; }

    /// <summary>Stat points the player must have put in before it can be worn.</summary>
    public IReadOnlyDictionary<StatId, int> Requires { get; init; } = new Dictionary<StatId, int>();
}

public sealed record SetBonusDef(int Count, IReadOnlyList<ItemEffect> Effects);

public sealed record ItemSetDef(string Id, string Name, IReadOnlyList<string> Pieces, IReadOnlyList<SetBonusDef> Bonuses);

/// <summary>What a two-handed weapon does to one kind of effect in its rows.</summary>
public sealed record TwoHandedRule(string Type, int ScaleBp, int Add);

/// <summary>Base values swing by up to BaseSpreadBp; a row roll of TopFrom or more is the highest value.</summary>
public sealed record ItemRollRules(int BaseSpreadBp, int TopFrom);

/// <summary>Everything the game knows about items.</summary>
public sealed record ItemCatalog(
    IReadOnlyList<SlotDef> Slots,
    IReadOnlyList<ItemKindDef> Kinds,
    IReadOnlyList<ItemTierDef> Tiers,
    IReadOnlyList<RowGroupDef> Groups,
    ItemRollRules Rolls,
    IReadOnlyList<TwoHandedRule> TwoHanded,
    IReadOnlyList<ItemDef> Items,
    IReadOnlyList<ItemSetDef> Sets,
    IReadOnlyList<WeaponDef> Weapons)
{
    public static ItemCatalog Empty { get; } = new ItemCatalog(
        Array.Empty<SlotDef>(), Array.Empty<ItemKindDef>(), Array.Empty<ItemTierDef>(), Array.Empty<RowGroupDef>(),
        new ItemRollRules(0, 10000), Array.Empty<TwoHandedRule>(), Array.Empty<ItemDef>(), Array.Empty<ItemSetDef>(),
        Array.Empty<WeaponDef>());

    public ItemDef? Find(string id) => Items.FirstOrDefault(i => i.Id == id);
}
