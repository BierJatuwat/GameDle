using IdleRpg.Data;
using IdleRpg.Sim;

namespace IdleRpg.Tests;

/// <summary>Task 27: the weapon study counts the skills each weapon gets used with.</summary>
public class WeaponFormStudyTests
{
    [Trait("Category", "Balance")]
    [Fact]
    public void Each_class_and_weapon_reports_how_many_skills_it_used()
    {
        var options = new BalanceOptions(1, 4, 1, 2) { StudyBuilds = 2, MaxStage = 3 };

        var rows = new Balance(GameData.Load(TestPaths.Data)).Weapons(options).ToList();

        Assert.All(rows, r => Assert.True(r.SkillsUsed > 0, r.Group));
        Assert.All(
            rows.GroupBy(r => r.Study + string.Join(':', r.Group.Split(':').Take(2))),
            g => Assert.Single(g.Select(r => r.SkillsUsed).Distinct()));
    }
}
