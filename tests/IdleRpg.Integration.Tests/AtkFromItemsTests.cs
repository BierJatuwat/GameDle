using IdleRpg.Core;
using IdleRpg.Data;
using static IdleRpg.Tests.BattleSetup;

namespace IdleRpg.Tests;

/// <summary>STR and INT multiply the items' attack as well as the class's (task 40).</summary>
public class AtkFromItemsTests
{
    private static readonly GameData Game = GameData.Load(TestPaths.GameData);

    private static UnitFactory Factory => new(
        Game.Skills, Game.ClassStats, Game.ClassTiers, Game.Combat, new BaseStatCalculator(Game.ClassStats),
        Game.Companions, Game.Stats, Game.Weapons);

    private static CharacterBuild Build(int str, int intel) => new(
        "atk", Enumerable.Repeat(ClassId.Sorcerer, 5).ToList(), Array.Empty<SkillLevel>(), Array.Empty<LoadoutEntry>())
    {
        CharacterLevel = 100,
        Stats = new StatAllocation(Str: str, Int: intel),
    };

    private static EquipmentEffects Wearing(params ItemEffect[] effects) =>
        new(new[] { new EquipmentSource("item:x", "x", effects) });

    private static UnitSpec Make(CharacterBuild build, EquipmentEffects? worn = null) =>
        Factory.Create(build, At(3, 3), worn);

    private static FlatBonus Flat(string stat, int value, SkillConditions? when = null) =>
        new(stat) { Value = value, While = when };

    private static int Grown(int value, int bp) => (int)Bp.Mul(value, Bp.One + bp);

    private static int Class => Make(Build(0, 0)).Stats.MAtk;

    private static int IntBp(int points) => points * Game.Stats!.Int.MAtkBp;

    [Fact]
    public void The_example_of_the_task_comes_out_at_203() =>
        Assert.Equal(203, Grown(114 + 50, IntBp(40)));

    [Fact]
    public void With_nothing_worn_only_the_class_value_grows()
    {
        Assert.Equal(Grown(Class, IntBp(40)), Make(Build(0, 40)).Stats.MAtk);
    }

    [Fact]
    public void A_weapons_attack_grows_with_the_stat_and_other_flats_do_not()
    {
        var spec = Make(Build(0, 40), Wearing(Flat(ItemStats.MAtk, 50), Flat("armor", 9)));

        Assert.Equal(Grown(Class + 50, IntBp(40)), spec.Stats.MAtk);
        Assert.Equal(Make(Build(0, 40)).Stats.Armor + 9, spec.Stats.Armor);
    }

    [Fact]
    public void An_attack_below_zero_counts_as_zero_before_the_stat()
    {
        Assert.Equal(0, Make(Build(0, 40), Wearing(Flat(ItemStats.MAtk, -100_000))).Stats.MAtk);
    }

    [Fact]
    public void A_convert_moves_the_multiplier_to_the_other_stat()
    {
        var spec = Make(Build(40, 0), Wearing(Flat(ItemStats.MAtk, 50), new StatConvert(ItemStats.MAtk, StatId.Str)));

        Assert.Equal(Grown(Class + 50, 40 * Game.Stats!.Int.MAtkBp), spec.Stats.MAtk);
    }

    [Fact]
    public void A_conditional_amount_adds_what_it_would_have_added_for_the_whole_fight()
    {
        var low = new SkillConditions { SelfHpBelowBp = 3000 };
        var spec = Make(Build(0, 40), Wearing(Flat(ItemStats.MAtk, 50), Flat(ItemStats.MAtk, 37, low)));

        var modifier = spec.Skills.SelectMany(s => s.Def.Effects).OfType<ModifierEffect>()
            .Single(m => m.Stat == "flat.mAtk");

        Assert.Equal(Grown(Class + 87, IntBp(40)), spec.Stats.MAtk + modifier.Value.At(1));
    }

    [Theory]
    [InlineData(100, 100, 0)]
    [InlineData(100, 40, -60)]
    public void The_other_hands_difference_grows_with_the_stat(int first, int second, int written)
    {
        var worn = Wearing(Flat(ItemStats.PAtk, first)) with
        {
            WeaponBase = new ItemEffect[] { Flat(ItemStats.PAtk, first) },
            OffHandBase = new ItemEffect[] { Flat(ItemStats.PAtk, second) },
            OffHandWeapon = "sword",
        };
        Assert.Equal(written, EquipmentRules.OffHandPAtkDelta(worn));
        var skill = Game.Skills.Single(s => s.Id == "two-weapon-fighting");
        var build = Build(40, 0) with
        {
            ClassLevels = Enumerable.Repeat(ClassId.Fighter, 5).Concat(Enumerable.Repeat(ClassId.Rogue, 5)).ToList(),
            SkillLevels = new SkillLevel[] { new("weapon-training", 2), new("light-feet", 2), new(skill.Id, 1) },
        };

        var spec = Make(build, worn);
        var bare = Make(build with { Stats = StatAllocation.None });
        var bp = 40 * Game.Stats!.Str.PAtkBp;

        Assert.Equal(Grown(bare.Stats.PAtk + first, bp), spec.Stats.PAtk);
        Assert.Equal(Grown(bare.Stats.PAtk + second, bp), spec.Stats.PAtk + spec.OffHand!.PAtkDelta);
    }
}
