using System;
using System.Collections.Generic;

namespace IdleRpg.Core;

/// <summary>A chosen aim: the direction or center picked, the cells covered and enemies hit.</summary>
public sealed record Aim<T>(T Choice, IReadOnlyList<HexCell> Cells, int Hits);

/// <summary>
/// Picks the aim that hits the most enemies; ties prefer one including the current target,
/// then the lowest direction index or center (row, col).
/// </summary>
public static class AreaAim
{
    public static Aim<int> BestDirection(
        Func<int, IReadOnlyList<HexCell>> cellsFor,
        IReadOnlyList<HexCell> enemies,
        HexCell? currentTarget)
    {
        var directions = new int[HexCell.DirectionCount];
        for (var i = 0; i < directions.Length; i++)
        {
            directions[i] = i;
        }

        return Best(directions, cellsFor, enemies, currentTarget)!;
    }

    /// <summary>Returns null when there are no candidate centers.</summary>
    public static Aim<HexCell>? BestCenter(
        IEnumerable<HexCell> centers,
        Func<HexCell, IReadOnlyList<HexCell>> cellsFor,
        IReadOnlyList<HexCell> enemies,
        HexCell? currentTarget)
    {
        if (centers is not IReadOnlyList<HexCell> ordered || !InOrder(ordered))
        {
            var sorted = new List<HexCell>(centers);
            sorted.Sort(HexCell.CompareByRowCol);
            ordered = sorted;
        }

        return Best(ordered, cellsFor, enemies, currentTarget);
    }

    private static bool InOrder(IReadOnlyList<HexCell> cells)
    {
        for (var i = 1; i < cells.Count; i++)
        {
            if (HexCell.CompareByRowCol(cells[i - 1], cells[i]) > 0)
            {
                return false;
            }
        }

        return true;
    }

    // An area is a handful of cells: looking through them costs less than building a set of them.
    private static bool Covers(IReadOnlyList<HexCell> cells, HexCell cell)
    {
        for (var i = 0; i < cells.Count; i++)
        {
            if (cells[i] == cell)
            {
                return true;
            }
        }

        return false;
    }

    // Choices arrive in tie-break order, so only a strictly better one replaces the best.
    private static Aim<T>? Best<T>(
        IReadOnlyList<T> choices,
        Func<T, IReadOnlyList<HexCell>> cellsFor,
        IReadOnlyList<HexCell> enemies,
        HexCell? currentTarget)
    {
        Aim<T>? best = null;
        var bestHasTarget = false;
        foreach (var choice in choices)
        {
            var cells = cellsFor(choice);
            var hits = 0;
            foreach (var enemy in enemies)
            {
                if (Covers(cells, enemy))
                {
                    hits++;
                }
            }

            var hasTarget = currentTarget is { } target && Covers(cells, target);
            if (best is null || hits > best.Hits || (hits == best.Hits && hasTarget && !bestHasTarget))
            {
                best = new Aim<T>(choice, cells, hits);
                bestHasTarget = hasTarget;
            }
        }

        return best;
    }
}
