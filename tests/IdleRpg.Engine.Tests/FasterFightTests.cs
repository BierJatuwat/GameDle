using IdleRpg.Core;

namespace IdleRpg.Tests;

/// <summary>Task 42: the quicker searches answer exactly what the plain ones did.</summary>
public class FasterFightTests
{
    private const int Cols = 7;
    private const int Rows = 8;

    private static readonly IReadOnlyList<HexCell> Cells = new Board(Cols, Rows).Cells();

    // FindPath as it was before task 42, kept here to compare with.
    private static IReadOnlyList<HexCell>? PlainPath(
        Board board, HexCell start, Func<HexCell, bool> isGoal, Func<HexCell, bool>? isBarred)
    {
        if (isGoal(start))
        {
            return Array.Empty<HexCell>();
        }

        var previous = new Dictionary<HexCell, HexCell>();
        var queue = new Queue<HexCell>();
        queue.Enqueue(start);
        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            for (var direction = 0; direction < HexCell.DirectionCount; direction++)
            {
                var next = current.Neighbor(direction);
                if (next == start || !board.IsFree(next) || previous.ContainsKey(next) || isBarred?.Invoke(next) == true)
                {
                    continue;
                }

                previous[next] = current;
                if (isGoal(next))
                {
                    var path = new List<HexCell>();
                    for (var cell = next; cell != start; cell = previous[cell])
                    {
                        path.Add(cell);
                    }

                    path.Reverse();
                    return path;
                }

                queue.Enqueue(next);
            }
        }

        return null;
    }

    private static (Board Board, HexCell Start, HashSet<HexCell> Goals, HashSet<HexCell> Barred) RandomBoard(Pcg32 rng)
    {
        var board = new Board(Cols, Rows);
        var start = Cells[rng.NextInt(0, Cells.Count - 1)];
        board.TryOccupy(start, 1);
        var taken = rng.NextInt(0, 30);
        for (var i = 0; i < taken; i++)
        {
            board.TryOccupy(Cells[rng.NextInt(0, Cells.Count - 1)], i + 2);
        }

        HashSet<HexCell> Some(int most) => Enumerable.Range(0, rng.NextInt(0, most))
            .Select(_ => Cells[rng.NextInt(0, Cells.Count - 1)]).ToHashSet();
        return (board, start, Some(8), Some(12));
    }

    [Fact]
    public void Paths_are_the_ones_the_plain_search_finds_on_random_boards()
    {
        var rng = new Pcg32(42);
        for (var i = 0; i < 4000; i++)
        {
            var (board, start, goals, barred) = RandomBoard(rng);
            Func<HexCell, bool>? bars = i % 2 == 0 ? null : barred.Contains;

            // Twice, so that what the first search left behind cannot change the second.
            for (var again = 0; again < 2; again++)
            {
                Assert.Equal(PlainPath(board, start, goals.Contains, bars), board.FindPath(start, goals.Contains, bars));
            }
        }
    }

    [Fact]
    public void The_nearest_wanted_cell_is_the_one_asking_cell_by_cell_would_pick()
    {
        var rng = new Pcg32(43);
        for (var i = 0; i < 4000; i++)
        {
            var (board, start, wanted, barred) = RandomBoard(rng);
            Func<HexCell, bool>? bars = i % 2 == 0 ? null : barred.Contains;
            var target = Cells[rng.NextInt(0, Cells.Count - 1)];
            int Rank(HexCell c) => c.DistanceTo(target) <= 2 ? 0 : 1;

            var plain = Cells
                .Where(c => board.IsFree(c) && wanted.Contains(c))
                .Select(c => (Cell: c, Path: PlainPath(board, start, x => x == c, bars)))
                .Where(w => w.Path is { Count: > 0 })
                .OrderBy(w => w.Path!.Count)
                .ThenBy(w => Rank(w.Cell))
                .ThenBy(w => w.Cell.Row)
                .ThenBy(w => w.Cell.Col)
                .Select(w => w.Path)
                .FirstOrDefault();

            Assert.Equal(plain, board.FindNearest(start, wanted.Contains, Rank, bars));
        }
    }

    [Fact]
    public void Circles_hold_the_cells_within_the_radius_by_row_and_column()
    {
        var board = new Board(Cols, Rows);
        foreach (var center in Cells)
        {
            for (var radius = 0; radius <= 4; radius++)
            {
                var expected = Cells.Where(c => c.DistanceTo(center) <= radius).ToArray();
                Assert.Equal(expected, HexShapes.Circle(board, center, radius));
                Assert.Equal(expected, HexShapes.Circle(board, center, radius));
            }
        }
    }

    [Fact]
    public void A_way_is_forgotten_when_a_cell_changes_or_the_question_does()
    {
        var board = new Board(Cols, Rows);
        var (from, goal, other) = (Cells[0], Cells[30], Cells[40]);
        board.TryOccupy(from, 1);
        board.TryOccupy(goal, 2);
        var way = new KnownWay { Version = board.Version, From = from, Goal = goal, Range = 1 };
        bool Still() => way.Answers(board.Version, from, goal, 1);

        Assert.True(Still());
        Assert.False(way.Answers(board.Version, from, other, 1));
        Assert.False(way.Answers(board.Version, from, goal, 2));
        Assert.False(way.Answers(board.Version, other, goal, 1));

        // A refused reservation changes nothing.
        Assert.False(board.TryOccupy(goal, 3));
        Assert.True(Still());

        // Somebody appears, then moves or dies.
        board.TryOccupy(other, 3);
        Assert.False(Still());
        way.Version = board.Version;
        board.Release(other);
        Assert.False(Still());

        // Nothing has been asked yet, so nothing is answered on a board in use.
        Assert.False(default(KnownWay).Answers(board.Version, default, default, 0));
    }

    [Fact]
    public void The_same_fight_run_on_many_threads_at_once_logs_the_same()
    {
        BattleInput Make()
        {
            var units = new List<UnitSpec>();
            for (var i = 0; i < 4; i++)
            {
                units.Add(BattleSetup.Player(Cells[i * 2], BattleSetup.Stats(hp: 3000, atk: 60, range: 1 + i % 3), Behavior.Frontline));
            }

            for (var i = 0; i < 12; i++)
            {
                units.Add(BattleSetup.Enemy(null, BattleSetup.Stats(hp: 500, atk: 30, range: 1 + i % 2), Behavior.Frontline));
            }

            return BattleSetup.Input(units, 7);
        }

        var expected = EventLogSerializer.Serialize(BattleEngine.Run(Make()).Events);
        var shared = Make();
        var logs = new string[32];
        Parallel.For(0, logs.Length, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
            logs[i] = EventLogSerializer.Serialize(BattleEngine.Run(i % 2 == 0 ? shared : Make()).Events));

        Assert.All(logs, log => Assert.Equal(expected, log));
    }
}
