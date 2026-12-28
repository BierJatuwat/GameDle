using IdleRpg.Core;
using IdleRpg.Sim;

namespace IdleRpg.Tests;

/// <summary>Task 24: counting the big moves a character got out of.</summary>
public class MobilityStudyTests
{
    private static readonly HexCell In = HexCell.FromOffset(3, 1);

    private static readonly HexCell Out = HexCell.FromOffset(0, 1);

    private static SpawnEvent Spawn(int id, Side side, HexCell cell) =>
        new(0, id, side, "u", cell, 100, 100, 0, 0);

    private static List<BattleEvent> Fight(params BattleEvent[] after) => new BattleEvent[]
    {
        Spawn(1, Side.Player, In), Spawn(2, Side.Enemy, HexCell.FromOffset(3, 6)),
        new CastStartEvent(0, 2, "slam", 1, 0, 2000, new[] { In }),
    }.Concat(after).ToList();

    private static CastEvent Resolve() => new(2000, 2, "slam", 1, 0, new[] { In }, 0);

    private static MobilityEvent Step(HexCell from, HexCell to) =>
        new(500, 1, "tumble", MobilityStyle.Roll, from, to, 0);

    [Fact]
    public void Leaving_the_area_before_it_goes_off_is_one_dodge()
    {
        Assert.Equal(1, Balance.CountDodges(Fight(Step(In, Out), Resolve()), 1));
        Assert.Equal(0, Balance.CountDodges(Fight(Resolve()), 1));
        Assert.Equal(0, Balance.CountDodges(Fight(Step(In, Out), Step(Out, In), Resolve()), 1));
        Assert.Equal(0, Balance.CountDodges(Fight(Step(In, Out), new CastInterruptedEvent(600, 2, "slam", default)), 1));
    }

    [Fact]
    public void Walking_back_into_a_dodged_cast_is_counted()
    {
        MoveEvent Walk(int ms) => new(600, 1, Out, In, ms, 0);

        Assert.Equal(1, Balance.CountWalkedBack(Fight(Step(In, Out), Walk(500), Resolve()), 1));
        // Never left, moved back by a skill, or pushed back: none of these is walking back.
        Assert.Equal(0, Balance.CountWalkedBack(Fight(Resolve()), 1));
        Assert.Equal(0, Balance.CountWalkedBack(Fight(Step(In, Out), Step(Out, In), Resolve()), 1));
        Assert.Equal(0, Balance.CountWalkedBack(Fight(Step(In, Out), Walk(0), Resolve()), 1));
    }
}
