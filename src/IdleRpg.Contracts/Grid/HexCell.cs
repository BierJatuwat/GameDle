using System;

namespace IdleRpg.Core;

/// <summary>A hex in axial coordinates. Offset coordinates are odd-r (odd rows shifted right).</summary>
public readonly record struct HexCell(int Q, int R)
{
    public const int DirectionCount = 6;

    // The index order is part of the rules: it breaks ties (docs/engine/02 section 2).
    private static readonly HexCell[] Offsets =
    {
        new(1, 0), new(0, 1), new(-1, 1), new(-1, 0), new(0, -1), new(1, -1),
    };

    public int Col => Q + (R - (R & 1)) / 2;

    public int Row => R;

    public static HexCell FromOffset(int col, int row) => new(col - (row - (row & 1)) / 2, row);

    /// <summary>Unit step for a direction; any integer is wrapped into 0-5.</summary>
    public static HexCell Direction(int direction) => Offsets[WrapDirection(direction)];

    public static int WrapDirection(int direction) =>
        ((direction % DirectionCount) + DirectionCount) % DirectionCount;

    /// <summary>Orders cells by (row, col).</summary>
    public static int CompareByRowCol(HexCell a, HexCell b) =>
        a.Row != b.Row ? a.Row.CompareTo(b.Row) : a.Col.CompareTo(b.Col);

    public HexCell Offset(int direction, int steps = 1)
    {
        var d = Direction(direction);
        return new HexCell(Q + d.Q * steps, R + d.R * steps);
    }

    public HexCell Neighbor(int direction) => Offset(direction);

    public int DistanceTo(HexCell other)
    {
        var dq = Q - other.Q;
        var dr = R - other.R;
        return Math.Max(Math.Abs(dq), Math.Max(Math.Abs(dr), Math.Abs(dq + dr)));
    }

    /// <summary>The direction whose neighbor is closest to the target; ties take the lowest index.</summary>
    public int DirectionTo(HexCell target)
    {
        var best = 0;
        var bestDistance = int.MaxValue;
        for (var i = 0; i < DirectionCount; i++)
        {
            var distance = Neighbor(i).DistanceTo(target);
            if (distance < bestDistance)
            {
                best = i;
                bestDistance = distance;
            }
        }

        return best;
    }

    /// <summary>True when this cell is adjacent to the target and on its rear side.</summary>
    public bool IsBehind(HexCell target, int targetFacing)
    {
        if (DistanceTo(target) != 1)
        {
            return false;
        }

        var relative = WrapDirection(target.DirectionTo(this) - targetFacing);
        return relative is 2 or 3 or 4;
    }
}
