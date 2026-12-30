using IdleRpg.Core;
using IdleRpg.Data;
using IdleRpg.Sim;

namespace IdleRpg.Tests;

/// <summary>Scoring a whole build, and the one order scores are ranked in (task 43).</summary>
public class BuildScoreTests
{
    private static readonly GameData Data = GameData.Load(TestPaths.GameData);
    private static readonly BuildGenerator Generator = new(Data);
    private static readonly BuildScorer Scorer = new(Data);

    private static readonly BalanceOptions Tiny = new(Seed: 1, BuildsPerLevel: 1, Fights: 4, Threads: 4)
    {
        MaxStage = 6,
    };

    private static readonly string[] Two = { "pack", "single" };

    private static CharacterBuild WithItems => Generator.WholeAt(1, 1);

    [Fact]
    public void A_higher_stage_beats_a_faster_clear_and_equals_keep_one_order()
    {
        var scores = new (string Name, Score Score)[]
        {
            ("slow", new Score(5, 9000)), ("none", new Score(0, null)), ("fast", new Score(5, 4000)),
            ("far", new Score(6, 99000)), ("also-fast", new Score(5, 4000)),
        };

        var ranked = Score.Rank(scores, s => s.Score, s => s.Name).Select(s => s.Name);

        Assert.Equal(new[] { "far", "also-fast", "fast", "slow", "none" }, ranked);
    }

    [Fact]
    public void The_report_is_the_same_on_any_number_of_threads()
    {
        var one = Scorer.Score(Tiny with { Threads = 1 }, WithItems, Two, rollSets: 3);
        var four = Scorer.Score(Tiny, WithItems, Two, rollSets: 3);

        Assert.Equal(ScoreText.Json(one), ScoreText.Json(four));
        var measured = Assert.Single(four.Companions);
        Assert.Equal(
            new[] { "saved", "low", "middle", "high", "seeded-01", "seeded-02", "seeded-03" },
            measured.Variants.Select(v => v.Variant));
        Assert.Equal(new[] { "pack", "single", "total" }, measured.Rolls.Select(r => r.Preset));
        Assert.All(measured.Rolls, r => Assert.True(r.Min <= r.P10 && r.P10 <= r.P90 && r.P90 <= r.Max));
        Assert.True(four.CappedCells > 0);
    }

    [Fact]
    public void Stopping_throws_and_gives_no_report()
    {
        using var stop = new CancellationTokenSource();

        Assert.ThrowsAny<OperationCanceledException>(() => Scorer.Score(
            Tiny, WithItems, Scorer.Presets, rollSets: 2,
            progress: step => stop.Cancel(), cancel: stop.Token));
    }

    [Fact]
    public void Every_companion_can_stand_in_for_the_builds_own()
    {
        var companions = BuildGenerator.Companions(Data.Companions).Take(3).ToList();

        var report = Scorer.Score(Tiny, WithItems, new[] { "pack" }, 0, companions);

        Assert.Equal(companions.Select(BuildScorer.Label), report.Companions.Select(c => c.Companion));
        Assert.All(report.Companions, c => Assert.Equal("saved", Assert.Single(c.Variants).Variant));
    }

    [Fact]
    public void A_saved_build_fights_the_same_fight_when_read_back()
    {
        var stages = new StageFactory(Data.Stage, Data.Enemies, Data.ClassStats.Common, Data.Combat);
        for (var i = 0; i < 12; i++)
        {
            var build = Generator.WholeAt(4, i);
            var read = BuildJson.Read(BuildJson.Write(build));

            var before = BattleEngine.Run(stages.Create(8, "warband", Scorer.Party(build), 21));
            var after = BattleEngine.Run(stages.Create(8, "warband", Scorer.Party(read), 21));

            Assert.Empty(Generator.Problems(read));
            Assert.Equal(before.DurationMs, after.DurationMs);
            Assert.Equal(before.Events.Select(e => e.ToString()), after.Events.Select(e => e.ToString()));
        }
    }

    [Fact]
    public void The_trial_takes_one_part_away_at_a_time()
    {
        var builds = Trial.Builds(Data, seed: 1, buildsPerLine: 2);

        Assert.Equal(2 * new BuildGenerator(Data).Lines.Count, builds.Count);
        Assert.All(builds, b =>
        {
            var (bare, stats, items, full) = (b.Variants[0], b.Variants[1], b.Variants[2], b.Variants[3]);
            Assert.Equal(StatAllocation.None, bare.Stats);
            Assert.Equal(full.Stats, stats.Stats);
            Assert.Empty(stats.Equipment);
            Assert.Equal(full.Equipment, items.Equipment);
            Assert.Null(items.Companion);
            Assert.NotNull(full.Companion);
            Assert.Equal(items.Loadout, full.Loadout);
            Assert.All(b.Variants, v => Assert.Equal(full.SpentPoints, v.SpentPoints));
        });
    }
}
