using System;
using System.Collections.Generic;
using System.Linq;

namespace IdleRpg.Core;

/// <summary>
/// Makes a new piece of an item. The order of the draws is fixed: tier, rows, base values, then the
/// values of the rows in the order the definition lists them.
/// </summary>
public static class ItemRoller
{
    public static ItemInstance Roll(ItemCatalog catalog, ItemDef item, Pcg32 rng, string uid)
    {
        var kind = catalog.Kinds.First(k => k.Id == item.Kind);
        var tier = 0;
        IReadOnlyList<ItemRowDef> rows = item.Rows;
        if (kind.RollByTier)
        {
            tier = Tier(catalog, rng);
            rows = Rows(catalog, item, tier, rng);
        }

        var baseRolls = item.Base.Select(_ => Position(rng)).ToList();
        return new ItemInstance(uid, item.Id)
        {
            Tier = tier,
            Base = baseRolls,
            Rows = rows.Select(r => new ItemRowRoll(r.Id, Position(rng))).ToList(),
        };
    }

    private static int Position(Pcg32 rng) => rng.NextInt(0, ItemInstance.Positions - 1);

    private static int Tier(ItemCatalog catalog, Pcg32 rng)
    {
        var at = rng.NextInt(0, Bp.One - 1);
        var total = 0;
        foreach (var tier in catalog.Tiers)
        {
            total += tier.ChanceBp;
            if (at < total)
            {
                return tier.Rows;
            }
        }

        return catalog.Tiers[catalog.Tiers.Count - 1].Rows;
    }

    // Drawn one at a time by the weight of their group, none twice; kept in the definition's order.
    private static IReadOnlyList<ItemRowDef> Rows(ItemCatalog catalog, ItemDef item, int count, Pcg32 rng)
    {
        var left = item.Rows.ToList();
        var taken = new HashSet<string>(StringComparer.Ordinal);
        while (taken.Count < count && left.Count > 0)
        {
            var at = rng.NextInt(0, left.Sum(r => Weight(catalog, r)) - 1);
            var index = 0;
            while (at >= Weight(catalog, left[index]))
            {
                at -= Weight(catalog, left[index]);
                index++;
            }

            taken.Add(left[index].Id);
            left.RemoveAt(index);
        }

        return item.Rows.Where(r => taken.Contains(r.Id)).ToList();
    }

    private static int Weight(ItemCatalog catalog, ItemRowDef row) => catalog.Groups.First(g => g.Id == row.Group).Weight;
}
