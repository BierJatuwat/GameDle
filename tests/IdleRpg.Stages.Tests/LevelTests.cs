using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Tests;

public class LevelTests
{
    private static readonly GameData Data = GameData.Load(TestPaths.GameData);

    private static readonly StageFactory Factory =
        new(Data.Stage, Data.Enemies, Data.ClassStats.Common, Data.Combat);

    [Theory]
    [InlineData("grunt", 190, 22)]
    [InlineData("brute", 650, 42)]
    [InlineData("scorcher", 650, 42)]
    [InlineData("archer", 133, 22)]
    [InlineData("assassin", 142, 28)]
    public void Level_1_stats_are_the_enemys_own(string enemy, int hp, int atk)
    {
        var unit = Factory.EnemyAtLevel(enemy, 1);

        Assert.Equal(hp, unit.Stats.MaxHp);
        Assert.Equal(atk, unit.Stats.PAtk);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(10)]
    [InlineData(40)]
    public void A_level_grows_by_the_same_factor_as_the_stage_of_that_number(int level)
    {
        var unit = Factory.EnemyAtLevel("grunt", level);

        Assert.Equal((int)Bp.Mul(190, Factory.GrowthBp(level)), unit.Stats.MaxHp);
        Assert.Equal((int)Bp.Mul(22, Factory.GrowthBp(level)), unit.Stats.PAtk);
    }

    [Fact]
    public void Scales_change_hp_and_attack_separately()
    {
        var unit = Factory.EnemyAtLevel("grunt", 1, hpScaleBp: 20000, atkScaleBp: 5000);

        Assert.Equal(380, unit.Stats.MaxHp);
        Assert.Equal(11, unit.Stats.PAtk);
    }
}
