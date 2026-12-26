using System.Text;
using IdleRpg.Core;
using static IdleRpg.Tests.BattleSetup;

namespace IdleRpg.Tests;

public class BattleEngineTests
{
    private static BattleInput Skirmish(ulong seed) => Input(
        new[]
        {
            Player(At(2, 2)), Player(At(4, 1), Stats(range: 4), Behavior.KeepDistance),
            Enemy(null), Enemy(null), Enemy(null),
        },
        seed,
        new[] { Enemy(null), Enemy(null) },
        maxEnemies: 3);

    private static byte[] Log(BattleInput input) =>
        Encoding.UTF8.GetBytes(EventLogSerializer.Serialize(BattleEngine.Run(input).Events));

    [Fact]
    public void Same_input_gives_identical_logs_100_times()
    {
        var first = Log(Skirmish(7));
        Assert.NotEmpty(first);
        for (var i = 0; i < 99; i++)
        {
            Assert.Equal(first, Log(Skirmish(7)));
        }
    }

    [Fact]
    public void Different_seed_gives_a_different_log()
    {
        Assert.NotEqual(Log(Skirmish(7)), Log(Skirmish(8)));
    }

    [Fact]
    public void Events_are_in_time_order_and_end_last()
    {
        var result = BattleEngine.Run(Skirmish(3));

        Assert.Equal(result.Events.Select(e => e.T).Order(), result.Events.Select(e => e.T));
        var end = Assert.IsType<EndEvent>(result.Events[^1]);
        Assert.Equal((result.Outcome, result.DurationMs), (end.Outcome, end.T));
    }

    [Fact]
    public void Serializer_writes_fields_in_a_fixed_order()
    {
        var text = EventLogSerializer.Serialize(new BattleEvent[]
        {
            new SpawnEvent(0, 1, Side.Player, "a \"b\"", At(3, 0), 1, 5, 9),
            new DamageEvent(100, 1, 2, "basic", 30, 0, 70, true, AtkType.M),
        });

        Assert.Equal(
            "t=0 type=spawn unit=1 side=player name=\"a \\\"b\\\"\" cell=3,0 facing=1 hp=5 maxHp=9\n"
            + "t=100 type=damage unit=1 target=2 source=\"basic\" amount=30 absorbed=0 hpLeft=70 crit=1 atk=M\n",
            text);
    }

    [Fact]
    public void No_two_units_ever_share_a_cell_in_200_random_fights()
    {
        var rng = new Pcg32(2024);
        var behaviors = Enum.GetValues<Behavior>();
        var cells = new Board(7, 8).Cells().ToList();
        for (var fight = 0; fight < 200; fight++)
        {
            UnitStats Random() => Stats(
                hp: rng.NextInt(50, 600), atk: rng.NextInt(20, 120), range: rng.NextInt(1, 4),
                intervalMs: rng.NextInt(5, 20) * 100, moveMs: rng.NextInt(2, 8) * 100);
            Behavior Any() => behaviors[rng.NextInt(0, behaviors.Length - 1)];

            var free = cells.Where(c => c.Row < 4).ToList();
            var units = new List<UnitSpec>();
            for (var i = rng.NextInt(1, 6); i > 0; i--)
            {
                var index = rng.NextInt(0, free.Count - 1);
                units.Add(Player(free[index], Random(), Any()));
                free.RemoveAt(index);
            }

            for (var i = rng.NextInt(1, 10); i > 0; i--)
            {
                units.Add(Enemy(null, Random(), Any()));
            }

            var reserves = Enumerable.Range(0, rng.NextInt(0, 10)).Select(_ => Enemy(null, Random(), Any())).ToList();
            var maxEnemies = rng.NextInt(1, 14);

            var result = BattleEngine.Run(Input(units, (ulong)fight, reserves, maxEnemies));

            var replay = new Replay();
            foreach (var e in result.Events)
            {
                replay.Apply(e);
                if (e is MoveEvent or SpawnEvent)
                {
                    Assert.Equal(replay.Cells.Count, replay.Cells.Values.Distinct().Count());
                }
            }
        }
    }

