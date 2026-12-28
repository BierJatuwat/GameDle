using IdleRpg.Data;
using IdleRpg.Web;

namespace IdleRpg.Tests;

public class WebTests
{
    private static readonly BattleService Battles = new(
        GameData.Load(TestPaths.Data), BuildFile.Load(Path.Combine(TestPaths.Data, "definitions", "character", "builds", "test-builds.json")));

    [Theory]
    [InlineData("fighter-aoe", "swarm", 5)]
    [InlineData("sorcerer-single", "single", 15)]
    [InlineData("sorcerer-aoe", "squad", 1)]
    public void Summary_totals_match_the_event_log(string build, string preset, int stage)
    {
        var response = Battles.Run(new BattleRequest(build, stage, preset, 4), out var problem)!;
        Assert.Null(problem);

        var events = response.Events;
        string Type(int i) => (string)events[i]["type"]!;
        int Number(int i, string name) => (int)events[i][name]!;
        var all = Enumerable.Range(0, events.Count).ToList();
        var players = all.Where(i => Type(i) == "spawn" && (string)events[i]["side"]! == "player")
            .Select(i => Number(i, "unitId")).ToHashSet();
        var damage = all.Where(i => Type(i) == "damage").ToList();

        Assert.Equal(
            damage.Where(i => players.Contains(Number(i, "unitId"))).Sum(i => (long)Number(i, "amount")),
            response.Summary.Dealt.Sum(d => d.Damage));
        Assert.Equal(
            damage.Where(i => players.Contains(Number(i, "targetId"))).Sum(i => (long)Number(i, "amount")),
            response.Summary.Taken.Sum(d => d.Damage));
        Assert.Equal(
            all.Count(i => Type(i) is "cast" or "basicAttack" or "gaugeUse" && players.Contains(Number(i, "unitId"))),
            response.Summary.Dealt.Sum(d => d.Uses));
        Assert.Equal(
            all.Count(i => Type(i) == "death" && players.Contains(Number(i, "unitId"))),
            response.Summary.Deaths.Count);
    }

    [Fact]
    public void A_skill_that_is_never_used_is_listed_with_its_reason()
    {
        var data = GameData.Load(TestPaths.Data);
        var builds = BuildFile.Load(Path.Combine(TestPaths.Data, "definitions", "character", "builds", "test-builds.json"));
        // Still cooling down for the whole fight, so Burning Hands cannot be cast.
        var factory = new IdleRpg.Core.UnitFactory(
            data.Skills, data.ClassStats, data.ClassTiers, data.Combat,
            new IdleRpg.Core.BaseStatCalculator(data.ClassStats));
        var hero = factory.Create(builds[2].Build, builds[2].StartCell);
        hero = hero with { Skills = hero.Skills.Select(s => s with { InitialCooldownMs = 600_000 }).ToArray() };
        var stages = new IdleRpg.Core.StageFactory(data.Stage, data.Enemies, data.ClassStats.Common, data.Combat);

        var result = IdleRpg.Core.BattleEngine.Run(stages.Create(1, "duo", new[] { hero }, 1));

        var unused = Assert.Single(BattleSummary.From(result).Unused);
        Assert.Equal(("burning-hands", "cooldown"), (unused.Skill, unused.Reason));
    }

    [Theory]
    [InlineData("nobody", 1, "swarm", 1)]
    [InlineData("fighter-aoe", 0, "swarm", 1)]
    [InlineData("fighter-aoe", 101, "swarm", 1)]
    [InlineData("fighter-aoe", 1, "horde", 1)]
    [InlineData("fighter-aoe", 1, "swarm", -1)]
    public void Bad_requests_are_refused(string build, int stage, string preset, long seed)
    {
        Assert.Null(Battles.Run(new BattleRequest(build, stage, preset, seed), out var problem));
        Assert.NotNull(problem);
    }
}
