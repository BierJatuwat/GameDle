using IdleRpg.Core;

namespace IdleRpg.Tests;

public class HexCellTests
{
    private static readonly Board Board = new(7, 8);

    [Fact]
    public void Offset_round_trips_for_all_56_cells()
    {
        var count = 0;
        for (var row = 0; row < 8; row++)
        {
            for (var col = 0; col < 7; col++)
            {
                var cell = HexCell.FromOffset(col, row);
                Assert.Equal((col, row), (cell.Col, cell.Row));
                count++;
            }
        }

        Assert.Equal(56, count);
        Assert.Equal(56, Board.Cells().Distinct().Count());
    }

    [Fact]
    public void Distance_is_symmetric_and_neighbors_are_one_away()
    {
        foreach (var a in Board.Cells())
        {
            foreach (var b in Board.Cells())
            {
                Assert.Equal(a.DistanceTo(b), b.DistanceTo(a));
            }

            for (var d = 0; d < 6; d++)
            {
                Assert.Equal(1, a.DistanceTo(a.Neighbor(d)));
            }
        }
    }

    [Fact]
    public void Odd_rows_are_shifted_right()
    {
        // (col 0, row 1) sits between columns 0 and 1 of row 0.
        var cell = HexCell.FromOffset(0, 1);

        Assert.Equal(1, cell.DistanceTo(HexCell.FromOffset(0, 0)));
        Assert.Equal(1, cell.DistanceTo(HexCell.FromOffset(1, 0)));
    }

    [Fact]
    public void DirectionTo_points_at_the_target_and_breaks_ties_low()
    {
        var origin = new HexCell(0, 0);
        for (var d = 0; d < 6; d++)
        {
            Assert.Equal(d, origin.DirectionTo(origin.Offset(d, 3)));
        }

        // (1,1) is equally close through directions 0 and 1.
        Assert.Equal(0, origin.DirectionTo(new HexCell(1, 1)));
    }

    [Fact]
    public void IsBehind_covers_the_three_rear_neighbors()
    {
        var target = HexCell.FromOffset(3, 4);
        for (var facing = 0; facing < 6; facing++)
        {
            for (var relative = 0; relative < 6; relative++)
            {
                var attacker = target.Neighbor(facing + relative);
                Assert.Equal(relative is 2 or 3 or 4, attacker.IsBehind(target, facing));
            }

            Assert.False(target.Offset(facing + 3, 2).IsBehind(target, facing));
        }
    }
}
