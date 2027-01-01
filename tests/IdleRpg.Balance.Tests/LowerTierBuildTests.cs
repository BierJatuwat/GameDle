using IdleRpg.Core;
using IdleRpg.Data;
using IdleRpg.Sim;

namespace IdleRpg.Tests;

/// <summary>The generator never draws a build that spends in a tier before paying for it (task 52).</summary>
public class LowerTierBuildTests
{
    private static readonly GameData Data = GameData.Load(TestPaths.Data);

    [Fact]
    public void A_thousand_random_builds_pay_for_their_tiers_first()
    {
        var generator = new BuildGenerator(Data);
        var validator = new BuildValidator(
            Data.Skills, Data.ClassTiers, Data.Combat, Data.Companions, Data.Stats, Data.Weapons);
        var classes = Data.ClassStats.Order;
        var levels = Data.Combat.Progression.MaxClassLevel;
        for (var i = 0; i < 1000; i++)
        {
            var rng = new Pcg32(52, (ulong)i);
            var level = 1 + i % levels;
            var build = i % 5 == 0
                ? generator.Planned(rng, "p" + i, classes[i % classes.Count], level, (PlannedStyle)(i % 2))
                : generator.Build(rng, "r" + i, level > 1 && i % 2 == 0
                    ? generator.MixedHistory(rng, level)
                    : BuildGenerator.History(rng, (classes[i % classes.Count], level)));

            Assert.DoesNotContain(validator.Validate(build), e => e.Code == BuildErrorCodes.LowerTierPoints);
        }
    }
}
