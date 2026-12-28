using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Tests;

/// <summary>Task 23: capacity numbers and the rank of an equipped skill.</summary>
public class CapacityDataTests
{
    private static readonly GameData Data = GameData.Load(TestPaths.GameData);

    private static SkillDef Skill(string id) => Data.Skills.Single(s => s.Id == id);

    [Fact]
    public void Every_skill_states_its_cost_and_passives_cost_nothing()
    {
        Assert.All(Data.Skills.Where(s => s.Kind == SkillKind.Passive), s => Assert.Equal((0, 0), (s.Capacity, s.CapacityPerRank)));
        Assert.All(Data.Skills.Where(s => s.Kind == SkillKind.Active), s => Assert.True(s.Capacity > 0 && s.CapacityPerRank > 0));
        Assert.Equal((8, 2), (Skill("burning-hands").Capacity, Skill("burning-hands").CapacityPerRank));
        Assert.Equal(2000, Skill("jack-of-all-trades").CapacityDiscountBp!.At(5));
    }

    [Fact]
    public void The_pool_and_discount_numbers_load()
    {
        Assert.Equal(new CapacityConfig(50, 5000, 4000, 5, 25, 2500), Data.Capacity);
    }

    [Fact]
    public void A_rank_is_read_and_written_and_old_builds_have_none()
    {
        const string old = """{"name":"a","classHistory":["Sorcerer"],"spentPoints":[],"loadout":["burning-hands","fireball"]}""";

        var build = BuildJson.Read(old);
        Assert.All(build.Loadout, l => Assert.Null(l.Rank));
        Assert.DoesNotContain("ranks", BuildJson.Write(build));

        var ranked = build with { Loadout = new[] { build.Loadout[0] with { Rank = 1 }, build.Loadout[1] } };
        var again = BuildJson.Read(BuildJson.Write(ranked));
        Assert.Equal(new int?[] { 1, null }, again.Loadout.Select(l => l.Rank));
    }
}
