using IdleRpg.Core;

namespace IdleRpg.Tests;

public class BoardTests
{
    private static HexCell At(int col, int row) => HexCell.FromOffset(col, row);

    [Fact]
    public void Occupied_cells_cannot_be_reserved_twice()
    {
        var board = new Board(7, 8);

        Assert.True(board.TryOccupy(At(2, 2), 1));
        Assert.False(board.TryOccupy(At(2, 2), 2));
        Assert.Equal(1, board.OccupantAt(At(2, 2)));
        board.Release(At(2, 2));
        Assert.True(board.IsFree(At(2, 2)));
        Assert.False(board.TryOccupy(At(7, 0), 3));
    }

    [Fact]
    public void Path_goes_around_obstacles()
    {
        var board = new Board(7, 8);
        for (var col = 0; col < 6; col++)
        {
            board.TryOccupy(At(col, 3), col);
        }

        var goal = At(0, 6);
        var path = board.FindPath(At(0, 0), c => c == goal);

        Assert.NotNull(path);
        Assert.Contains(At(6, 3), path);
        Assert.Equal(goal, path[^1]);
        var previous = At(0, 0);
        foreach (var step in path)
        {
            Assert.Equal(1, previous.DistanceTo(step));
            Assert.True(board.IsFree(step));
            previous = step;
        }
    }

    [Fact]
    public void Path_is_null_when_unreachable()
    {
        var board = new Board(7, 8);
        for (var col = 0; col < 7; col++)
        {
            board.TryOccupy(At(col, 3), col);
        }

        Assert.Null(board.FindPath(At(0, 0), c => c == At(0, 6)));
    }

    [Fact]
    public void Path_is_empty_when_already_at_the_goal()
    {
        var board = new Board(7, 8);

        Assert.Empty(board.FindPath(At(1, 1), c => c == At(1, 1))!);
    }

    [Fact]
    public void Path_ties_follow_direction_order()
    {
        var board = new Board(7, 8);
        var start = At(3, 3);
        var goal = new HexCell(start.Q + 1, start.R + 1);

        var path = board.FindPath(start, c => c == goal)!;

        Assert.Equal(new[] { start.Neighbor(0), goal }, path);
    }
}
