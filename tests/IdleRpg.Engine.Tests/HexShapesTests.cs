using IdleRpg.Core;

namespace IdleRpg.Tests;

public class HexShapesTests
{
    private static readonly Board Board = new(7, 8);

    private static HexCell At(int col, int row) => HexCell.FromOffset(col, row);

    [Theory]
    [InlineData(1, 7)]
    [InlineData(2, 19)]
    public void Circle_size_away_from_edges(int radius, int expected)
    {
        Assert.Equal(expected, HexShapes.Circle(Board, At(3, 3), radius).Count);
    }

    [Theory]
    [InlineData(1, 3)]
    [InlineData(2, 8)]
    [InlineData(3, 15)]
    public void Cone_size_away_from_edges(int depth, int expected)
    {
        for (var d = 0; d < 6; d++)
        {
            var cells = HexShapes.Cone(Board, At(3, 4), d, depth);
            Assert.Equal(expected, cells.Count);
            Assert.Equal(expected, cells.Distinct().Count());
            Assert.DoesNotContain(At(3, 4), cells);
        }
    }

    [Fact]
    public void Cells_outside_the_board_are_dropped()
    {
        Assert.Equal(3, HexShapes.Circle(Board, At(0, 0), 1).Count);
        Assert.Empty(HexShapes.Single(Board, At(-1, 0)));
        Assert.Empty(HexShapes.Line(Board, At(6, 0), 0, 3));
    }

    [Fact]
    public void Line_excludes_the_origin_and_runs_outward()
    {
        var cells = HexShapes.Line(Board, At(1, 2), 0, 3);

        Assert.Equal(new[] { At(2, 2), At(3, 2), At(4, 2) }, cells);
    }

    [Theory]
    [InlineData(5, 1, 5)]
    [InlineData(4, 2, 5)]
    public void Wall_is_one_row_centered_on_the_cell(int width, int firstCol, int lastCol)
    {
        var cells = HexShapes.Wall(Board, At(3, 2), width);

        Assert.Equal(Enumerable.Range(firstCol, lastCol - firstCol + 1).Select(c => At(c, 2)), cells);
    }

    [Fact]
    public void Chain_hops_to_the_nearest_unhit_enemy_within_range()
    {
        var enemies = new[] { At(6, 7), At(3, 4), At(2, 4), At(1, 4), At(4, 4) };

        var cells = HexShapes.Chain(Board, At(3, 4), enemies, 10, 2);

        // From (3,4) both neighbors tie, so the lower column goes first; (6,7) is too far.
        Assert.Equal(new[] { At(3, 4), At(2, 4), At(1, 4) }, cells.Take(3));
        Assert.DoesNotContain(At(6, 7), cells);
        Assert.Equal(cells.Count, cells.Distinct().Count());
    }

    [Fact]
    public void Chain_stops_at_count()
    {
        var enemies = new[] { At(1, 4), At(2, 4), At(3, 4) };

        Assert.Equal(2, HexShapes.Chain(Board, At(1, 4), enemies, 2, 2).Count);
    }

    [Fact]
    public void Best_direction_hits_the_most_enemies()
    {
        var origin = At(3, 3);
        var enemies = new[] { origin.Offset(3), origin.Offset(1), origin.Offset(1, 2) };

        var aim = AreaAim.BestDirection(d => HexShapes.Line(Board, origin, d, 2), enemies, enemies[0]);

        Assert.Equal((1, 2), (aim.Choice, aim.Hits));
    }

    [Fact]
    public void Aim_ties_prefer_the_current_target_then_lowest_index()
    {
        var origin = At(3, 3);
        var enemies = new[] { origin.Offset(1), origin.Offset(4) };
        Func<int, IReadOnlyList<HexCell>> line = d => HexShapes.Line(Board, origin, d, 1);

        Assert.Equal(4, AreaAim.BestDirection(line, enemies, enemies[1]).Choice);
        Assert.Equal(1, AreaAim.BestDirection(line, enemies, null).Choice);
    }

    [Fact]
    public void Best_center_ties_take_lowest_row_then_col()
    {
        var enemies = new[] { At(3, 4) };
        var centers = Board.Cells().Reverse();

        var aim = AreaAim.BestCenter(centers, c => HexShapes.Circle(Board, c, 1), enemies, null)!;

        Assert.Equal(HexShapes.Circle(Board, At(3, 4), 1)[0], aim.Choice);
        Assert.Equal(1, aim.Hits);
        Assert.Null(AreaAim.BestCenter(Array.Empty<HexCell>(), c => HexShapes.Single(Board, c), enemies, null));
    }
}
