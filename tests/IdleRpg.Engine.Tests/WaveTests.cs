using IdleRpg.Core;
using static IdleRpg.Tests.BattleSetup;

namespace IdleRpg.Tests;

public class WaveTests
{
    private static UnitSpec Hero => Player(At(3, 3), Stats(hp: 100000, atk: 1000, accuracyBp: 100000));

    private static UnitSpec Weak(HexCell? cell = null) => Enemy(cell, Stats(hp: 10, atk: 1));

    private static BattleInput Waves(
        IReadOnlyList<UnitSpec> first, int maxEnemies, params BattleWave[] waves) =>
        Input(first.Prepend(Hero).ToList(), maxEnemies: maxEnemies) with { Waves = waves };

    private static int AliveWhenWaveArrives(BattleResult result)
    {
        var at = result.Events.ToList().FindIndex(e => e is WaveEvent);
        var before = result.Events.Take(at).ToList();
        return before.OfType<SpawnEvent>().Count(s => s.Side == Side.Enemy) - before.OfType<DeathEvent>().Count();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void A_wave_comes_in_when_no_more_than_its_number_are_left(int left)
    {
        var first = new[] { Weak(At(1, 5)), Weak(At(3, 5)), Weak(At(5, 5)) };
        var result = BattleEngine.Run(Waves(first, 14, new BattleWave(left, new[] { Weak(), Weak() })));

        Assert.Equal(left, AliveWhenWaveArrives(result));
        Assert.Equal(2, result.Events.OfType<WaveEvent>().Single().Count);
    }

    [Fact]
    public void The_fight_is_not_won_until_the_last_wave_is_gone()
    {
        var result = BattleEngine.Run(Waves(
            new[] { Weak(At(3, 5)) }, 14, new BattleWave(0, new[] { Weak() }), new BattleWave(0, new[] { Weak() })));

        Assert.Equal(BattleOutcome.Victory, result.Outcome);
        Assert.Equal(2, result.Events.OfType<WaveEvent>().Count());
        Assert.Equal(3, result.Events.OfType<DeathEvent>().Count());
    }

    [Fact]
    public void A_full_board_keeps_the_rest_of_a_wave_waiting()
    {
        var first = new[] { Weak(At(2, 5)), Weak(At(4, 5)) };
        var result = BattleEngine.Run(Waves(first, 2, new BattleWave(1, new[] { Weak(), Weak(), Weak() })));

        Assert.Equal(1, result.Events.OfType<WaveEvent>().First().Count);
        Assert.Equal(3, result.Events.OfType<WaveEvent>().Sum(w => w.Count));
        Assert.Equal(BattleOutcome.Victory, result.Outcome);
    }

    [Fact]
    public void A_taken_cell_gives_the_nearest_free_spawn_cell()
    {
        // The wave comes while the second of the first wave still stands where it wants to.
        var holder = Enemy(At(3, 7), Stats(hp: 100000, atk: 1, range: 0));
        var rooted = holder with { Stats = holder.Stats with { MoveMsPerHex = 1000000 } };
        var result = BattleEngine.Run(Waves(
            new[] { rooted, Weak(At(3, 4)) }, 14, new BattleWave(1, new[] { Weak(At(3, 7)) })));

        var newcomer = result.Events.SkipWhile(e => e is not WaveEvent).OfType<SpawnEvent>().First();
        Assert.Equal(1, newcomer.Cell.DistanceTo(At(3, 7)));
        Assert.InRange(newcomer.Cell.Row, 5, 7);
    }
}