    [Fact]
    public void Frontline_closes_to_adjacent_before_attacking()
    {
        var replay = new Replay();
        foreach (var e in Run(Player(At(0, 0)), Enemy(At(6, 7))).Events)
        {
            if (e is BasicAttackEvent attack)
            {
                Assert.Equal(1, replay.Cells[attack.UnitId].DistanceTo(replay.Cells[attack.TargetId]));
                return;
            }

            replay.Apply(e);
        }

        Assert.Fail("No attack happened.");
    }

    [Fact]
    public void Range_4_attacks_without_moving()
    {
        var events = Run(
            Player(At(3, 2), Stats(range: 4)),
            Enemy(At(3, 6), Stats(range: 4))).Events;

        Assert.DoesNotContain(events, e => e is MoveEvent);
        Assert.Contains(events, e => e is BasicAttackEvent { T: 0, UnitId: 1 });
    }

    [Fact]
    public void Keep_distance_retreats_at_most_once_per_3_seconds()
    {
        var events = Run(
            Player(At(3, 1), Stats(hp: 100000, atk: 1, range: 4), Behavior.KeepDistance),
            Enemy(At(3, 5), Stats(hp: 100000, atk: 1, moveMs: 800))).Events;

        var replay = new Replay();
        var retreats = new List<int>();
        foreach (var e in events)
        {
            // In range and adjacent, the only reason to move is to retreat.
            if (e is MoveEvent { UnitId: 1 } move && replay.Cells[1].DistanceTo(replay.Cells[2]) == 1)
            {
                retreats.Add(move.T);
                Assert.True(move.To.DistanceTo(replay.Cells[2]) >= 2);
            }

            replay.Apply(e);
        }

        Assert.True(retreats.Count >= 2, $"only {retreats.Count} retreats");
        Assert.All(retreats.Zip(retreats.Skip(1)), pair => Assert.True(pair.Second - pair.First >= 3000));
    }

    // The dummy reaches everywhere, so it never moves and only turns when it attacks at t=0.
    private static UnitSpec Dummy(HexCell cell) =>
        Enemy(cell, Stats(hp: 100000, atk: 1, range: 20, intervalMs: 1_000_000));

    [Fact]
    public void Flanker_attacks_from_behind_when_the_cell_is_free()
    {
        var events = Run(Player(At(3, 0), behavior: Behavior.Flanker), Dummy(At(3, 4))).Events;

        var replay = new Replay();
        foreach (var e in events)
        {
            if (e is BasicAttackEvent { UnitId: 1 })
            {
                Assert.True(replay.Cells[1].IsBehind(replay.Cells[2], replay.Facing[2]));
                return;
            }

            replay.Apply(e);
        }

        Assert.Fail("The flanker never attacked.");
    }

    [Fact]
    public void Flanker_still_attacks_when_the_rear_is_full()
    {
        var target = At(3, 4);
        var units = new List<UnitSpec> { Player(At(3, 0), behavior: Behavior.Flanker), Dummy(target) };
        // The dummy faces down the board (towards the flanker), so these three are its rear.
        var facing = target.DirectionTo(At(3, 0));
        units.AddRange(new[] { 2, 3, 4 }.Select(
            r => Enemy(target.Neighbor(facing + r), Stats(hp: 100000, atk: 1, range: 20))));

        var events = BattleEngine.Run(Input(units)).Events;

        Assert.Contains(events, e => e is BasicAttackEvent { UnitId: 1 });
    }

