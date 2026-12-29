using System;
using System.Linq;

namespace IdleRpg.Core;

/// <summary>Turns roll positions into values. Pieces store positions, so these follow the balance.</summary>
public static class ItemValues
{
    /// <summary>A base value swings evenly either side of the written one, rounded to the nearest.</summary>
    public static ItemEffect Base(ItemRollRules rules, ItemEffect effect, int position)
    {
        var steps = 2 * rules.BaseSpreadBp + 1;
        var bp = Bp.One - rules.BaseSpreadBp + (int)((long)position * steps / ItemInstance.Positions);
        var size = (int)(((long)Math.Abs(effect.Value) * bp + Bp.One / 2) / Bp.One);
        return effect with { Value = effect.Value < 0 ? -size : size };
    }

    /// <summary>High values come up less: the step is the square of the position's share.</summary>
    public static int RowValue(ItemRollRules rules, ItemRowDef row, int position)
    {
        if (row.Max <= row.Min)
        {
            return row.Max == 0 && row.Min == 0 ? row.Effect.Value : row.Min;
        }

        if (position >= rules.TopFrom)
        {
            return row.Max;
        }

        long count = (row.Max - row.Min) / row.Step;
        var step = count * position * position / ((long)rules.TopFrom * rules.TopFrom);
        return row.Min + (int)step * row.Step;
    }

    /// <summary>What the row gives; a two-handed weapon changes some kinds of effect.</summary>
    public static ItemEffect Row(ItemCatalog catalog, ItemRowDef row, int position, bool twoHanded)
    {
        var value = RowValue(catalog.Rolls, row, position);
        if (twoHanded && catalog.TwoHanded.FirstOrDefault(t => t.Type == row.Effect.Type) is { } rule)
        {
            value = (int)Bp.Mul(value, rule.ScaleBp) + rule.Add;
        }

        return row.Effect with { Value = value };
    }
}
