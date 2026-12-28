using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Tests;

/// <summary>What the shipped skills, enemy moves and companion moves are tagged (task 30).</summary>
public class SkillTagDataTests
{
    private static readonly GameData Game = GameData.Load(TestPaths.GameData);

    private static bool HasElement(IReadOnlyList<string> tags) =>
        tags.Any(t => Game.Combat.Tags.Written(t) is var i && i >= 0 && Game.Combat.Tags.Tags[i].Axis == "element");

    [Theory]
    [InlineData("poison-blade")]
    [InlineData("toxic-cloud")]
    public void The_poison_skills_are_poison(string id)
    {
        Assert.Contains("poison", Game.Skills.Single(s => s.Id == id).Tags);
    }

    [Theory]
    [InlineData("earthquake")]
    [InlineData("prismatic-spray")]
    public void Two_skills_wait_for_the_owner_to_name_their_element(string id)
    {
        Assert.Contains("untyped", Game.Skills.Single(s => s.Id == id).Tags);
    }

    [Fact]
    public void Every_damaging_move_says_its_element()
    {
        Assert.All(
            Game.Skills.Where(s => s.Category is SkillCategory.SingleDamage or SkillCategory.AoeDamage
                or SkillCategory.Finisher),
            s => Assert.True(HasElement(s.Tags), s.Id));
        Assert.All(
            Game.Enemies.SelectMany(e => e.Skills).Where(k => k.Effects.OfType<DamageEffect>().Any()),
            k => Assert.True(HasElement(k.Tags), k.Id));
        Assert.All(
            Game.Companions.Types.SelectMany(c => c.Skills).Where(k => k.Effects.OfType<DamageEffect>().Any()),
            k => Assert.True(HasElement(k.Tags), k.Id));
    }
}
