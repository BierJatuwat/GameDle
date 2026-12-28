using System;
using System.Collections.Generic;

namespace IdleRpg.Core;

/// <summary>Bounds, cell occupancy and pathfinding. Size comes from data.</summary>
public sealed class Board
{
    private readonly int?[] _occupants;

    public Board(int cols, int rows)
    {
        if (cols <= 0 || rows <= 0)
        {
            throw new ArgumentOutOfRangeException(cols <= 0 ? nameof(cols) : nameof(rows));
        }

        Cols = cols;
        Rows = rows;
        _occupants = new int?[cols * rows];
    }

    public int Cols { get; }

    public int Rows { get; }

    public bool Contains(HexCell cell) =>
        cell.Row >= 0 && cell.Row < Rows && cell.Col >= 0 && cell.Col < Cols;

    /// <summary>Every cell, ordered by (row, col).</summary>
    public IEnumerable<HexCell> Cells()
    {
        for (var row = 0; row < Rows; row++)
        {
            for (var col = 0; col < Cols; col++)
            {
                yield return HexCell.FromOffset(col, row);
            }
        }
    }

    /// <summary>In bounds and not taken or reserved.</summary>
    public bool IsFree(HexCell cell) => Contains(cell) && _occupants[IndexOf(cell)] is null;

    public int? OccupantAt(HexCell cell) => Contains(cell) ? _occupants[IndexOf(cell)] : null;

    /// <summary>Reserves a free cell. Returns false if it is outside the board or taken.</summary>
    public bool TryOccupy(HexCell cell, int occupantId)
    {
        if (!IsFree(cell))
        {
            return false;
        }

        _occupants[IndexOf(cell)] = occupantId;
        return true;
    }

    public void Release(HexCell cell)
    {
        if (Contains(cell))
        {
            _occupants[IndexOf(cell)] = null;
        }
    }

    /// <summary>
    /// Shortest path over free cells to the first cell satisfying the goal, expanding
    /// directions 0-5 in order. The path excludes the start, is empty when the start
    /// already satisfies the goal, and is null when no goal is reachable.
    /// </summary>
    public IReadOnlyList<HexCell>? FindPath(
        HexCell start, Func<HexCell, bool> isGoal, Func<HexCell, bool>? isBarred = null)
    {
        if (!Contains(start))
        {
            throw new ArgumentOutOfRangeException(nameof(start));
        }

        if (isGoal(start))
        {
            return Array.Empty<HexCell>();
        }

        var previous = new HexCell?[Cols * Rows];
        var queue = new Queue<HexCell>();
        queue.Enqueue(start);

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            for (var direction = 0; direction < HexCell.DirectionCount; direction++)
            {
                var next = current.Neighbor(direction);
                if (next == start || !IsFree(next) || previous[IndexOf(next)] is not null || isBarred?.Invoke(next) == true)
                {
                    continue;
                }

                previous[IndexOf(next)] = current;
                if (isGoal(next))
                {
                    return BuildPath(previous, start, next);
                }

                queue.Enqueue(next);
            }
        }

        return null;
    }

    private IReadOnlyList<HexCell> BuildPath(HexCell?[] previous, HexCell start, HexCell end)
    {
        var path = new List<HexCell>();
        for (var cell = end; cell != start; cell = previous[IndexOf(cell)]!.Value)
        {
            path.Add(cell);
        }

        path.Reverse();
        return path;
    }

    private int IndexOf(HexCell cell) => cell.Row * Cols + cell.Col;
}
