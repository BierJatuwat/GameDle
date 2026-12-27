using IdleRpg.Core;
using IdleRpg.Data;
using IdleRpg.Sim;

namespace IdleRpg.Tests;

/// <summary>Task 23: the three ways a random build fills its capacity.</summary>
public class LoadoutStyleTests
{
    private static readonly GameData Data = GameData.Load(TestPaths.Data);

    [Fact]
    public void Every_style_fits_the_pool_keeps_the_points_and_leaves_nothing_that_still_fits()
    {
        var generator = new BuildGenerator(Data);
        var validator = new BuildValidator(Data.Skills, Data.ClassTiers, Data.Combat, Data.Companions, Data.Stats);
        var levels = Data.Combat.Progression.AwakeLevels;
        var counts = new Dictionary<LoadoutStyle, int>();
        for (var i = 0; i < 20; i++)
        {
            var rng = new Pcg32(5, (ulong)i);
            var history = BuildGenerator.History(rng, (ClassId.Sorcerer, 10));
            var build = generator.Build(rng, "b", history);
            foreach (var style in Enum.GetValues<LoadoutStyle>())
            {
                var styled = generator.WithStyle(new Pcg32(9, (ulong)i), build, style);

                Assert.Empty(validator.Validate(styled));
                Assert.Equal(build.SpentPoints, styled.SpentPoints);
                var use = CapacityRules.Use(Data.Capacity, Data.Skills, levels, styled);
                var equipped = styled.Loadout.Select(l => l.SkillId).ToHashSet();
                if (equipped.Count < Data.Combat.MaxActiveSlots)
                {
                    Assert.All(
                        build.LearnedSkillIds()
                            .Select(id => Data.Skills.Single(s => s.Id == id))
                            .Where(s => s.Kind == SkillKind.Active && !equipped.Contains(s.Id)),
                        s => Assert.True(
                            CapacityRules.Line(Data.Capacity, Data.Skills, styled, s, 0).Cost > use.Pool - use.Used));
                }

                counts[style] = counts.GetValueOrDefault(style) + equipped.Count;
            }
        }

        Assert.True(counts[LoadoutStyle.Wide] > counts[LoadoutStyle.Tall]);
    }
}
