using IdleRpg.Core;
using IdleRpg.Data;
using static IdleRpg.Tests.BattleSetup;

namespace IdleRpg.Tests;

public class StageTests
{
    private static readonly GameData Data = GameData.Load(TestPaths.Data);

    private static readonly StageFactory Factory =
        new(Data.Stage, Data.Enemies, Data.ClassStats.Common, Data.Combat);

    private static UnitSpec Champion(int hp = 100000, int atk = 1000) =>
        Player(At(3, 3), Stats(hp: hp, atk: atk, accuracyBp: 100000));

    // Never attacks and never moves.
    private static UnitSpec Rooted(HexCell cell, params EquippedSkill[] skills) =>
        Player(cell, Stats(hp: 100000, range: 0)) with { Skills = skills };

    private static EquippedSkill Custom(EffectDef effect, Affects affects, int readyAtMs) =>
        new(
            new SkillDef(
                "trick", "trick", SkillKind.Active, Array.Empty<SkillClassDef>(), 20,
                SkillCategory.SingleDamage, NoteType.Control, new[] { SkillTag.Spell }, 60000, 0, 0, false,
                new TargetingDef(4, new ShapeDef(ShapeType.Single), affects, false), new[] { effect }),
            1, InitialCooldownMs: readyAtMs);

    [Fact]
    public void Stage_1_swarm_has_20_enemies_and_never_more_than_14_at_once()
    {
        var result = BattleEngine.Run(Factory.Create(1, "swarm", new[] { Champion() }, seed: 3));

        var enemies = new HashSet<int>();
        var alive = 0;
        var most = 0;
        foreach (var tick in result.Events.GroupBy(e => e.T))
        {
            foreach (var e in tick)
            {
                if (e is SpawnEvent { Side: Side.Enemy } spawn)
                {
                    enemies.Add(spawn.UnitId);
                    alive++;
                }
                else if (e is DeathEvent death && enemies.Contains(death.UnitId))
                {
                    alive--;
                }

                most = Math.Max(most, alive);
            }
        }

        Assert.Equal(20, enemies.Count);
        Assert.Equal(14, most);
        Assert.Equal(BattleOutcome.Victory, result.Outcome);
        Assert.All(
            result.Events.OfType<SpawnEvent>().Where(s => s.Side == Side.Enemy),
            s => Assert.InRange(s.Cell.Row, 5, 7));
    }

    [Fact]
    public void Growth_compounds_in_integers()
    {
        Assert.Equal(10000, Factory.GrowthBp(1));
        Assert.Equal(10600, Factory.GrowthBp(2));
        Assert.InRange(Factory.GrowthBp(11), 17800, 17910);

        var enemy = Factory.Create(2, "squad", new[] { Champion() }, 1).Units.First(u => u.Side == Side.Enemy);
        Assert.Equal((201, 23), (enemy.Stats.MaxHp, enemy.Stats.PAtk));
    }

