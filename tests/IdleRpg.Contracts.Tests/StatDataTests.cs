using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Tests;

public class StatDataTests
{
    private static readonly GameData Data = GameData.Load(TestPaths.GameData);

    private const string OldBuild = """{ "classHistory": ["Fighter"], "loadout": [] }""";

    [Fact]
    public void A_build_without_stat_fields_is_level_1_with_nothing_spent()
    {
        var build = BuildJson.Read(OldBuild);

        Assert.Equal(1, build.CharacterLevel);
        Assert.Equal(StatAllocation.None, build.Stats);
        Assert.DoesNotContain("characterLevel", BuildJson.Write(build));
        Assert.DoesNotContain("\"stats\"", BuildJson.Write(build));
    }

    [Fact]
    public void Character_level_and_stats_survive_a_round_trip()
    {
        var build = BuildJson.Read(OldBuild) with
        {
            CharacterLevel = 40, Stats = new StatAllocation(Str: 20, Agi: 1, Vit: 2, Int: 3, Dex: 4, Luk: 5),
        };

        var read = BuildJson.Read(BuildJson.Write(build));

        Assert.Equal(40, read.CharacterLevel);
        Assert.Equal(build.Stats, read.Stats);
    }

    [Fact]
    public void An_unknown_stat_is_an_error()
    {
        var json = """{ "classHistory": ["Fighter"], "loadout": [], "stats": { "cha": 1 } }""";

        Assert.Throws<GameDataException>(() => BuildJson.Read(json));
    }

    [Fact]
    public void Shipped_stat_rules_are_the_agreed_ones()
    {
        var stats = Data.Stats;

        Assert.Equal((2, 100, 80, 20), (stats.PointsPerLevel, stats.MaxCharacterLevel, stats.StatCap, stats.BracketSize));
        Assert.Equal(new[] { 1, 2, 3, 4 }, stats.BracketCosts);
        Assert.Equal(new StrEffect(60, 20), stats.Str);
        Assert.Equal(new AgiEffect(60, 25, 30), stats.Agi);
        Assert.Equal(new VitEffect(80, 30, 30, 20), stats.Vit);
        Assert.Equal(new IntEffect(60, 50, 50), stats.Int);
        Assert.Equal(new DexEffect(30, 25, 12), stats.Dex);
        Assert.Equal(new LukEffect(30, 50, 50), stats.Luk);
        Assert.Equal(6000, Data.Combat.EvasionCapBp);
    }
}
