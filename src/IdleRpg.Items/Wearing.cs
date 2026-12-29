using System;
using System.Collections.Generic;
using System.Linq;

namespace IdleRpg.Core;

/// <summary>Why a piece does nothing. Code is stable; Message is for people.</summary>
public sealed record EquipProblem(string Code, string Key, string Message);

public static class EquipProblemCodes
{
    public const string UnknownSlot = "UNKNOWN_SLOT";
    public const string UnknownItem = "UNKNOWN_ITEM";
    public const string UnknownRow = "UNKNOWN_ROW";
    public const string WrongSlot = "WRONG_SLOT";
    public const string DamagedItem = "DAMAGED_ITEM";
    public const string RequirementNotMet = "REQUIREMENT_NOT_MET";
    public const string TwoHanded = "TWO_HANDED";
    public const string DuplicateItem = "DUPLICATE_ITEM";
}

/// <summary>A worn piece with its values worked out. Def is null when the game no longer has the item.</summary>
public sealed record WornItem(
    string Key, ItemInstance Instance, ItemDef? Def, bool Usable, IReadOnlyList<ItemEffect> Base,
    IReadOnlyList<(ItemRowDef Row, ItemEffect Effect)> Rows)
{
    public IReadOnlyList<ItemEffect> Effects =>
        Base.Concat(Rows.Select(r => r.Effect)).Concat(Def?.Powers ?? Array.Empty<ItemEffect>())
            .Concat(Instance.Extras.Select(e => e.Effect)).ToList();
}

public sealed record WornSet(ItemSetDef Set, int Count);

public sealed record Outfit(
    EquipmentEffects Effects, IReadOnlyList<WornItem> Items, IReadOnlyList<WornSet> Sets,
    IReadOnlyList<EquipProblem> Problems);

/// <summary>Works out what a build's equipment comes to. A piece with a problem stays, and does nothing.</summary>
public static class Wearing
{
    /// <summary>Every position a build can fill, in slot order.</summary>
    public static IEnumerable<(string Key, SlotDef Slot)> Positions(ItemCatalog catalog) =>
        catalog.Slots.SelectMany(s => Enumerable.Range(0, s.Positions).Select(i => (s.Key(i), s)));

    public static bool TwoHanded(ItemCatalog catalog, ItemDef item) =>
        catalog.Weapons.Any(w => w.Id == item.Weapon && w.TwoHanded);