    [Fact]
    public void Slam_can_be_interrupted_by_a_stun()
    {
        var stun = Custom(
            new StatusEffect(StatusId.Stun, 1000, 0, new ScaledValue(10000, 0)), Affects.Enemies, 4500);

        var result = BattleEngine.Run(Factory.Create(1, "single", new[] { Rooted(At(3, 5), stun) }, 1));

        var start = result.Events.OfType<CastStartEvent>().First(c => c.SkillId == "slam");
        Assert.Equal((4000, 1200), (start.T, start.CastMs));
        var interrupted = result.Events.OfType<CastInterruptedEvent>().First();
        Assert.Equal((4500, "slam"), (interrupted.T, interrupted.SkillId));
        Assert.DoesNotContain(result.Events.OfType<CastEvent>(), c => c.SkillId == "slam" && c.T <= 5200);
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public void Slam_hits_the_cell_chosen_when_the_cast_began(bool pulledOut, int hits)
    {
        var pull = Custom(new DisplaceEffect(DisplaceMode.Pull, 2), Affects.Allies, 4500);
        // The second hero stands far back and drags the first one out of the circle.
        var puller = Rooted(At(3, 1), pulledOut ? new[] { pull } : Array.Empty<EquippedSkill>());
        // It must have less hp than its ally, or the skill would pick the puller itself.
        puller = puller with { Stats = puller.Stats with { MaxHp = 100 } };

        var result = BattleEngine.Run(Factory.Create(1, "single", new[] { Rooted(At(3, 5)), puller }, 1));

        var cast = result.Events.OfType<CastEvent>().First(c => c.SkillId == "slam");
        Assert.Equal(5200, cast.T);
        Assert.Contains(At(3, 5), cast.Cells);
        var landed = result.Events.Count(e => e.T == cast.T
            && e is DamageEvent { SourceId: "slam" } or MissEvent { SourceId: "slam" });
        Assert.Equal(hits, landed);
    }

    private static StageRunner Runner(string preset, UnitSpec hero, int startStage = 1) =>
        new(Factory, Data.Stage.BetweenStages, preset, new[] { hero }, seed: 11, BattleEngine.Run, startStage);

    [Theory]
    [InlineData(1, 1)]
    [InlineData(3, 2)]
    public void A_loss_steps_back_one_stage_but_not_below_1(int start, int expected)
    {
        var runner = Runner("squad", Champion(hp: 1, atk: 1), start);

        var run = runner.RunNext();

        Assert.Equal(BattleOutcome.Defeat, run.Result.Outcome);
        Assert.Equal((expected, expected), (run.NextStage, runner.Stage));
    }

    [Fact]
    public void A_win_restores_30_percent_and_moves_on()
    {
        var hero = Champion(hp: 1000) with { StartHp = 500 };
        var runner = Runner("duo", hero);

        var first = runner.RunNext();
        var second = runner.RunNext();

        Assert.Equal(BattleOutcome.Victory, first.Result.Outcome);
        Assert.Equal((2, 2), (first.NextStage, second.Stage));
        var carried = second.Input.Units.First(u => u.Side == Side.Player).StartHp;
        Assert.Equal(Math.Min(1000, first.Result.Stats[0].HpLeft + 300), carried);
    }

    [Fact]
    public void The_same_seed_gives_the_same_run()
    {
        string Log() => EventLogSerializer.Serialize(Runner("pack", Champion()).RunNext().Result.Events);

        Assert.Equal(Log(), Log());
    }

    [Fact]
    public void The_scorcher_leaves_fire_behind_its_big_cast()
    {
        // The boss is part of the shipped data, not of the frozen test copy.
        var data = GameData.Load(TestPaths.GameData);
        var factory = new StageFactory(data.Stage, data.Enemies, data.ClassStats.Common, data.Combat);
        // So slow that its first step out of the fire never ends.
        var statue = Player(At(3, 3), Stats(hp: 100000, range: 0, moveMs: 1_000_000));
        var input = factory.Create(1, "hazard", new[] { statue }, seed: 1);

        var boss = Assert.Single(input.Units, u => u.Side == Side.Enemy);
        Assert.Contains(UnitTag.Boss, boss.Tags);
        Assert.Equal(At(3, 6), boss.StartCell);
        var events = BattleEngine.Run(input).Events;

        var cast = events.OfType<CastStartEvent>().First(e => e.SkillId == "scorched-ground");
        Assert.Equal(3000, cast.T);
        var area = events.OfType<AreaCreateEvent>().First(e => e.SourceId == "scorched-ground");
        Assert.Equal(cast.T + 1000, area.T);
        Assert.Equal(5000, area.DurationMs);
        // The landing hit, then a pulse every second.
        var hits = events.OfType<DamageEvent>()
            .Where(d => d.SourceId == "scorched-ground" && d.T <= area.T + area.DurationMs)
            .Select(d => d.T - area.T)
            .ToList();
        Assert.Equal(new[] { 0, 1000, 2000, 3000, 4000, 5000 }, hits);
    }
}
