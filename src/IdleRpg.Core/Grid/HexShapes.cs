using System.Collections.Generic;

namespace IdleRpg.Core;

/// <summary>
/// Area shapes (docs/engine/02 section 3). Cells outside the board are dropped.
/// Single, Circle, Cone and Wall are ordered by (row, col); Line and Chain by travel order.
/// </summary>
public static class HexShapes
{
    public static IReadOnlyList<HexCell> Single(Board board, HexCell target)
    {
        var cells = new List<HexCell>(1);
        AddIfInside(board, cells, target);
        return cells;
    }

    public static IReadOnlyList<HexCell> Circle(Board board, HexCell center, int radius)
    {
        var cells = new List<HexCell>();
        foreach (var cell in board.Cells())
        {
            if (cell.DistanceTo(center) <= radius)
            {
                cells.Add(cell);
            }
        }

        return cells;
    }

    public static IReadOnlyList<HexCell> Cone(Board board, HexCell origin, int direction, int depth)
    {
        var cells = new List<HexCell>();
        for (var k = direction - 1; k <= direction; k++)
        {
            var first = HexCell.Direction(k);
            var second = HexCell.Direction(k + 1);
            for (var a = 0; a <= depth; a++)
            {
                for (var b = 0; a + b <= depth; b++)
                {
                    if (a + b == 0)
                    {
                        continue;
                    }

                    var cell = new HexCell(
                        origin.Q + a * first.Q + b * second.Q,
                        origin.R + a * first.R + b * second.R);

                    // The two halves share the middle ray.
                    if (!cells.Contains(cell))
                    {
                        AddIfInside(board, cells, cell);
                    }
                }
            }
        }

        cells.Sort(HexCell.CompareByRowCol);
        return cells;
    }

    public static IReadOnlyList<HexCell> Line(Board board, HexCell origin, int direction, int length)
    {
        var cells = new List<HexCell>();
        for (var i = 1; i <= length; i++)
        {
            AddIfInside(board, cells, origin.Offset(direction, i));
        }

        return cells;
    }

    /// <summary>Consecutive columns of one row. An even width extends one further to the right.</summary>
    public static IReadOnlyList<HexCell> Wall(Board board, HexCell center, int width)
    {
        var cells = new List<HexCell>();
        var firstCol = center.Col - (width - 1) / 2;
        for (var i = 0; i < width; i++)
        {
            AddIfInside(board, cells, HexCell.FromOffset(firstCol + i, center.Row));
        }

        return cells;
    }

    /// <summary>
    /// Starts on the target and jumps to the nearest enemy not yet hit within maxHop of the
    /// previous one. count includes the first target. Ties take the lowest (row, col).
    /// </summary>
    public static IReadOnlyList<HexCell> Chain(
        Board board, HexCell target, IReadOnlyList<HexCell> enemies, int count, int maxHop)
    {
        var cells = new List<HexCell>();
        if (count <= 0 || !board.Contains(target))
        {
            return cells;
        }

        cells.Add(target);
        var current = target;
        while (cells.Count < count)
        {
            HexCell? next = null;
            var nextDistance = int.MaxValue;
            foreach (var enemy in enemies)
            {
                var distance = current.DistanceTo(enemy);
                if (distance > maxHop || !board.Contains(enemy) || cells.Contains(enemy))
                {
                    continue;
                }

                if (distance < nextDistance
                    || (distance == nextDistance && HexCell.CompareByRowCol(enemy, next!.Value) < 0))
                {
                    next = enemy;
                    nextDistance = distance;
                }
            }

            if (next is null)
            {
                break;
            }

            current = next.Value;
            cells.Add(current);
        }

        return cells;
    }

    private static void AddIfInside(Board board, List<HexCell> cells, HexCell cell)
    {
        if (board.Contains(cell))
        {
            cells.Add(cell);
        }
    }
}
