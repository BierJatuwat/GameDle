using IdleRpg.Core;
using IdleRpg.Data;
using static IdleRpg.Tests.TierSetup;

namespace IdleRpg.Tests;

/// <summary>
/// Four builds of the balance sample that lost swarm stage 1 on time: walled in, they held a target
/// they could not walk to.
/// </summary>
public class BlockedTargetBuildTests
{
    [Theory]
    [InlineData("L10-058")]
    [InlineData("L10-368")]
    [InlineData("L5-028")]
    [InlineData("L3-238")]
    public void The_build_clears_swarm_stage_1(string id)
    {
        var build = BuildJson.Read(File.ReadAllText(
            Path.Combine(TestPaths.Root, "tests", "fixtures", "builds", id + ".json")));
        // These loadouts were sampled before capacity; a wide pool keeps the fights as they were.
        var combat = Game.Combat with { Capacity = Game.Combat.Capacity with { Base = 200 } };
        var units = new UnitFactory(
            Game.Skills, Game.ClassStats, Game.ClassTiers, combat,
            new BaseStatCalculator(Game.ClassStats), Game.Companions);
        var stages = new StageFactory(Game.Stage, Game.Enemies, Game.ClassStats.Common, Game.Combat);
        var party = units.CreateParty(build, build.StartCell!.Value);

        for (var seed = 1UL; seed <= 20; seed++)
        {
            var result = BattleEngine.Run(stages.Create(1, "swarm", party, seed));
            Assert.True(result.Outcome == BattleOutcome.Victory, $"{id} seed {seed}: {result.Reason}");
        }
    }
}
