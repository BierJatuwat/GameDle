using System;
using System.Collections.Generic;

namespace IdleRpg.Core;

/// <summary>Bounds, cell occupancy and pathfinding. Size comes from data.</summary>
public sealed class Board
{
    private readonly int?[] _occupants;

    // Worked out once: every cell, and the six neighbours of each (-1 off the board).
    private readonly HexCell[] _cells;
    private readonly IReadOnlyList<HexCell> _readOnlyCells;
    private readonly int[] _neighbors;

    // Scratch space for FindPath, reused by every search of this board. A cell counts as seen
    // when its mark is the number of the search under way, so nothing has to be cleared.
    private readonly int[] _seen;
    private readonly int[] _from;
    private readonly int[] _queue;
    private int _search;
    private readonly int[] _steps;

    // The circles already drawn, by centre and radius; skills ask for the same ones over and over.
    private readonly Dictionary<int, IReadOnlyList<HexCell>> _circles = new Dictionary<int, IReadOnlyList<HexCell>>();

    public Board(int cols, int rows)
    {
        if (cols <= 0 || rows <= 0)
        {
            throw new ArgumentOutOfRangeException(cols <= 0 ? nameof(cols) : nameof(rows));
        }

        Cols = cols;
        Rows = rows;
        var count = cols * rows;
        _occupants = new int?[count];
        _seen = new int[count];
        _from = new int[count];
        _queue = new int[count];
        _steps = new int[count];
        _cells = new HexCell[count];
        _neighbors = new int[count * HexCell.DirectionCount];
        for (var row = 0; row < rows; row++)
        {
            for (var col = 0; col < cols; col++)
            {
                _cells[row * cols + col] = HexCell.FromOffset(col, row);
            }
        }

        for (var i = 0; i < count; i++)
        {
            for (var direction = 0; direction < HexCell.DirectionCount; direction++)
            {
                var next = _cells[i].Neighbor(direction);
                _neighbors[i * HexCell.DirectionCount + direction] = Contains(next) ? IndexOf(next) : -1;
            }
        }

        _readOnlyCells = Array.AsReadOnly(_cells);
    }

    public int Cols { get; }

    public int Rows { get; }

    /// <summary>Goes up every time a cell is taken or freed, so an answer about ways can be kept until then.</summary>
    public int Version { get; private set; }

    public bool Contains(HexCell cell) =>
        cell.Row >= 0 && cell.Row < Rows && cell.Col >= 0 && cell.Col < Cols;

    /// <summary>Every cell, ordered by (row, col).</summary>
    public IReadOnlyList<HexCell> Cells() => _readOnlyCells;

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
        Version++;
        return true;
    }

    public void Release(HexCell cell)
    {
        if (Contains(cell))
        {
            _occupants[IndexOf(cell)] = null;
            Version++;
        }
    }

    /// <summary>
    /// Shortest path over free cells to the first cell satisfying the goal, expanding
    /// directions 0-5 in order. The path excludes the start, is empty when the start
    /// already satisfies the goal, and is null when no goal is reachable.
    /// The callbacks must not search this board themselves.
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

        var origin = IndexOf(start);
        var search = ++_search;
        _seen[origin] = search;
        _queue[0] = origin;
        var queued = 1;
        for (var head = 0; head < queued; head++)
        {
            var current = _queue[head];
            for (var direction = 0; direction < HexCell.DirectionCount; direction++)
            {
                var next = _neighbors[current * HexCell.DirectionCount + direction];
                if (next < 0 || _seen[next] == search || _occupants[next] is not null)
                {
                    continue;
                }

                if (isBarred?.Invoke(_cells[next]) == true)
                {
                    continue;
                }

                _seen[next] = search;
                _from[next] = current;
                if (isGoal(_cells[next]))
                {
                    return BuildPath(origin, next);
                }

                _queue[queued++] = next;
            }
        }

        return null;
    }

    /// <summary>
    /// The way to the wanted free cell that takes fewest steps; among equally near ones the lowest
    /// preference, then the lowest (row, col). The start never counts, and null means none can be
    /// reached. One search answers what FindPath would otherwise be asked once per cell.
    /// </summary>
    internal IReadOnlyList<HexCell>? FindNearest(
        HexCell start, Func<HexCell, bool> wanted, Func<HexCell, int> preference, Func<HexCell, bool>? isBarred)
    {
        var origin = IndexOf(start);
        var search = ++_search;
        _seen[origin] = search;
        _steps[origin] = 0;
        _queue[0] = origin;
        var queued = 1;
        var best = -1;
        var bestPreference = 0;
        for (var head = 0; head < queued; head++)
        {
            var current = _queue[head];
            // Everything found from here on is further than what is already found.
            if (best >= 0 && _steps[current] + 1 > _steps[best])
            {
                break;
            }

            for (var direction = 0; direction < HexCell.DirectionCount; direction++)
            {
                var next = _neighbors[current * HexCell.DirectionCount + direction];
                if (next < 0 || _seen[next] == search || _occupants[next] is not null
                    || isBarred?.Invoke(_cells[next]) == true)
                {
                    continue;
                }

                _seen[next] = search;
                _from[next] = current;
                _steps[next] = _steps[current] + 1;
                _queue[queued++] = next;
                if (!wanted(_cells[next]))
                {
                    continue;
                }

                var rank = preference(_cells[next]);
                if (best < 0 || rank < bestPreference || (rank == bestPreference && next < best))
                {
                    best = next;
                    bestPreference = rank;
                }
            }
        }

        return best < 0 ? null : BuildPath(origin, best);
    }

    /// <summary>The cells within radius of the centre, by (row, col).</summary>
    internal IReadOnlyList<HexCell> Within(HexCell center, int radius)
    {
        var onBoard = Contains(center);
        var key = onBoard ? radius * _cells.Length + IndexOf(center) : -1;
        if (onBoard && _circles.TryGetValue(key, out var known))
        {
            return known;
        }

        var count = 0;
        foreach (var cell in _cells)
        {
            if (cell.DistanceTo(center) <= radius)
            {
                count++;
            }
        }

        var cells = new HexCell[count];
        count = 0;
        foreach (var cell in _cells)
        {
            if (cell.DistanceTo(center) <= radius)
            {
                cells[count++] = cell;
            }
        }

        IReadOnlyList<HexCell> circle = Array.AsReadOnly(cells);
        if (onBoard)
        {
            _circles[key] = circle;
        }

        return circle;
    }

    private IReadOnlyList<HexCell> BuildPath(int origin, int end)
    {
        var length = 0;
        for (var at = end; at != origin; at = _from[at])
        {
            length++;
        }

        var path = new HexCell[length];
        for (var at = end; at != origin; at = _from[at])
        {
            path[--length] = _cells[at];
        }

        return Array.AsReadOnly(path);
    }

    private int IndexOf(HexCell cell) => cell.Row * Cols + cell.Col;
}
