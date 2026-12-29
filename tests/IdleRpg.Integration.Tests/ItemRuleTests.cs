using IdleRpg.Core;

namespace IdleRpg.Tests;

/// <summary>Rolling pieces, wearing them and counting sets (task 31).</summary>
public class ItemRuleTests
{
    private static ItemCatalog Items => ItemFixtures.Game.Items;

    private static ItemDef Item(string id) => Items.Find(id)!;

    private static ItemInstance Roll(string id, ulong seed = 1) =>
        ItemRoller.Roll(Items, Item(id), new Pcg32(seed), id + "#" + seed);

    private static CharacterBuild Build(int str = 0, params (string Key, string Item)[] worn) =>
        new CharacterBuild(
            "worn", new[] { ClassId.Fighter }, Array.Empty<SkillLevel>(), Array.Empty<LoadoutEntry>())
        {
            CharacterLevel = 60,
            Stats = new StatAllocation(Str: str),
            Equipment = worn.ToDictionary(w => w.Key, w => Roll(w.Item)),
        };

    private static Outfit Wear(CharacterBuild build) => Wearing.Of(Items, build, Array.Empty<SkillDef>());

    [Fact]
    public void The_same_seed_rolls_the_same_piece()
    {
        var first = Roll("test-sword", 77);
        var again = Roll("test-sword", 77);

        Assert.Equal(first.Tier, again.Tier);
        Assert.Equal(first.Base, again.Base);
        Assert.Equal(first.Rows, again.Rows);
    }

    [Fact]
    public void A_piece_draws_as_many_different_rows_as_its_tier()
    {
        var rng = new Pcg32(5);
        for (var i = 0; i < 200; i++)
        {
            var piece = ItemRoller.Roll(Items, Item("test-sword"), rng, "x");

            Assert.InRange(piece.Tier, 1, 5);
            Assert.Equal(piece.Tier, piece.Rows.Select(r => r.RowId).Distinct().Count());
        }

        var fixedRows = Roll("big-head-0");
        Assert.Equal(0, fixedRows.Tier);
        Assert.Equal(new[] { "r0", "r1", "r2", "r3" }, fixedRows.Rows.Select(r => r.RowId));
    }

    [Fact]
    public void Tiers_come_up_at_their_chances()
    {
        var rng = new Pcg32(11);
        var counts = new int[6];
        const int Rolls = 40000;
        for (var i = 0; i < Rolls; i++)
        {
            counts[ItemRoller.Roll(Items, Item("test-sword"), rng, "x").Tier]++;
        }

        var expected = new[] { 0, 5000, 2700, 1500, 650, 150 };
        for (var tier = 1; tier <= 5; tier++)
        {
            Assert.InRange(counts[tier] * 10000 / Rolls, expected[tier] - 100, expected[tier] + 100);
        }
    }

    [Fact]
    public void Rare_rows_come_up_by_their_weight()
    {
        var rng = new Pcg32(13);
        var rare = 0;
        var all = 0;
        for (var i = 0; i < 80000; i++)
        {
            var piece = ItemRoller.Roll(Items, Item("test-sword"), rng, "x");
            if (piece.Tier == 1)
            {
                all++;
                rare += piece.Rows[0].RowId.StartsWith("rare", StringComparison.Ordinal) ? 1 : 0;
            }
        }

        // Two rows of weight 35 against four of 100.
        Assert.InRange(rare * 10000 / all, 1490 - 100, 1490 + 100);
    }

    [Fact]
    public void A_higher_row_value_comes_up_less()
    {
        var row = new ItemRowDef("r", "normal", new CapacityGrant(), 14, 20, 1);
        var counts = new SortedDictionary<int, int>();
        for (var position = 0; position < ItemInstance.Positions; position++)
        {
            var value = ItemValues.RowValue(Items.Rolls, row, position);
            counts[value] = counts.GetValueOrDefault(value) + 1;
        }

        Assert.Equal(new[] { 14, 15, 16, 17, 18, 19, 20 }, counts.Keys);
        // The task's figures in tenths of a percent, to the rounding (the fifth step is 9.45).
        foreach (var (tenths, count) in new[] { 400, 166, 127, 107, 94, 85, 20 }.Zip(counts.Values))
        {
            Assert.InRange(count, tenths * 10 - 5, tenths * 10 + 5);
        }
    }

    [Theory]
    [InlineData(40, 0, 38)]
    [InlineData(40, 5000, 40)]
    [InlineData(40, 9999, 42)]
    [InlineData(-1000, 0, -950)]
    [InlineData(-1000, 9999, -1050)]
    [InlineData(1, 0, 1)]
    public void A_base_value_swings_five_percent_either_way(int written, int position, int value)
    {
        var made = ItemValues.Base(Items.Rolls, new CapacityGrant { Value = written }, position);

        Assert.Equal(value, made.Value);
    }

    [Fact]
    public void A_piece_keeps_its_place_in_the_range_when_the_numbers_change()
    {
        var row = Item("test-sword").Rows[0];
        var retuned = row with { Min = 20, Max = 60, Step = 10 };

        Assert.Equal(6, ItemValues.RowValue(Items.Rolls, row, 9999));
        Assert.Equal(60, ItemValues.RowValue(Items.Rolls, retuned, 9999));
    }

