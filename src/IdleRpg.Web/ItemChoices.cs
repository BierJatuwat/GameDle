using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Web;

/// <summary>
/// One value a line of a piece can have. Number is it as a player reads it (a share in percent), and Position
/// is what a piece stores to have it.
/// </summary>
public sealed record ValueChoice(decimal Number, int Position, string Text);

public sealed record RowChoices(string Id, string Group, string Range, IReadOnlyList<ValueChoice> Values);

public sealed record ItemChoicesReport(
    string Item, bool Rolled, IReadOnlyList<int> Tiers, IReadOnlyList<IReadOnlyList<ValueChoice>> Base,
    IReadOnlyList<RowChoices> Rows);

/// <summary>Every value an item can come with, so that a page may ask for a value and not a roll.</summary>
public sealed class ItemChoices
{
    private readonly GameData _data;
    private readonly ItemText _text;

    public ItemChoices(GameData data)
    {
        _data = data;
        _text = new ItemText(data);
    }

    public ItemChoicesReport? Of(string id)
    {
        var items = _data.Items;
        if (items.Find(id) is not { } item)
        {
            return null;
        }

        var weapon = item.Weapon != null;
        var heavy = weapon && Wearing.TwoHanded(items, item);
        var rolled = items.Kinds.First(k => k.Id == item.Kind).RollByTier;
        return new ItemChoicesReport(
            item.Id, rolled, rolled ? items.Tiers.Select(t => t.Rows).ToList() : new List<int>(),
            item.Base.Select(effect => Values(p => ItemValues.Base(items.Rolls, effect, p), weapon)).ToList(),
            item.Rows.Select(row => new RowChoices(
                row.Id, row.Group, _text.Range(row, weapon),
                Values(p => ItemValues.Row(items, row, p, heavy), weapon))).ToList());
    }

    // Every position is asked, so the values listed are exactly those a piece can have.
    private IReadOnlyList<ValueChoice> Values(Func<int, ItemEffect> at, bool weapon)
    {
        var found = new List<ValueChoice>();
        int? last = null;
        for (var position = 0; position < ItemInstance.Positions; position++)
        {
            var effect = at(position);
            if (effect.Value == last)
            {
                continue;
            }

            last = effect.Value;
            found.Add(new ValueChoice(Number(effect), position, _text.Describe(effect, weapon)));
        }

        return found;
    }

    private static decimal Number(ItemEffect effect) => effect switch
    {
        ModifierBonus => effect.Value / 100m,
        FlatBonus f when f.Stat.EndsWith("Bp", StringComparison.Ordinal) => effect.Value / 100m,
        ItemTrigger => effect.Value / 100m,
        _ => effect.Value,
    };
}
