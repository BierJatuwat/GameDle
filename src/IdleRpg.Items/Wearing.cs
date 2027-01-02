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
    public const string OffHandNotAllowed = "OFFHAND_NOT_ALLOWED";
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
    public static Outfit Of(ItemCatalog catalog, CharacterBuild build, IReadOnlyList<SkillDef> skills)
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
        // What the first hand holds, which says what the other may.
        var mainHand = build.Weapon;
        // Two two-handed weapons held as a pair are each worn as a one-handed one.
        var pair = Pair(catalog, build, skills, positions);
        // Weapons first, so that what a two-handed one takes is known.
        foreach (var (key, slot) in positions.OrderBy(p => p.Slot.HoldsWeapon ? 0 : 1))
        {
            if (!build.Equipment.TryGetValue(key, out var instance))
            {
                continue;
            }

            var item = catalog.Find(instance.DefId);
            var found = Problem(catalog, build, skills, key, slot, instance, item);
            if (found == null && Second(catalog, slot, item!))
            {
                found = OffHandProblem(build, skills, mainHand, key, item!);
            }

            if (found == null && slot.TakenByTwoHanded && twoHanded)
            {
                found = new EquipProblem(EquipProblemCodes.TwoHanded, key, "both hands hold the weapon");
            }

            // By the item's own slot, so one weapon cannot be in both hands.
            if (found == null && !seen.Add((item!.Slot, item.Id)))
            {
                found = new EquipProblem(EquipProblemCodes.DuplicateItem, key, $"'{item.Id}' is already worn");
            }

            if (found != null)
            {
                problems.Add(found);
                worn.Add(Unusable(key, instance, item));
                continue;
            }

            var heavy = slot.HoldsWeapon && TwoHanded(catalog, item!) && pair == null;
            twoHanded |= heavy;
            if (slot.HoldsWeapon)
            {
                mainHand = item!.Weapon ?? mainHand;
            }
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
        var slotOf = positions.ToDictionary(p => p.Key, p => p.Slot, StringComparer.Ordinal);
        var main = items.FirstOrDefault(w => w.Usable && slotOf[w.Key].HoldsWeapon && w.Def!.Weapon != null);
        var other = items.FirstOrDefault(w => w.Usable && Second(catalog, slotOf[w.Key], w.Def!));
        var sources = items.Where(w => w.Usable)
            .Select(w => new EquipmentSource(
                "item:" + w.Def!.Id, w.Def.Name,
                // The other hand's own values are only its swing's.
                w == other ? w.Effects.Skip(w.Base.Count).ToList() : w.Effects)
            {
                Hand = w == other ? 2 : w == main ? 1 : 0,
            })
            .ToList();
        foreach (var set in catalog.Sets)
        {
            // Each piece once, however many are worn; a two-handed one counts for two.
            var count = items.Where(w => w.Usable && set.Pieces.Contains(w.Def!.Id))
                .Select(w => w.Def!)
                .Distinct()
                .Sum(d => TwoHanded(catalog, d) && (pair == null || !pair.Value.Items.Contains(d.Id)) ? 2 : 1);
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

        var effects2 = new EquipmentEffects(sources)
        {
            Weapon = main?.Def!.Weapon,
            OffHandWeapon = other?.Def!.Weapon,
            WeaponBase = main?.Base ?? Array.Empty<ItemEffect>(),
            OffHandBase = other?.Base ?? Array.Empty<ItemEffect>(),
            PairCapacity = other == null ? 0 : Capacity(build, skills, main?.Def!.Weapon, other.Def!.Weapon!),
        };
        return new Outfit(effects2, items, sets, problems);
    }

    // A weapon worn where a second one goes, rather than in the weapon slot.
    private static bool Second(ItemCatalog catalog, SlotDef slot, ItemDef item) =>
        slot.TakesSecondWeapon && item.Slot != slot.Id && item.Weapon != null;

    // The two items of a pair of two-handed weapons that may be worn, or null.
    private static (string[] Items, string Key)? Pair(
        ItemCatalog catalog, CharacterBuild build, IReadOnlyList<SkillDef> skills,
        IReadOnlyList<(string Key, SlotDef Slot)> positions)
    {
        var first = positions.Where(p => p.Slot.HoldsWeapon && build.Equipment.ContainsKey(p.Key)).ToList();
        if (first.Count == 0)
        {
            return null;
        }

        var main = catalog.Find(build.Equipment[first[0].Key].DefId);
        if (main?.Weapon == null || !TwoHanded(catalog, main)
            || Problem(catalog, build, skills, first[0].Key, first[0].Slot, build.Equipment[first[0].Key], main) != null)
        {
            return null;
        }

        foreach (var (key, slot) in positions)
        {
            if (!build.Equipment.TryGetValue(key, out var instance) || catalog.Find(instance.DefId) is not { } item
                || !Second(catalog, slot, item) || item.Id == main.Id || !TwoHanded(catalog, item))
            {
                continue;
            }

            if (Problem(catalog, build, skills, key, slot, instance, item) == null
                && OffHandProblem(build, skills, main.Weapon, key, item) == null)
            {
                return (new[] { main.Id, item.Id }, key);
            }
        }

        return null;
    }

    /// <summary>Whether the build's passives let these two kinds of weapon be held together.</summary>
    private static bool Holds(CharacterBuild build, SkillDef skill, string? mainHand, string other) =>
        mainHand != null && build.LevelOf(skill.Id) > 0
        && ((skill.OffHand!.Main.Contains(mainHand) && skill.OffHand.Weapons.Contains(other))
            || (skill.Mastered(build) is { } mastery && mastery.Main.Contains(mainHand)
                && mastery.Weapons.Contains(other)));

    private static int Capacity(
        CharacterBuild build, IReadOnlyList<SkillDef> skills, string? mainHand, string other) =>
        skills.Where(s => s.OffHand != null && mainHand != null && s.Mastered(build) is { } m
                && m.Main.Contains(mainHand) && m.Weapons.Contains(other))
            .Select(s => s.OffHand!.Mastery!.Capacity)
            .DefaultIfEmpty(0)
            .Max();

    // Which weapons may be held together is written on the passives that allow it.
    private static EquipProblem? OffHandProblem(
        CharacterBuild build, IReadOnlyList<SkillDef> skills, string? mainHand, string key, ItemDef item)
    {
        var weapon = item.Weapon!;
        if (skills.Any(s => s.OffHand != null && Holds(build, s, mainHand, weapon)))
        {
            return null;
        }

        var said = new List<string>();
        foreach (var skill in skills.Where(s => s.OffHand != null))
        {
            if (skill.OffHand!.Weapons.Contains(weapon))
            {
                said.Add(build.LevelOf(skill.Id) > 0
                    ? "the first hand must hold " + string.Join(" or ", skill.OffHand.Main)
                    : "it needs the passive " + skill.Name);
            }
            else if (skill.OffHand.Mastery is { } mastery && mastery.Weapons.Contains(weapon))
            {
                said.Add(skill.Mastered(build) != null
                    ? "the first hand must hold " + string.Join(" or ", mastery.Main)
                    : $"it needs {skill.Name} at level {mastery.SkillLevel} and class level {mastery.ClassLevel}");
            }
        }

        var missing = said.Count > 0 ? string.Join(", or ", said) : "no passive lets this weapon be held there";
        return new EquipProblem(EquipProblemCodes.OffHandNotAllowed, key, $"'{item.Id}' cannot be the second weapon: {missing}");
    }

    private static WornItem Unusable(string key, ItemInstance instance, ItemDef? item) =>
        new WornItem(
            key, instance, item, false, Array.Empty<ItemEffect>(), Array.Empty<(ItemRowDef, ItemEffect)>());

    private static EquipProblem? Problem(
        ItemCatalog catalog, CharacterBuild build, IReadOnlyList<SkillDef> skills, string key, SlotDef slot,
        ItemInstance instance, ItemDef? item)
    {
        EquipProblem Say(string code, string message) => new EquipProblem(code, key, message);

        if (item == null)
        {
            return Say(EquipProblemCodes.UnknownItem, $"the game has no item '{instance.DefId}'");
        }

        var secondWeapon = Second(catalog, slot, item)
            && catalog.Slots.Any(s => s.Id == item.Slot && s.HoldsWeapon)
            // A two-handed one only where a passive names it for a pair.
            && (!TwoHanded(catalog, item)
                || skills.Any(s => s.OffHand?.Mastery?.Weapons.Contains(item.Weapon!) ?? false));
        if (item.Slot != slot.Id && !secondWeapon)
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
