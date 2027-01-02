using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Tests;

/// <summary>Holding two great weapons, and a sword in a Rogue's other hand (task 52).</summary>
public class DualHeavyTests
{
    private static readonly GameData Data = GameData.Load(TestPaths.GameData);

    private const string Main = "weapon";
    private const string Other = "offhand";

    private static ItemInstance Piece(string id)
    {
        var item = Data.Items.Find(id)!;
        var kind = Data.Items.Kinds.First(k => k.Id == item.Kind);
        var tier = kind.RollByTier ? Data.Items.Tiers.Max(t => t.Rows) : 0;
        var rows = kind.RollByTier ? item.Rows.Take(tier) : item.Rows;
        return new ItemInstance("t-" + id, id)
        {
            Tier = tier,
            Base = item.Base.Select(_ => 5000).ToList(),
            Rows = rows.Select(r => new ItemRowRoll(r.Id, 5000)).ToList(),
        };
    }

    private static CharacterBuild Build(ClassId cls, int classLevel, string passive, int level, string main, string other) =>
        new("t", Enumerable.Repeat(cls, classLevel).ToList(), new[] { new SkillLevel(passive, level) },
            Array.Empty<LoadoutEntry>())
        {
            Equipment = new Dictionary<string, ItemInstance> { [Main] = Piece(main), [Other] = Piece(other) },
        };

    private static CharacterBuild Great(int classLevel = 9, int level = 5) =>
        Build(new ClassId("Fighter"), classLevel, "two-weapon-fighting", level,
            "warbreaker-greatsword", "headsman-greatsword");

    private static Outfit Worn(CharacterBuild build) => Wearing.Of(Data.Items, build, Data.Skills);

    // Stat needs of the items are another rule and are not looked at here.
    private static CharacterBuild Able(CharacterBuild build) =>
        build with { Stats = new StatAllocation(200, 200, 200, 200, 200, 200) };

    [Fact]
    public void Two_great_weapons_are_worn_once_both_conditions_are_met()
    {
        var outfit = Worn(Able(Great()));

        Assert.Empty(outfit.Problems);
        Assert.Equal("greatsword", outfit.Effects.Weapon);
        Assert.Equal("greatsword", outfit.Effects.OffHandWeapon);
    }

    [Theory]
    [InlineData(8, 5)]
    [InlineData(9, 4)]
    public void Either_condition_missing_refuses_the_second_and_keeps_it_on(int classLevel, int level)
    {
        var build = Able(Great(classLevel, level));
        var outfit = Worn(build);

        var problem = Assert.Single(outfit.Problems);
        Assert.Equal(Other, problem.Key);
        Assert.Equal(EquipProblemCodes.OffHandNotAllowed, problem.Code);
        Assert.Null(outfit.Effects.OffHandWeapon);
        Assert.Equal(0, outfit.Effects.PairCapacity);
        Assert.True(build.Equipment.ContainsKey(Other));
    }

    [Fact]
    public void Neither_great_weapon_gets_the_doubled_rows_of_two_hands()
    {
        var alone = Able(Great()) with
        {
            Equipment = new Dictionary<string, ItemInstance> { [Main] = Piece("warbreaker-greatsword") },
        };
        var single = Worn(alone).Items.Single(w => w.Key == Main);
        var paired = Worn(Able(Great())).Items.Single(w => w.Key == Main);
        var rule = Data.Items.TwoHanded;

        Assert.NotEmpty(rule);
        Assert.NotEqual(single.Rows.Select(r => r.Effect), paired.Rows.Select(r => r.Effect));
        Assert.Equal(
            paired.Rows.Select(r => r.Effect),
            paired.Instance.Rows.Select(r => ItemValues.Row(
                Data.Items, paired.Def!.Rows.First(d => d.Id == r.RowId), r.Position, false)));
    }

    [Fact]
    public void Each_great_weapon_of_a_pair_counts_one_piece_of_its_set()
    {
        var sets = Data.Items.Sets.Where(s => s.Pieces.Contains("warbreaker-greatsword")
            || s.Pieces.Contains("headsman-greatsword")).ToList();

        var paired = Worn(Able(Great())).Sets;

        Assert.All(sets, s => Assert.Equal(
            new[] { "warbreaker-greatsword", "headsman-greatsword" }.Count(s.Pieces.Contains),
            paired.Single(p => p.Set.Id == s.Id).Count));
    }

    [Fact]
    public void The_pool_grows_only_while_the_pair_is_held()
    {
        var with = Able(Great());
        var without = with with
        {
            Equipment = new Dictionary<string, ItemInstance> { [Main] = Piece("warbreaker-greatsword") },
        };
        var expected = Data.Skills.Single(s => s.Id == "two-weapon-fighting").OffHand!.Mastery!.Capacity;

        int Pool(CharacterBuild b) => CapacityRules.Pool(Data.Capacity, Data.Skills, b, Worn(b).Effects).FromPassives;

        Assert.True(expected > 0);
        Assert.Equal(expected, Pool(with) - Pool(without));
        Assert.Equal(expected, Worn(with).Effects.PairCapacity);
    }

    [Fact]
    public void The_same_great_weapon_cannot_be_in_both_hands()
    {
        var build = Able(Great()) with
        {
            Equipment = new Dictionary<string, ItemInstance>
            {
                [Main] = Piece("warbreaker-greatsword"), [Other] = Piece("warbreaker-greatsword"),
            },
        };

        Assert.NotEmpty(Worn(build).Problems);
    }

    [Fact]
    public void A_rogue_takes_a_sword_in_the_other_hand_only_once_it_is_mastered()
    {
        var sword = Data.Items.Items.Where(i => i.Weapon == "sword").Select(i => i.Id).Take(2).ToList();
        var dagger = Data.Items.Items.First(i => i.Weapon == "dagger").Id;
        CharacterBuild Rogue(int classLevel, int level) =>
            Able(Build(new ClassId("Rogue"), classLevel, "twin-fangs", level, dagger, sword[0]));

        Assert.Empty(Worn(Rogue(5, 5)).Problems);
        Assert.NotEmpty(Worn(Rogue(4, 5)).Problems);
        Assert.NotEmpty(Worn(Rogue(5, 4)).Problems);
        Assert.Equal(0, Worn(Rogue(5, 5)).Effects.PairCapacity);
    }

    [Fact]
    public void The_other_hand_strikes_with_the_share_of_the_passive()
    {
        // A legal fighter: only the stats the two swords ask for.
        var needed = StatAllocation.None;
        foreach (var (stat, value) in Great().Equipment.Values.SelectMany(p => Data.Items.Find(p.DefId)!.Requires))
        {
            needed = needed.With(stat, Math.Max(needed.Of(stat), value));
        }

        var build = Great() with
        {
            CharacterLevel = 100,
            Stats = needed,
            SkillLevels = new[] { new SkillLevel("weapon-training", 5), new SkillLevel("two-weapon-fighting", 5) },
        };
        var factory = new UnitFactory(
            Data.Skills, Data.ClassStats, Data.ClassTiers, Data.Combat, new BaseStatCalculator(Data.ClassStats),
            Data.Companions, Data.Stats, Data.Weapons);
        var passive = Data.Skills.Single(s => s.Id == "two-weapon-fighting");

        var spec = factory.Create(build, new HexCell(3, 3), Worn(build).Effects);

        Assert.Equal("greatsword", spec.OffHand!.WeaponId);
        Assert.Equal(passive.OffHand!.ScaleBp.At(5), spec.OffHand.ScaleBp);
    }
}