    [Fact]
    public void Guard_back_stays_near_the_rearmost_ally()
    {
        var events = Run(
            Player(At(3, 0), Stats(hp: 100000, range: 20), Behavior.Frontline),
            Player(At(3, 1), Stats(), Behavior.GuardBack),
            Dummy(At(3, 6))).Events;

        var replay = new Replay();
        foreach (var e in events)
        {
            replay.Apply(e);
            if (e is MoveEvent { UnitId: 2 })
            {
                Assert.True(replay.Cells[2].DistanceTo(replay.Cells[1]) <= 2);
            }
        }
    }

    [Fact]
    public void Both_sides_falling_together_is_a_defeat()
    {
        var dead = Player(At(3, 0)) with { StartHp = 0 };
        var alsoDead = Enemy(At(3, 6)) with { StartHp = 0 };

        var result = Run(dead, alsoDead);

        Assert.Equal((BattleOutcome.Defeat, EndReason.Elimination), (result.Outcome, result.Reason));
        Assert.Equal(2, result.Events.Count(e => e is DeathEvent));
    }

    [Fact]
    public void Running_out_of_time_is_a_defeat()
    {
        var tough = Stats(hp: 1_000_000, atk: 1);

        var result = Run(Player(At(3, 3), tough), Enemy(At(3, 4), tough));

        Assert.Equal(
            (BattleOutcome.Defeat, EndReason.Timeout, 120000),
            (result.Outcome, result.Reason, result.DurationMs));
    }

    [Fact]
    public void Companions_alone_do_not_keep_the_fight_going()
    {
        var result = Run(
            Player(At(3, 0)) with { StartHp = 0 },
            Player(At(2, 0), tags: UnitTag.Companion),
            Enemy(At(3, 6)));

        Assert.Equal(BattleOutcome.Defeat, result.Outcome);
    }

    [Fact]
    public void Ids_go_to_characters_then_companions_then_enemies()
    {
        var events = Run(Enemy(At(3, 6)), Player(At(2, 0), tags: UnitTag.Companion), Player(At(3, 0))).Events;

        var spawns = events.OfType<SpawnEvent>().OrderBy(s => s.UnitId).ToList();
        Assert.Equal(new[] { At(3, 0), At(2, 0), At(3, 6) }, spawns.Select(s => s.Cell));
    }

    [Fact]
    public void Reserves_enter_as_room_appears()
    {
        var weak = Stats(hp: 1);
        var result = BattleEngine.Run(Input(
            new[] { Player(At(3, 0), Stats(hp: 100000, range: 20, accuracyBp: 20000)), Enemy(null, weak) },
            reserves: new[] { Enemy(null, weak), Enemy(null, weak) },
            maxEnemies: 1));

        Assert.Equal(BattleOutcome.Victory, result.Outcome);
        Assert.Equal(new[] { 1, 2 }, result.Events.OfType<WaveEvent>().Select(w => w.Wave));
        var replay = new Replay();
        foreach (var e in result.Events)
        {
            replay.Apply(e);
            Assert.True(replay.Cells.Count <= 2);
        }

        Assert.All(result.Events.OfType<SpawnEvent>().Where(s => s.Side == Side.Enemy),
            s => Assert.InRange(s.Cell.Row, 5, 7));
    }

    /// <summary>Tracks positions and facing from the event log alone.</summary>
    private sealed class Replay
    {
        public Dictionary<int, HexCell> Cells { get; } = new();

        public Dictionary<int, int> Facing { get; } = new();

        public void Apply(BattleEvent e)
        {
            switch (e)
            {
                case SpawnEvent s:
                    Cells.Add(s.UnitId, s.Cell);
                    Facing[s.UnitId] = s.Facing;
                    break;
                case MoveEvent m:
                    Assert.Equal(m.From, Cells[m.UnitId]);
                    Assert.Equal(1, m.From.DistanceTo(m.To));
                    Cells[m.UnitId] = m.To;
                    Facing[m.UnitId] = m.Facing;
                    break;
                case BasicAttackEvent a:
                    Facing[a.UnitId] = a.Facing;
                    break;
                case DeathEvent d:
                    Cells.Remove(d.UnitId);
                    break;
            }
        }
    }
}