    [Fact]
    public void A_two_handed_weapon_doubles_its_rows_but_adds_one_to_skill_levels()
    {
        var staff = Item("test-staff");
        ItemEffect Row(string id, bool heavy) =>
            ItemValues.Row(Items, staff.Rows.First(r => r.Id == id), 9999, heavy);

        Assert.Equal(2 * Row("int", false).Value, Row("int", true).Value);
        Assert.Equal(Row("lvl", false).Value + 1, Row("lvl", true).Value);
        Assert.Equal(Row("proc", false).Value, Row("proc", true).Value);
    }

    [Fact]
    public void A_two_handed_weapon_takes_the_other_hand()
    {
        var outfit = Wear(Build(0, ("weapon", "test-staff"), ("offhand", "test-shield")));

        var problem = Assert.Single(outfit.Problems);
        Assert.Equal((EquipProblemCodes.TwoHanded, "offhand"), (problem.Code, problem.Key));
        Assert.Equal("test-pole", outfit.Effects.Weapon);
        Assert.Equal(new[] { "item:test-staff" }, outfit.Effects.Sources.Select(s => s.Id));
    }

    [Fact]
    public void The_same_accessory_is_not_worn_twice()
    {
        var outfit = Wear(Build(0, ("accessory:1", "test-ring"), ("accessory:2", "test-ring")));

        Assert.Equal(EquipProblemCodes.DuplicateItem, Assert.Single(outfit.Problems).Code);
        Assert.Single(outfit.Effects.Sources);
    }

    [Fact]
    public void Requirements_count_only_the_points_put_in()
    {
        // The ring can roll STR; it does not help to reach the sword's 20.
        var short19 = Wear(Build(19, ("weapon", "test-sword"), ("accessory:1", "test-ring")));
        var enough = Wear(Build(20, ("weapon", "test-sword")));

        Assert.Equal(EquipProblemCodes.RequirementNotMet, Assert.Single(short19.Problems).Code);
        Assert.Null(short19.Effects.Weapon);
        Assert.Empty(enough.Problems);
        Assert.Equal("test-blade", enough.Effects.Weapon);
    }

    [Fact]
    public void Pieces_the_game_no_longer_has_stay_and_do_nothing()
    {
        var build = Build(0, ("head", "test-tome"), ("legs", "test-belt")) with { };
        var worn = new Dictionary<string, ItemInstance>(build.Equipment)
        {
            ["head"] = build.Equipment["head"] with { DefId = "gone" },
            ["legs"] = build.Equipment["legs"] with { Tier = 1, Rows = new[] { new ItemRowRoll("gone", 0) } },
            ["nowhere"] = build.Equipment["head"],
        };

        var outfit = Wear(build with { Equipment = worn });

        Assert.Equal(
            new[] { EquipProblemCodes.UnknownSlot, EquipProblemCodes.UnknownItem, EquipProblemCodes.UnknownRow },
            outfit.Problems.Select(p => p.Code));
        Assert.Equal(3, outfit.Items.Count);
        Assert.All(outfit.Items, i => Assert.False(i.Usable));
        Assert.Empty(outfit.Effects.Sources);
    }

    [Fact]
    public void Set_bonuses_add_up_and_their_counts_are_free()
    {
        var keys = new[] { "head", "chest", "legs", "feet", "back", "accessory:1", "accessory:2", "offhand" };
        var ids = Items.Sets.First(s => s.Id == "big").Pieces;
        IReadOnlyList<ItemEffect> Bonus(int pieces)
        {
            var outfit = Wear(Build(0, keys.Zip(ids).Take(pieces).ToArray()));
            Assert.Empty(outfit.Problems);
            return outfit.Effects.Sources.FirstOrDefault(s => s.Id == "set:big")?.Effects ?? Array.Empty<ItemEffect>();
        }

        Assert.Empty(Bonus(1));
        Assert.Equal(new[] { 1 }, Bonus(4).Select(e => e.Value));
        Assert.Equal(new[] { 1, 2 }, Bonus(5).Select(e => e.Value));
        Assert.Equal(new[] { 1, 2, 3 }, Bonus(8).Select(e => e.Value));
    }

    [Fact]
    public void A_two_handed_piece_counts_as_two_and_a_repeat_counts_once()
    {
        var heavy = Wear(Build(
            0, ("weapon", "heavy-weapon-2"), ("head", "heavy-head-0"), ("chest", "heavy-chest-1")));
        Assert.Equal(4, heavy.Sets.Single().Count);
        Assert.Contains(heavy.Effects.Sources, s => s.Id == "set:heavy");

        var piece = Items.Sets.First(s => s.Id == "big").Pieces[5];
        var twice = Wear(Build(0, ("accessory:1", piece), ("accessory:2", piece)));
        Assert.Equal(1, twice.Sets.Single().Count);
    }

    [Fact]
    public void Sets_uniques_and_plain_items_are_worn_together()
    {
        var outfit = Wear(Build(
            20, ("head", "four-head-0"), ("chest", "four-chest-1"), ("legs", "four-legs-2"), ("feet", "four-feet-3"),
            ("offhand", "two-offhand-0"), ("back", "two-back-1"), ("accessory:1", "test-triple"),
            ("accessory:2", "test-ring"), ("weapon", "test-sword")));

        Assert.Empty(outfit.Problems);
        Assert.Equal(
            new[] { ("four", 4), ("two", 2) }, outfit.Sets.Select(s => (s.Set.Id, s.Count)));
        Assert.Equal(11, outfit.Effects.Sources.Count);
    }
}
