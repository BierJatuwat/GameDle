using IdleRpg.Core;
using IdleRpg.Data;
using static IdleRpg.Tests.BattleSetup;

namespace IdleRpg.Tests;

public class RunnerTests
{
    private static readonly GameData Data = GameData.Load(TestPaths.GameData);

    private static readonly StageFactory Factory =
        new(Data.Stage, Data.Enemies, Data.ClassStats.Common, Data.Combat);

    private static readonly Encounter[] Encounters = { Group("easy", "grunt", 2), Group("hard", "brute", 3) };

    private static Encounter Group(string id, string enemy, int count) =>
        new(1, id, id, "", new[] { new EncounterWave(0, new[] { new EncounterEnemy(enemy, count) }) });

    private static UnitSpec Champion(int col = 3, int hp = 100000, int atk = 1000) =>
        Player(At(col, 3), Stats(hp: hp, atk: atk, accuracyBp: 100000));

    private static UnitSpec Pet(HexCell? cell) =>
        Player(cell, Stats(), tags: UnitTag.Companion) with
        {
            Companion = new CompanionLink(0, 5000, 5000, 10000, 10000, 10000),
        };

    private static Route Route() => new(
        1,
        new[]
        {
            new RouteSegment(1, 2, new[] { new RouteChoice("a", "easy", 0) }),
            new RouteSegment(3, 5, new[] { new RouteChoice("b", "easy", 1), new RouteChoice("c", "hard", 2) }),
        },
        new[] { new RouteOverride(4, new[] { new RouteChoice("boss", "hard", 0) }) });

    private static Campaign Campaign(params string[] stages) => new(
        1, "c", "c", "", "", CampaignStatus.Published, 1, 4, 1,
        stages.Select(s => new CampaignStage(s, "", s, 1, 0)).ToList());

    [Theory]
    [InlineData(2, "a")]
    [InlineData(4, "boss")]
    [InlineData(6, "b")]
    [InlineData(7, "boss")]
    [InlineData(8, "b")]
    [InlineData(10, "boss")]
    public void Past_the_last_segment_its_pattern_goes_round(int stage, string first) =>
        Assert.Equal(first, RoutePlan.Choices(Route(), stage)[0].Name);

    [Fact]
    public void A_route_takes_the_pick_and_keeps_raising_the_level_past_its_end()
    {
        var picks = new Dictionary<int, int> { [8] = 1 };
        var runner = StageRunner.OnRoute(
            Factory, Data.Stage.BetweenStages, Route(), Encounters, picks, new[] { Champion() }, 1,
            BattleEngine.Run, startStage: 8);

        var run = runner.RunNext();

        var brute = run.Input.Units.First(u => u.Side == Side.Enemy);
        Assert.Equal("brute", brute.Name);
        Assert.Equal(Factory.EnemyAtLevel("brute", 10).Stats.MaxHp, brute.Stats.MaxHp);
        Assert.Equal(9, run.NextStage);
    }

    [Fact]
    public void Losing_on_a_route_steps_back_one_stage()
    {
        var runner = StageRunner.OnRoute(
            Factory, Data.Stage.BetweenStages, Route(), Encounters, new Dictionary<int, int>(),
            new[] { Champion(hp: 1, atk: 1) }, 1, BattleEngine.Run, startStage: 3);

        Assert.Equal(2, runner.RunNext().NextStage);
    }

    [Fact]
    public void Levels_never_go_under_1()
    {
        var group = new Encounter(1, "g", "g", "", new[]
        {
            new EncounterWave(0, new[] { new EncounterEnemy("grunt", 1) { LevelOffset = -50 } }),
        });

        var input = Factory.CreateEncounter(group, 3, new[] { Champion() }, 1);

        Assert.Equal(190, input.Units.Last().Stats.MaxHp);
    }

    [Fact]
    public void An_encounter_keeps_its_cells_and_holds_back_what_the_board_cannot()
    {
        var group = new Encounter(1, "g", "g", "", new[]
        {
            new EncounterWave(0, new[] { new EncounterEnemy("archer", 16) { Cells = new[] { At(2, 4) } } }),
            new EncounterWave(2, new[] { new EncounterEnemy("grunt", 2) }),
        });

        var input = Factory.CreateEncounter(group, 1, new[] { Champion() }, 1);

        Assert.Equal(At(2, 4), input.Units[1].StartCell);
        Assert.Equal(15, input.Units.Count);
        Assert.Equal(2, input.Reserves.Count);
        Assert.Equal(2, Assert.Single(input.Waves).Units.Count);
        Assert.Equal(BattleOutcome.Victory, BattleEngine.Run(input).Outcome);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void A_campaign_is_completed_by_a_party_of_any_size(int size)
    {
        var members = Enumerable.Range(0, size).Select(i => (IReadOnlyList<UnitSpec>)new[] { Champion(i) }).ToList();
        var party = PartySetup.Combine(members, Data.Combat.Board);
        var run = new CampaignRunner(Factory, Encounters, BattleEngine.Run).Run(Campaign("easy", "hard"), party, 5);

        Assert.True(run.Completed);
        Assert.Equal(2, run.Stages.Count);
    }

    [Fact]
    public void A_lost_stage_ends_the_run()
    {
        var party = new[] { Champion(hp: 1, atk: 1) };
        var run = new CampaignRunner(Factory, Encounters, BattleEngine.Run).Run(Campaign("hard", "easy"), party, 5);

        Assert.False(run.Completed);
        Assert.Single(run.Stages);
    }

    [Fact]
    public void The_same_seed_runs_the_same_campaign()
    {
        var runner = new CampaignRunner(Factory, Encounters, BattleEngine.Run);
        string Log() => string.Join("\n", runner.Run(Campaign("easy", "hard"), new[] { Champion(atk: 100) }, 9)
            .Stages.Select(s => EventLogSerializer.Serialize(s.Result.Events)));

        Assert.Equal(Log(), Log());
    }

    [Fact]
    public void Two_characters_each_keep_their_own_companion()
    {
        var members = new IReadOnlyList<UnitSpec>[]
        {
            new[] { Champion(1), Pet(At(1, 2)) },
            new[] { Champion(2, hp: 40000), Pet(At(1, 2)) },
        };

        var party = PartySetup.Combine(members, Data.Combat.Board);
        var run = new CampaignRunner(Factory, Encounters, BattleEngine.Run).Run(Campaign("easy"), party, 1);
        var stats = run.Stages[0].Result.Stats;

        Assert.Equal(new[] { 0, 1 }, party.Skip(2).Select(p => p.Companion!.Owner));
        Assert.Equal(4, party.Select(p => p.StartCell).Distinct().Count());
        Assert.Equal(50000, stats[2].MaxHp);
        Assert.Equal(20000, stats[3].MaxHp);
    }

    [Fact]
    public void Three_characters_may_not_bring_a_companion()
    {
        var members = new IReadOnlyList<UnitSpec>[]
        {
            new[] { Champion(1), Pet(At(1, 2)) }, new[] { Champion(2) }, new[] { Champion(3) },
        };

        Assert.Throws<ArgumentException>(() => PartySetup.Combine(members, Data.Combat.Board));
    }
}
