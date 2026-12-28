using IdleRpg.Core;
using IdleRpg.Data;
using IdleRpg.Sim;

namespace IdleRpg.Tests;

/// <summary>Task 25: random builds and the weapon study.</summary>
public class WeaponStudyTests
{
    private static readonly GameData Data = GameData.Load(TestPaths.Data);

    [Fact]
    public void A_random_build_has_no_bow_and_equips_no_bow_skill()
    {
        var generator = new BuildGenerator(Data);
        for (var seed = 1UL; seed <= 40; seed++)
        {
            var rng = new Pcg32(seed, 1);
            var build = generator.Build(rng, "r", BuildGenerator.History(rng, (ClassId.Rogue, 5)));

            Assert.Null(build.Weapon);
            Assert.DoesNotContain(build.Loadout, l => Def(l.SkillId).Weapon == SkillWeapon.Ranged);

            var archer = generator.WithStyle(rng, build with { Weapon = "bow" }, LoadoutStyle.Mixed);
            Assert.DoesNotContain(archer.Loadout, l => Def(l.SkillId).Weapon == SkillWeapon.Melee);
        }
    }

    [Fact]
    public void The_weapon_study_covers_each_class_choice_and_preset()
    {
        var options = new BalanceOptions(1, 4, 1, 2) { StudyBuilds = 2, MaxStage = 5 };

        var rows = new Balance(Data).Weapons(options).ToList();

        Assert.Equal(2 * 2 * 2 * Data.Stage.Presets.Count, rows.Count);
        Assert.Contains(rows, r => r.Study == "weapon-L10" && r.Group == "Rogue:bow:single");
    }

    private static SkillDef Def(string id) => Data.Skills.Single(s => s.Id == id);
}
