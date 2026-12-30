using IdleRpg.Core;
using IdleRpg.Data;
using IdleRpg.Sim;

namespace IdleRpg.Tests;

/// <summary>Task 26: builds that spend their points toward a style, and random builds with any skill.</summary>
public class PlannedStyleTests
{
    private static readonly GameData Data = GameData.Load(TestPaths.Data);

    [Theory]
    [InlineData(5)]
    [InlineData(10)]
    public void A_heavy_build_aims_late_and_a_light_one_early(int level)
    {
        var generator = new BuildGenerator(Data);
        foreach (var classId in generator.Classes)
        {
            var heavy = generator.Planned(new Pcg32(1, (ulong)generator.Classes.ToList().IndexOf(classId)), "h", classId, level, PlannedStyle.Heavy);
            var light = generator.Planned(new Pcg32(1, (ulong)generator.Classes.ToList().IndexOf(classId)), "l", classId, level, PlannedStyle.Light);

            Assert.Null(heavy.Weapon);
            Assert.True(Unlock(heavy.Loadout[0].SkillId, classId) >= (level >= 6 ? 6 : 4), $"{classId} heavy");
            Assert.True(Unlock(light.Loadout[0].SkillId, classId) <= 3, $"{classId} light");
            Assert.True(light.Loadout.Count >= heavy.Loadout.Count, $"{classId} count");
        }
    }

    [Fact]
    public void A_random_build_spends_on_skills_written_for_either_weapon()
    {
        var generator = new BuildGenerator(Data);
        var spent = new HashSet<string>(StringComparer.Ordinal);
        for (var seed = 1UL; seed <= 60; seed++)
        {
            var rng = new Pcg32(seed, 2);
            var classId = new[] { ClassId.Fighter, ClassId.Rogue, ClassId.Bard }[(int)(seed % 3)];
            var build = generator.Build(rng, "r", BuildGenerator.History(rng, (classId, 10)));
            spent.UnionWith(build.SpentPoints!.Select(p => p.SkillId));
        }

        Assert.Contains(spent, id => Def(id).Forms.Any(f => f.Group == WeaponGroups.Melee));
        Assert.Contains(spent, id => Def(id).Forms.Any(f => f.Group == "ranged"));
    }

    [Trait("Category", "Balance")]
    [Fact]
    public void The_planned_study_covers_each_class_style_and_measure()
    {
        var options = new BalanceOptions(1, 4, 1, 2) { StudyBuilds = 2, MaxStage = 5 };

        var rows = new Balance(Data).PlannedStyles(options).ToList();

        var measures = Data.Stage.Presets.Count(p => p.Id != Balance.HazardPreset) + 2;
        Assert.Equal(2 * 5 * 2 * measures, rows.Count);
        Assert.Contains(rows, r => r.Study == "plannedStyle-L10" && r.Group == "Bard:light:skills");
    }

    private static SkillDef Def(string id) => Data.Skills.Single(s => s.Id == id);

    private static int Unlock(string id, ClassId classId) =>
        Def(id).Classes.FirstOrDefault(c => c.Class == classId)?.UnlockLevel ?? 0;
}
