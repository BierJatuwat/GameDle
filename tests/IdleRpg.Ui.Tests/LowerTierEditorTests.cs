using IdleRpg.Core;
using IdleRpg.Data;
using IdleRpg.Web;

namespace IdleRpg.Tests;

/// <summary>What the editor is told about points that higher tiers rest on (task 52).</summary>
public class LowerTierEditorTests
{
    private static readonly GameData Data = GameData.Load(TestPaths.Data);
    private static readonly int PerTier = Data.Combat.Progression.JobLevelsPerClassLevel;

    private static string Of(int tier) => Data.Skills
        .Where(s => s.Classes.Count == 1 && s.Classes[0].Class == ClassId.Fighter && s.Classes[0].UnlockLevel == tier)
        .OrderBy(s => s.Id, StringComparer.Ordinal)
        .First().Id;

    private static BuildReport Check(int below) => new BuildAdvisor(Data).Check(
        new CharacterBuild(
            "b", Enumerable.Repeat(ClassId.Fighter, 2).ToList(), Array.Empty<SkillLevel>(),
            Array.Empty<LoadoutEntry>())
        {
            SpentPoints = new SpentPoint[]
            {
                new(Of(1), ClassId.Fighter, below), new(Of(2), ClassId.Fighter, 1),
            },
        });

    private static IReadOnlyList<string> HeldBy(BuildReport report, string skill) =>
        report.Skills.Single(s => s.Id == skill).Add.Single(a => a.From == ClassId.Fighter).HeldBy;

    [Fact]
    public void A_point_that_holds_up_a_higher_tier_names_what_must_come_out_first()
    {
        Assert.Equal(new[] { Of(2) }, HeldBy(Check(PerTier), Of(1)));
        // One to spare, and it may go.
        Assert.Empty(HeldBy(Check(PerTier + 1), Of(1)));
        Assert.Empty(HeldBy(Check(PerTier), Of(2)));
    }

    [Fact]
    public void Each_tier_reports_how_far_it_is_paid_for()
    {
        var tiers = Assert.Single(Check(14).Classes).Tiers;

        Assert.Equal(new TierProgress(2, 14, PerTier), tiers.Single(t => t.Tier == 2));
    }
}
