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

    [Fact]
    public void Armed_builds_differ_in_nothing_but_their_hands()
    {
        var generator = new BuildGenerator(Data);
        var hands = new Dictionary<string, (ItemDef Main, ItemDef? Other)>
        {
            ["shield"] = (Data.Items.Find("veteran-sword")!, Data.Items.Find("thorn-shield")),
            ["great"] = (Data.Items.Find("warbreaker-greatsword")!, null),
        };

        var made = generator.Armed(new Pcg32(3), "a", "Fighter", hands);

        var shield = made["shield"];
        var great = made["great"];
        Assert.Equal(shield.Stats, great.Stats);
        Assert.Equal(shield.SpentPoints, great.SpentPoints);
        Assert.Equal(shield.ClassLevels, great.ClassLevels);
        Assert.All(made.Values, b => Assert.Empty(generator.Problems(b)));
        Assert.Equal("greatsword", Wearing.Of(Data.Items, great, Data.Skills).Effects.Weapon);
    }
}
