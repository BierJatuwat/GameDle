using IdleRpg.Core;
using IdleRpg.Data;
using IdleRpg.Sim;

namespace IdleRpg.Tests;

/// <summary>The build search makes pairs of great weapons, and only legal ones (task 52).</summary>
public class PairBuildTests
{
    private static readonly GameData Data = GameData.Load(TestPaths.GameData);

    [Fact]
    public void The_generator_makes_legal_pairs_of_great_weapons()
    {
        var generator = new BuildGenerator(Data);
        var rng = new Pcg32(11);
        var pairs = 0;
        for (var i = 0; i < 200; i++)
        {
            var build = generator.Whole(rng, "g" + i, "Fighter");

            Assert.Empty(generator.Problems(build));
            pairs += Wearing.Of(Data.Items, build, Data.Skills).Effects.OffHandWeapon == "greatsword" ? 1 : 0;
        }

        Assert.True(pairs > 0);
    }
}
