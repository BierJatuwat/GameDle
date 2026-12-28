using IdleRpg.Core;
using IdleRpg.Data;
using IdleRpg.Sim;

namespace IdleRpg.Tests;

/// <summary>Task 26: builds that spend their points toward a style, and random builds without a bow.</summary>
public class PlannedStyleTests
{
    private static readonly GameData Data = GameData.Load(TestPaths.Data);

    [Theory]
    [InlineData(5)]
    [InlineData(10)]
    public void A_heavy_build_aims_late_and_a_light_one_early(int level)
    {
        var generator = new BuildGenerator(Data);
        foreach (var classId in BuildGenerator.Classes)
        {
            var heavy = generator.Planned(new Pcg32(1, (ulong)classId), "h", classId, level, PlannedStyle.Heavy);
            var light = generator.Planned(new Pcg32(1, (ulong)classId), "l", classId, level, PlannedStyle.Light);

            Assert.Null(heavy.Weapon);
            Assert.True(Unlock(heavy.Loadout[0].SkillId, classId) >= (level >= 6 ? 6 : 4), $"{classId} heavy");
            Assert.True(Unlock(light.Loadout[0].SkillId, classId) <= 3, $"{classId} light");
            Assert.True(light.Loadout.Count >= heavy.Loadout.Count, $"{classId} count");
        }
    }

    [Fact]
    public void A_build_without_a_bow_puts_no_point_into_a_bow_skill()
    {
        var generator = new BuildGenerator(Data);
        for (var seed = 1UL; seed <= 60; seed++)
        {
            var rng = new Pcg32(seed, 2);
            var classId = new[] { ClassId.Fighter, ClassId.Rogue, ClassId.Bard }[(int)(seed % 3)];
            var build = generator.Build(rng, "r", BuildGenerator.History(rng, (classId, 10)));

            Assert.DoesNotContain(build.SpentPoints!, p => Def(p.SkillId).Weapon == SkillWeapon.Ranged);
            Assert.DoesNotContain(build.MagicalSecrets, id => Def(id).Weapon == SkillWeapon.Ranged);
        }
    }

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
