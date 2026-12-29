using IdleRpg.Data;
using IdleRpg.Sim;

namespace IdleRpg.Tests;

public class SimulatorTests
{
    private static readonly Simulator Sim = new(GameData.Load(TestPaths.Data));

    private static readonly IReadOnlyList<NamedBuild> Builds =
        BuildFile.Load(Path.Combine(TestPaths.Data, "definitions", "character", "builds", "test-builds.json"));

    [Fact]
    public void The_four_test_builds_load()
    {
        Assert.Equal(
            new[] { "fighter-aoe", "fighter-single", "sorcerer-aoe", "sorcerer-single" }, Builds.Select(b => b.Id));
        Assert.All(Builds, b => Assert.Equal((1, 5, 1), (
            b.Build.ClassLevels.Count, b.Build.SkillLevels.Single().Level, b.Build.Loadout.Count)));
    }

    [Trait("Category", "Balance")]
    [Fact]
    public void One_thread_and_many_give_the_same_report()
    {
        string Report(int threads) => Output.Json(
            Builds.SelectMany(b => Sim.Presets.Select(p => Sim.Run(b, p, 5, 40, seed: 9, threads))).ToList());

        Assert.Equal(Report(1), Report(8));
    }

    [Theory]
    [InlineData(7500, true)]
    [InlineData(8000, false)]
    public void Gate_measures_the_share_of_time_saved(int fastMs, bool passed)
    {
        CellReport Cell(string build, string preset, int ms) =>
            new(build, preset, 5, 1, 10000, ms, 0, 100, Array.Empty<SourceShare>(), Array.Empty<SkillUses>());

        var cells = new[] { "swarm", "single" }.SelectMany(preset => Builds.Select(b => Cell(
            b.Id, preset, preset == "swarm" && b.Id.EndsWith("-aoe") ? fastMs : 10000)));

        var swarm = Gate.Judge(cells.ToList()).Where(c => c.Preset == "swarm");

        Assert.All(swarm, c => Assert.Equal(passed, c.Passed));
    }
}
