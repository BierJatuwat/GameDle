using IdleRpg.Core;
using static IdleRpg.Tests.BattleSetup;

namespace IdleRpg.Tests;

/// <summary>The damage sum told step by step is the damage sum (task 40).</summary>
public class DamageStepsTests
{
    [Fact]
    public void Every_step_is_the_one_before_with_its_share_and_the_last_is_the_damage()
    {
        var rng = new Pcg32(40);
        for (var i = 0; i < 20_000; i++)
        {
            var (atk, skill) = (rng.NextInt(0, 100_000), rng.NextInt(0, 100_000));
            var (dealt, taken) = (rng.NextInt(-20_000, 30_000), rng.NextInt(-20_000, 30_000));
            var (crit, critBp) = (rng.NextInt(0, 1) == 1, rng.NextInt(10_000, 30_000));
            var (variance, defense) = (rng.NextInt(8_000, 12_000), rng.NextInt(-50, 2_000));

            var steps = DamageFormula.Explain(Config, atk, skill, dealt, taken, crit, critBp, variance, defense);

            Assert.Equal(DamageFormula.Damage(Config, atk, skill, dealt, taken, crit, critBp, variance, defense), steps.Result);
            Assert.Equal(Bp.Mul(atk, skill), steps.AfterSkill);
            Assert.Equal(Bp.Mul(steps.AfterSkill, Bp.One + steps.DealtBp), steps.AfterDealt);
            Assert.Equal(Bp.Mul(steps.AfterDealt, Bp.One + steps.TakenBp), steps.AfterTaken);
            Assert.Equal(crit ? Bp.Mul(steps.AfterTaken, critBp) : steps.AfterTaken, steps.AfterCrit);
            Assert.Equal(Bp.Mul(steps.AfterCrit, variance), steps.AfterVariance);
            Assert.Equal(
                Math.Max(1, steps.AfterVariance * steps.ArmorConstant / (steps.ArmorConstant + steps.Defense)),
                steps.Result);
        }
    }
}
