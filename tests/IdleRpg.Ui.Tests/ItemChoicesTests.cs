using IdleRpg.Core;
using IdleRpg.Data;
using IdleRpg.Web;

namespace IdleRpg.Tests;

/// <summary>Asking for a value of a piece and storing a roll come to the same (task 40).</summary>
public class ItemChoicesTests
{
    private static readonly GameData Game = GameData.Load(TestPaths.GameData);
    private static readonly ItemChoices Choices = new(Game);

    [Fact]
    public void The_position_of_every_value_of_every_line_of_every_item_gives_that_value()
    {
        foreach (var item in Game.Items.Items)
        {
            var report = Choices.Of(item.Id)!;
            var heavy = item.Weapon != null && Wearing.TwoHanded(Game.Items, item);

            Assert.Equal(item.Base.Count, report.Base.Count);
            for (var i = 0; i < item.Base.Count; i++)
            {
                Check(report.Base[i], p => ItemValues.Base(Game.Items.Rolls, item.Base[i], p).Value, item.Id);
            }

            Assert.Equal(item.Rows.Select(r => r.Id), report.Rows.Select(r => r.Id));
            for (var i = 0; i < item.Rows.Count; i++)
            {
                Check(report.Rows[i].Values, p => ItemValues.Row(Game.Items, item.Rows[i], p, heavy).Value, item.Id);
            }
        }
    }

    // Each listed value is had at its position, and there is no value that is not listed.
    private static void Check(IReadOnlyList<ValueChoice> listed, Func<int, int> value, string item)
    {
        var have = Enumerable.Range(0, ItemInstance.Positions).Select(value).Distinct().ToList();
        var said = listed.Select(c => value(c.Position)).ToList();

        Assert.True(have.SequenceEqual(said), item + ": " + string.Join(",", have) + " / " + string.Join(",", said));
    }

    [Fact]
    public void Only_a_rolled_kind_has_tiers_to_choose()
    {
        foreach (var item in Game.Items.Items)
        {
            var kind = Game.Items.Kinds.Single(k => k.Id == item.Kind);

            Assert.Equal(kind.RollByTier, Choices.Of(item.Id)!.Tiers.Count > 0);
        }

        Assert.Null(Choices.Of("no-such-item"));
    }
}
