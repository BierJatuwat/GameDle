using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Tests;

/// <summary>Task 25: weapons as data, and the weapon a build holds.</summary>
public class WeaponDataTests
{
    private const string Plain =
        """{"classHistory":["Fighter"],"skills":[],"loadout":[]""";

    [Fact]
    public void The_bow_is_loaded_with_its_numbers()
    {
        var bow = Assert.Single(GameData.Load(TestPaths.Data).Weapons);

        Assert.Equal(("bow", 4, 2000), (bow.Id, bow.AttackRange, bow.CrowdedPenaltyBp));
        Assert.Equal((AtkType.P, Behavior.KeepDistance, StatId.Dex), (bow.BasicAttackAtk, bow.DefaultBehavior, bow.PAtkStat));
        Assert.True(bow.TwoHanded);
    }

    [Theory]
    [InlineData("", null)]
    [InlineData(""","weapon":"" """, null)]
    [InlineData(""","weapon":"bow" """, "bow")]
    public void A_build_keeps_its_weapon_and_old_builds_still_read(string field, string? weapon)
    {
        var build = BuildJson.Read(Plain + field + "}");

        Assert.Equal(weapon, build.Weapon);
        Assert.Equal(weapon, BuildJson.Read(BuildJson.Write(build)).Weapon);
        Assert.Equal(weapon is not null, BuildJson.Write(build).Contains("weapon", StringComparison.Ordinal));
    }
}
