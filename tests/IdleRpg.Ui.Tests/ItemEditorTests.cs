using IdleRpg.Core;
using IdleRpg.Data;
using IdleRpg.Web;

namespace IdleRpg.Tests;

/// <summary>The items page says what every effect does and never has text of its own for one item.</summary>
public class ItemEditorTests
{
    private static readonly GameData Game = GameData.Load(TestPaths.GameData);

    [Fact]
    public void Every_effect_of_every_item_and_set_has_words()
    {
        var text = new ItemText(Game);
        var effects = Game.Items.Items.SelectMany(i => i.Base.Concat(i.Powers).Concat(i.Rows.Select(r => r.Effect)))
            .Concat(Game.Items.Sets.SelectMany(s => s.Bonuses).SelectMany(b => b.Effects));

        Assert.All(effects, e =>
        {
            var said = text.Describe(e);
            Assert.NotEqual(e.Type, said);
            // A tag or stat the converter does not know would show as written in the data.
            Assert.DoesNotContain("status:", said);
            Assert.DoesNotContain("element:", said);
            Assert.DoesNotContain("Bp", said);
        });
    }

    [Fact]
    public void A_rolled_piece_of_a_chosen_tier_is_reported_on_its_card()
    {
        var editor = new ItemEditor(Game);
        var item = Game.Items.Items.First(i => Game.Items.Kinds.Single(k => k.Id == i.Kind).RollByTier);
        var rolled = editor.Roll(item.Id, 7, 5);
        var piece = System.Text.Json.JsonSerializer.Serialize(rolled);

        Assert.Contains("\"tier\":5", piece);
        Assert.Null(editor.Roll("no-such-item", 7, null));
        Assert.Null(editor.Roll(item.Id, 7, 9));
    }
}
