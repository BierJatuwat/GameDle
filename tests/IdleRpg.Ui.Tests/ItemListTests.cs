using IdleRpg.Core;
using IdleRpg.Data;
using IdleRpg.Web;

namespace IdleRpg.Tests;

/// <summary>The items page shows whatever the data holds, with filters that follow it.</summary>
public class ItemListTests
{
    private static readonly GameData Game = GameData.Load(TestPaths.GameData);

    [Fact]
    public void Every_item_in_the_data_is_listed_with_its_rows_apart()
    {
        var report = new ItemList(Game).Report();

        Assert.Equal(Game.Items.Items.Select(i => i.Id), report.Items.Select(i => i.Id));
        foreach (var item in Game.Items.Items)
        {
            var card = report.Items.Single(c => c.Id == item.Id);
            Assert.Equal(item.Rows.Count, card.Rows.Sum(g => g.Text.Count));
            Assert.All(report.Filters, f => Assert.All(card.Values[f.Key], v => Assert.Contains(v, f.Options.Select(o => o.Id))));
        }
    }

    [Fact]
    public void Items_added_to_the_data_show_up_by_themselves()
    {
        var added = ItemFixtures.Game;
        var report = new ItemList(added).Report();

        Assert.True(added.Items.Items.Count > Game.Items.Items.Count);
        Assert.Equal(added.Items.Items.Select(i => i.Id), report.Items.Select(i => i.Id));
    }

    [Fact]
    public void A_skill_finds_every_item_that_strengthens_or_casts_it()
    {
        var report = new ItemList(Game).Report();
        var staff = report.Items.Single(i => i.Id == "triple-flame-staff");

        Assert.Contains("fireball", staff.Values["skill"]);
        Assert.Contains("fireball", staff.Search);
    }

    [Fact]
    public void Wearable_follows_the_stat_requirements()
    {
        var list = new ItemList(Game);
        var bare = new CharacterBuild(
            "bare", Array.Empty<ClassId>(), Array.Empty<SkillLevel>(), Array.Empty<LoadoutEntry>());

        var wearable = list.Wearable(bare, null);

        Assert.Equal(Game.Items.Items.Where(i => i.Requires.Count == 0).Select(i => i.Id), wearable);
        Assert.All(list.Wearable(bare, "head"), id => Assert.Equal("head", Game.Items.Find(id)!.Slot));
    }
}
