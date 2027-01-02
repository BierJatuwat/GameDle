using IdleRpg.Core;
using IdleRpg.Data;
using IdleRpg.Sim;
using IdleRpg.Web;

namespace IdleRpg.Tests;

/// <summary>The parts of each value add up to what the character fights with (task 52).</summary>
public class ValueSourceTests
{
    private static readonly GameData Data = GameData.Load(TestPaths.Data);

    private static readonly UnitFactory Factory = new(
        Data.Skills, Data.ClassStats, Data.ClassTiers, Data.Combat, new BaseStatCalculator(Data.ClassStats),
        Data.Companions, Data.Stats, Data.Weapons);

    [Fact]
    public void A_hundred_random_builds_add_up_to_the_unit_that_fights()
    {
        var generator = new BuildGenerator(Data);
        var advisor = new BuildAdvisor(Data);
        var classes = Data.ClassStats.Order;
        var validator = new BuildValidator(
            Data.Skills, Data.ClassTiers, Data.Combat, Data.Companions, Data.Stats, Data.Weapons, Data.ItemSkills);
        var dressed = 0;
        for (var i = 0; i < 150; i++)
        {
            var rng = new Pcg32(5203, (ulong)i);
            var level = 1 + i % Data.Combat.Progression.MaxClassLevel;
            var build = generator.Planned(rng, "v" + i, classes[i % classes.Count], level, (PlannedStyle)(i % 2));
            // Stats of any size, so that the one rounding down has something to round.
            build = build with
            {
                CharacterLevel = 100,
                Stats = new StatAllocation(1 + i % 23, i % 17, i % 13, 0, i % 19, i % 11),
            };

            // And whatever items go on it, each rolled anew.
            var on = Wear(build, rng, i);
            var effects = Wearing.Of(Data.Items, on, Data.Skills).Effects;
            if (validator.Validate(on, effects).Count == 0)
            {
                build = on;
                dressed++;
            }
            else
            {
                effects = EquipmentEffects.None;
            }

            var report = advisor.Check(build);
            var unit = Factory.Create(build, HexCell.FromOffset(3, 1), effects).Stats;
            var values = report.Values.ToDictionary(v => v.Key);

            Assert.All(report.Values, v => Assert.Equal(v.Value, v.Parts.Sum(p => p.Amount)));
            Assert.Equal(unit.MaxHp, values["maxHp"].Value);
            Assert.Equal(unit.PAtk, values["pAtk"].Value);
            Assert.Equal(unit.MAtk, values["mAtk"].Value);
            Assert.Equal(unit.Armor, values["armor"].Value);
            Assert.Equal(unit.MagicResist, values["magicResist"].Value);
            Assert.Equal(unit.EvasionBp, values["evasionBp"].Value);
            Assert.Equal(unit.AccuracyBp, values["accuracyBp"].Value);
            Assert.Equal(unit.CritChanceBp, values["critChanceBp"].Value);
            Assert.Equal(unit.AttackIntervalMs, values["attackIntervalMs"].Value);
            Assert.Equal(unit.MoveMsPerHex, values["moveMsPerHex"].Value);
        }

        Assert.True(dressed > 30, $"only {dressed} builds could wear their items");
    }

    // One piece in each of a few places, whichever fits there.
    private static CharacterBuild Wear(CharacterBuild build, Pcg32 rng, int i)
    {
        var worn = new Dictionary<string, ItemInstance>(StringComparer.Ordinal);
        foreach (var (key, slot) in Wearing.Positions(Data.Items).Where((_, at) => at % 3 == i % 3))
        {
            var fits = Data.Items.Items.Where(item => item.Slot == slot.Id && item.Weapon is null).ToList();
            if (fits.Count > 0)
            {
                var item = fits[rng.NextInt(0, fits.Count - 1)];
                worn[key] = ItemRoller.Roll(Data.Items, item, rng, "v" + i + key);
            }
        }

        return build with { Equipment = worn };
    }

    [Fact]
    public void A_build_with_no_class_has_nothing_to_tell()
    {
        var build = new CharacterBuild(
            "b", Array.Empty<ClassId>(), Array.Empty<SkillLevel>(), Array.Empty<LoadoutEntry>());

        Assert.Empty(new BuildAdvisor(Data).Check(build).Values);
    }
}
