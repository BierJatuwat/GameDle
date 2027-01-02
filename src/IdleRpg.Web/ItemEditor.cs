using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Web;

public sealed record LineReport(string Text, int? Position);

public sealed record RowReport(string Id, string Group, string Text, int Position);

/// <summary>One worn piece as its card shows it.</summary>
public sealed record PieceReport(
    string Key, string Item, string Name, int Tier, bool Usable, IReadOnlyList<LineReport> Base,
    IReadOnlyList<RowReport> Rows, IReadOnlyList<string> Powers);

public sealed record BonusReport(int Count, bool Active, IReadOnlyList<string> Text);

public sealed record SetReport(string Id, string Name, int Count, int Total, IReadOnlyList<BonusReport> Bonuses);

/// <summary>Before and After are the unit without and with the items; percent bonuses work in the fight.</summary>
public sealed record EquipmentReport(
    IReadOnlyList<PieceReport> Pieces, IReadOnlyList<SetReport> Sets, IReadOnlyList<EquipProblem> Problems,
    UnitStats? Before, UnitStats? After);

/// <summary>What the pages show about items. Wearing decides what works; this only says it.</summary>
public sealed class ItemEditor
{
    private readonly GameData _data;
    private readonly ItemText _text;
    private readonly UnitFactory _units;

    public ItemEditor(GameData data)
    {
        _data = data;
        _text = new ItemText(data);
        _units = new UnitFactory(
            data.Skills, data.ClassStats, data.ClassTiers, data.Combat, new BaseStatCalculator(data.ClassStats),
            data.Companions, data.Stats, data.Weapons);
    }

    public object Catalog()
    {
        var items = _data.Items;
        return new
        {
            positions = Wearing.Positions(items).Select(p => new
            {
                key = p.Key,
                slot = p.Slot.Id,
                holdsWeapon = p.Slot.HoldsWeapon,
                takesSecondWeapon = p.Slot.TakesSecondWeapon,
                // A position for a second weapon also offers the one-handed ones.
                slots = p.Slot.TakesSecondWeapon
                    ? items.Slots.Where(s => s.HoldsWeapon).Select(s => s.Id).Prepend(p.Slot.Id).ToArray()
                    : new[] { p.Slot.Id },
                name = p.Slot.Positions == 1 ? p.Slot.Name : $"{p.Slot.Name} {p.Key.Split(':')[^1]}",
            }),
            items = items.Items.Select(i =>
            {
                var kind = items.Kinds.First(k => k.Id == i.Kind);
                return new
                {
                    id = i.Id,
                    name = i.Name,
                    slot = i.Slot,
                    twoHanded = Wearing.TwoHanded(items, i),
                    weaponKind = i.Weapon,
                    kind = kind.Name,
                    rolled = kind.RollByTier,
                    description = i.Description,
                    weapon = _data.Weapons.FirstOrDefault(w => w.Id == i.Weapon) is { } w ? SkillText.Weapon(w) : null,
                    requires = i.Requires.Select(r => $"{r.Key.ToString().ToUpperInvariant()} {r.Value}"),
                    possible = i.Rows.Select(r => new { group = r.Group, text = _text.Range(r, i.Weapon != null) }),
                };
            }),
            tiers = items.Tiers.Select(t => t.Rows),
        };
    }

    public EquipmentReport Report(CharacterBuild build, Outfit outfit) => new(
        outfit.Items.Select(Piece).ToList(),
        outfit.Sets.Select(Set).ToList(),
        outfit.Problems,
        Unit(build, EquipmentEffects.None),
        Unit(build, outfit.Effects));

    /// <summary>A new piece, as a build stores it; null when there is no such item or tier.</summary>
    public object? Roll(string itemId, long seed, int? tier)
    {
        var item = _data.Items.Find(itemId);
        if (item is null || seed < 0 || (tier is { } wanted && _data.Items.Tiers.All(t => t.Rows != wanted)))
        {
            return null;
        }

        var rng = new Pcg32((ulong)seed);
        var piece = ItemRoller.Roll(_data.Items, item, rng, $"{item.Id}-{seed}");
        // A chosen tier is one more draw at a time until it comes up.
        var rolledByTier = _data.Items.Kinds.First(k => k.Id == item.Kind).RollByTier;
        for (var i = 0; rolledByTier && tier is not null && piece.Tier != tier && i < 100_000; i++)
        {
            piece = ItemRoller.Roll(_data.Items, item, rng, $"{item.Id}-{seed}");
        }

        return new
        {
            formatVersion = piece.FormatVersion,
            uid = piece.Uid,
            item = piece.DefId,
            tier = piece.Tier,
            @base = piece.Base,
            rows = piece.Rows.Select(r => new { row = r.RowId, position = r.Position }),
            extras = Array.Empty<object>(),
        };
    }

    private PieceReport Piece(WornItem worn)
    {
        var item = worn.Def;
        var piece = worn.Instance;
        if (item is null)
        {
            return new PieceReport(
                worn.Key, piece.DefId, piece.DefId, piece.Tier, false, Array.Empty<LineReport>(),
                Array.Empty<RowReport>(), Array.Empty<string>());
        }

        var heavy = item.Weapon is not null && Wearing.TwoHanded(_data.Items, item);
        return new PieceReport(
            worn.Key, item.Id, item.Name, piece.Tier, worn.Usable,
            item.Base.Zip(piece.Base, (e, at) => new LineReport(_text.Describe(ItemValues.Base(_data.Items.Rolls, e, at)), at))
                .ToList(),
            piece.Rows
                .Select(r => (Def: item.Rows.FirstOrDefault(d => d.Id == r.RowId), r.RowId, r.Position))
                .Select(r => r.Def is null
                    ? new RowReport(r.RowId, "", r.RowId, r.Position)
                    : new RowReport(
                        r.RowId, r.Def.Group, _text.Describe(ItemValues.Row(_data.Items, r.Def, r.Position, heavy), item.Weapon != null), r.Position))
                .ToList(),
            item.Powers.Concat(piece.Extras.Select(e => e.Effect))
                .Select(e => _text.Describe(e, item.Weapon != null)).ToList());
    }

    private SetReport Set(WornSet worn) => new(
        worn.Set.Id, worn.Set.Name, worn.Count, worn.Set.Pieces.Count,
        worn.Set.Bonuses.OrderBy(b => b.Count)
            .Select(b => new BonusReport(b.Count, b.Count <= worn.Count, b.Effects.Select(e => _text.Describe(e)).ToList()))
            .ToList());

    // Class levels, stats and items alone: skills do not change these numbers, and may not be valid yet.
    private UnitStats? Unit(CharacterBuild build, EquipmentEffects equipment)
    {
        var bare = new CharacterBuild(
            build.Name, build.ClassLevels, Array.Empty<SkillLevel>(), Array.Empty<LoadoutEntry>())
        {
            CharacterLevel = build.CharacterLevel,
            Stats = build.Stats,
            Weapon = build.Weapon,
            CurrentJobLevel = build.CurrentJobLevel,
        };
        try
        {
            return _units.Create(bare, HexCell.FromOffset(3, 1), equipment).Stats;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}
