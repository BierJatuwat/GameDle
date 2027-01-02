using System;
using System.Collections.Generic;

namespace IdleRpg.Core;

/// <summary>A rolled row: where in its range it fell, 0 to 9999.</summary>
public sealed record ItemRowRoll(string RowId, int Position);

/// <summary>An effect added later, with where it came from. Json is the effect as it was saved.</summary>
public sealed record ItemExtra(string Source, ItemEffect Effect, string Json);

/// <summary>
/// One piece the player holds. It keeps roll positions, not values, so that a change of balance changes
/// the pieces already owned.
/// </summary>
public sealed record ItemInstance(string Uid, string DefId)
{
    public const int CurrentFormat = 1;

    /// <summary>Positions run from 0 to this, exclusive.</summary>
    public const int Positions = 10000;

    public int FormatVersion { get; init; } = CurrentFormat;

    /// <summary>How many rows a rolled item drew; 0 for one whose rows are fixed.</summary>
    public int Tier { get; init; }

    /// <summary>One for each base value, in the order of the definition.</summary>
    public IReadOnlyList<int> Base { get; init; } = Array.Empty<int>();

    public IReadOnlyList<ItemRowRoll> Rows { get; init; } = Array.Empty<ItemRowRoll>();

    public IReadOnlyList<ItemExtra> Extras { get; init; } = Array.Empty<ItemExtra>();
}

/// <summary>The effects one item or set gives, with their values worked out.</summary>
public sealed record EquipmentSource(string Id, string Name, IReadOnlyList<ItemEffect> Effects)
{
    /// <summary>1 or 2 for the weapon of that hand, whose triggers answer only its own swings; 0 for the rest.</summary>
    public int Hand { get; init; }
}

/// <summary>Everything worn, added up: what the character rules and the fight see of items.</summary>
public sealed record EquipmentEffects(IReadOnlyList<EquipmentSource> Sources)
{
    public static EquipmentEffects None { get; } = new EquipmentEffects(Array.Empty<EquipmentSource>());

    /// <summary>The weapon id of the piece in the weapon slot; null keeps the build's own.</summary>
    public string? Weapon { get; init; }

    /// <summary>The weapon held in the other hand, when the build may hold one there.</summary>
    public string? OffHandWeapon { get; init; }

    /// <summary>The capacity the pair of weapons in the hands adds, while it is worn.</summary>
    public int PairCapacity { get; init; }

    /// <summary>The own values of the two weapons; those of the other hand are in no source.</summary>
    public IReadOnlyList<ItemEffect> WeaponBase { get; init; } = Array.Empty<ItemEffect>();

    public IReadOnlyList<ItemEffect> OffHandBase { get; init; } = Array.Empty<ItemEffect>();
}
