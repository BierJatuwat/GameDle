using IdleRpg.Core;
using IdleRpg.Data;
using IdleRpg.Sim;

namespace IdleRpg.Tests;

/// <summary>The four ways the values of worn items are picked (task 43).</summary>
public class ItemRollTests
{
    private static readonly GameData Data = GameData.Load(TestPaths.GameData);
    private static readonly BuildGenerator Generator = new(Data);

    private static readonly IReadOnlyList<CharacterBuild> Builds =
        Enumerable.Range(0, 400).Select(i => Generator.WholeAt(3, i)).ToList();

    private static CharacterBuild At(CharacterBuild build, RollMode mode, ulong seed = 0) =>
        ItemRolls.With(Data.Items, build, mode, seed);

    private static IReadOnlyList<WornItem> Worn(CharacterBuild build) =>
        Wearing.Of(Data.Items, build, Data.Skills).Items;

    [Fact]
    public void Low_is_never_better_than_middle_and_middle_never_better_than_high()
    {
        var penalties = 0;

        Assert.All(Builds, build =>
        {
            var (low, middle, high) = (Worn(At(build, RollMode.Low)), Worn(At(build, RollMode.Middle)),
                Worn(At(build, RollMode.High)));
            for (var i = 0; i < middle.Count; i++)
            {
                var item = middle[i].Def!;
                for (var b = 0; b < item.Base.Count; b++)
                {
                    var written = item.Base[b];
                    // Which way is good for the wearer, whatever the sign.
                    var sign = ItemRolls.HigherIsBetter(written with { Value = 1 }, isBase: true) ? 1 : -1;
                    Assert.True(sign * low[i].Base[b].Value <= sign * middle[i].Base[b].Value);
                    Assert.True(sign * middle[i].Base[b].Value <= sign * high[i].Base[b].Value);
                    penalties += sign * written.Value < 0 ? 1 : 0;
                }

                for (var r = 0; r < middle[i].Rows.Count; r++)
                {
                    var sign = ItemRolls.HigherIsBetter(middle[i].Rows[r].Row.Effect, isBase: false) ? 1 : -1;
                    Assert.True(sign * low[i].Rows[r].Effect.Value <= sign * middle[i].Rows[r].Effect.Value);
                    Assert.True(sign * middle[i].Rows[r].Effect.Value <= sign * high[i].Rows[r].Effect.Value);
                }
            }
        });
        Assert.True(penalties > 0);
    }

    [Fact]
    public void A_penalty_is_lightest_in_the_high_roll()
    {
        FlatBonus Flat(int value) => new("moveMsPerHex") { Value = value };
        var slower = new ModifierBonus("attackSpeedBp") { Value = -1000 };

        // Faster feet are a negative number: the bigger it is, the better.
        Assert.True(ItemRolls.HigherIsBetter(Flat(-80), isBase: true));
        Assert.False(ItemRolls.HigherIsBetter(Flat(80), isBase: true));
        Assert.False(ItemRolls.HigherIsBetter(slower, isBase: true));
        Assert.True(ItemRolls.HigherIsBetter(slower with { Value = 500 }, isBase: true));
        // A row runs from its smallest number to its largest.
        Assert.False(ItemRolls.HigherIsBetter(Flat(-80), isBase: false));
        Assert.True(ItemRolls.HigherIsBetter(slower, isBase: false));
    }

    [Fact]
    public void Only_the_positions_change()
    {
        Assert.All(Builds.Take(100), build => Assert.All(
            new[] { RollMode.Low, RollMode.Middle, RollMode.High, RollMode.Seeded }, mode =>
            {
                var changed = At(build, mode, 5);
                Assert.Equal(build.Equipment.Keys.Order(), changed.Equipment.Keys.Order());
                Assert.All(build.Equipment, pair =>
                {
                    var other = changed.Equipment[pair.Key];
                    Assert.Equal((pair.Value.DefId, pair.Value.Tier), (other.DefId, other.Tier));
                    Assert.Equal(pair.Value.Rows.Select(r => r.RowId), other.Rows.Select(r => r.RowId));
                });
                Assert.Equal(build.Loadout, changed.Loadout);
            }));
    }

    [Fact]
    public void Every_built_build_stays_legal_in_all_four()
    {
        Assert.All(Builds, build =>
        {
            foreach (var mode in new[] { RollMode.Low, RollMode.Middle, RollMode.High, RollMode.Seeded })
            {
                Assert.Empty(Generator.Problems(At(build, mode, 11)));
            }
        });
    }

    [Fact]
    public void A_seeded_piece_is_thrown_as_the_game_throws_a_new_one()
    {
        var item = Data.Items.Items.First(i => i.Kind == "unique");
        var piece = new ItemInstance("x", item.Id)
        {
            Base = item.Base.Select(_ => 0).ToList(),
            Rows = item.Rows.Select(r => new ItemRowRoll(r.Id, 0)).ToList(),
        };
        var slot = Data.Items.Slots.First(s => s.Id == item.Slot);
        var build = new CharacterBuild("x", new[] { ClassId.Fighter }, Array.Empty<SkillLevel>(), Array.Empty<LoadoutEntry>())
        {
            Equipment = new Dictionary<string, ItemInstance> { [slot.Key(0)] = piece },
        };

        var seeded = At(build, RollMode.Seeded, 9).Equipment[slot.Key(0)];
        var rolled = ItemRoller.Roll(Data.Items, item, new Pcg32(9, 3_000_000_000UL), "x");

        Assert.Equal(rolled.Base, seeded.Base);
        Assert.Equal(rolled.Rows, seeded.Rows);
        Assert.NotEqual(seeded.Base, At(build, RollMode.Seeded, 10).Equipment[slot.Key(0)].Base);
    }
}