    /// <summary>Requirements look only at the stat points the player put in, never at what items add.</summary>
    public static Outfit Of(ItemCatalog catalog, CharacterBuild build)
    {
        var problems = new List<EquipProblem>();
        var worn = new List<WornItem>();
        var positions = Positions(catalog).ToList();
        foreach (var key in build.Equipment.Keys.Where(k => positions.All(p => p.Key != k))
            .OrderBy(k => k, StringComparer.Ordinal))
        {
            problems.Add(new EquipProblem(EquipProblemCodes.UnknownSlot, key, $"there is no slot '{key}'"));
            worn.Add(Unusable(key, build.Equipment[key], null));
        }

        var twoHanded = false;
        var seen = new HashSet<(string Slot, string Item)>();
        // Weapons first, so that what a two-handed one takes is known.
        foreach (var (key, slot) in positions.OrderBy(p => p.Slot.HoldsWeapon ? 0 : 1))
        {
            if (!build.Equipment.TryGetValue(key, out var instance))
            {
                continue;
            }

            var item = catalog.Find(instance.DefId);
            var found = Problem(catalog, build, key, slot, instance, item);
            if (found == null && slot.TakenByTwoHanded && twoHanded)
            {
                found = new EquipProblem(EquipProblemCodes.TwoHanded, key, "both hands hold the weapon");
            }

            if (found == null && !seen.Add((slot.Id, item!.Id)))
            {
                found = new EquipProblem(EquipProblemCodes.DuplicateItem, key, $"'{item.Id}' is already worn");
            }

            if (found != null)
            {
                problems.Add(found);
                worn.Add(Unusable(key, instance, item));
                continue;
            }

            var heavy = slot.HoldsWeapon && TwoHanded(catalog, item!);
            twoHanded |= heavy;
            worn.Add(new WornItem(
                key, instance, item, true,
                item!.Base.Select((e, i) => ItemValues.Base(catalog.Rolls, e, instance.Base[i])).ToList(),
                instance.Rows
                    .Select(r => (Row: item.Rows.First(d => d.Id == r.RowId), r.Position))
                    .Select(r => (r.Row, ItemValues.Row(catalog, r.Row, r.Position, heavy)))
                    .ToList()));
        }

        var order = positions.Select(p => p.Key).ToList();
        var items = worn.OrderBy(w => order.IndexOf(w.Key) is var at && at < 0 ? int.MaxValue : at).ToList();

        var sets = new List<WornSet>();
        var sources = items.Where(w => w.Usable)
            .Select(w => new EquipmentSource("item:" + w.Def!.Id, w.Def.Name, w.Effects))
            .ToList();
        foreach (var set in catalog.Sets)
        {
            // Each piece once, however many are worn; a two-handed one counts for two.
            var count = items.Where(w => w.Usable && set.Pieces.Contains(w.Def!.Id))
                .Select(w => w.Def!)
                .Distinct()
                .Sum(d => TwoHanded(catalog, d) ? 2 : 1);
            if (count == 0)
            {
                continue;
            }

            sets.Add(new WornSet(set, count));
            var effects = set.Bonuses.Where(b => b.Count <= count).OrderBy(b => b.Count)
                .SelectMany(b => b.Effects)
                .ToList();
            if (effects.Count > 0)
            {
                sources.Add(new EquipmentSource("set:" + set.Id, set.Name, effects));
            }
        }

        var held = items.FirstOrDefault(w => w.Usable && w.Def!.Weapon != null);
        return new Outfit(new EquipmentEffects(sources) { Weapon = held?.Def!.Weapon }, items, sets, problems);
    }

    private static WornItem Unusable(string key, ItemInstance instance, ItemDef? item) =>
        new WornItem(
            key, instance, item, false, Array.Empty<ItemEffect>(), Array.Empty<(ItemRowDef, ItemEffect)>());

    private static EquipProblem? Problem(
        ItemCatalog catalog, CharacterBuild build, string key, SlotDef slot, ItemInstance instance, ItemDef? item)
    {
        EquipProblem Say(string code, string message) => new EquipProblem(code, key, message);

        if (item == null)
        {
            return Say(EquipProblemCodes.UnknownItem, $"the game has no item '{instance.DefId}'");
        }

        if (item.Slot != slot.Id)
        {
            return Say(EquipProblemCodes.WrongSlot, $"'{item.Id}' is worn on {item.Slot}");
        }

        var missing = instance.Rows.FirstOrDefault(r => item.Rows.All(d => d.Id != r.RowId));
        if (missing != null)
        {
            return Say(EquipProblemCodes.UnknownRow, $"'{item.Id}' has no row '{missing.RowId}' any more");
        }

        var kind = catalog.Kinds.First(k => k.Id == item.Kind);
        var rows = kind.RollByTier ? instance.Tier : item.Rows.Count;
        if (instance.Base.Count != item.Base.Count || instance.Rows.Count != rows
            || instance.Rows.Select(r => r.RowId).Distinct().Count() != instance.Rows.Count)
        {
            return Say(EquipProblemCodes.DamagedItem, $"'{item.Id}' does not match its definition");
        }

        foreach (var wanted in item.Requires.OrderBy(r => r.Key))
        {
            if (build.Stats.Of(wanted.Key) < wanted.Value)
            {
                return Say(
                    EquipProblemCodes.RequirementNotMet, $"'{item.Id}' needs {wanted.Value} {wanted.Key} put in");
            }
        }

        return null;
    }
}
