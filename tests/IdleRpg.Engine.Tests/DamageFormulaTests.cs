using IdleRpg.Core;

namespace IdleRpg.Tests;

public class DamageFormulaTests
{
    private static int Damage(
        int defense, int atk = 100, int skillBp = 6000, int dealt = 0, int taken = 0, bool crit = false) =>
        DamageFormula.Damage(BattleSetup.Config, atk, skillBp, dealt, taken, crit, 15000, 10000, defense);

    [Theory]
    [InlineData(0, 60)]
    [InlineData(100, 30)]
    public void Armor_reduces_damage(int armor, int expected)
    {
        Assert.Equal(expected, Damage(armor));
    }

    [Fact]
    public void Crit_and_modifiers_apply_in_order()
    {
        Assert.Equal(90, Damage(0, crit: true));
        Assert.Equal(72, Damage(0, dealt: 2000));
        Assert.Equal(6, Damage(0, taken: -20000)); // modifier sum is floored at -9000 bp
    }

    [Fact]
    public void Damage_is_at_least_1()
    {
        Assert.Equal(1, Damage(10000, atk: 1));
    }

    [Theory]
    [InlineData(9000, 0, 0, 9000)]
    [InlineData(9000, 2000, 0, 9500)]
    [InlineData(1000, 0, 5000, 500)]
    public void Hit_chance_is_clamped(int accuracy, int bonus, int evasion, int expected)
    {
        Assert.Equal(expected, DamageFormula.HitChanceBp(BattleSetup.Config, accuracy, bonus, evasion));
    }

    [Theory]
    [InlineData(AtkType.P, 10, 20, 10, AtkType.P)]
    [InlineData(AtkType.Max, 10, 20, 20, AtkType.M)]
    [InlineData(AtkType.Max, 20, 20, 20, AtkType.P)]
    public void Attack_type_selection(AtkType atk, int p, int m, int value, AtkType type)
    {
        Assert.Equal((value, type), DamageFormula.SelectAtk(atk, p, m));
    }
}
