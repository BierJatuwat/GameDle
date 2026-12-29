using IdleRpg.Core;
using IdleRpg.Data;
using IdleRpg.Web;

namespace IdleRpg.Tests;

/// <summary>The item list page is filled from the data alone (task 32).</summary>
public class ItemListTests
{
    private static readonly GameData Game = GameData.Load(TestPaths.GameData);

    private static readonly ItemListReport Report = new ItemList(Game).All();

    [Fact]
    public void Every_item_in_the_data_is_listed()
    {
        Assert.Equal(Game.Items.Items.Select(i => i.Id), Report.Items.Select(i => i.Id));
        Assert.All(Report.Items, i => Assert.Equal(Game.Items.Find(i.Id)!.Rows.Count, i.Rows.Count));
    }

    [Fact]
    public void A_skill_finds_every_item_that_raises_or_casts_it()
    {
        var found = Report.Items.Where(i => i.Search.Contains("fireball")).Select(i => i.Id).ToList();

        Assert.Contains("triple-flame-staff", found);
        Assert.Contains("fireball", Report.Items.Single(i => i.Id == "triple-flame-staff").Facets["skill"]);
    }

    [Fact]
    public void A_weapons_card_says_whose_attack_it_waits_for()
    {
        var sword = Report.Items.Single(i => i.Id == "veteran-sword");

        Assert.Contains(sword.Rows, r => r.Text.StartsWith("เมื่อตีปกติโดนด้วยอาวุธนี้", StringComparison.Ordinal));
        Assert.Contains("triple-flame-staff", Report.Items.Where(i => i.Search.Contains("fireball")).Select(i => i.Id));
        Assert.Contains("blaze-staff", Report.Items.Where(i => i.Search.Contains("fireball")).Select(i => i.Id));
    }

    [Fact]
    public void Picking_for_the_other_hand_offers_weapons_only_to_one_who_may_hold_two()
    {
        var one = new CharacterBuild(
            "w", new[] { ClassId.Fighter, ClassId.Fighter }, Array.Empty<SkillLevel>(), Array.Empty<LoadoutEntry>())
        {
            CharacterLevel = 100,
        };
        var two = one with { SkillLevels = new[] { new SkillLevel("two-weapon-fighting", 1) } };
        one = one with { Weapon = "sword" };
        two = two with { Weapon = "sword" };
        var list = new ItemList(Game);

        Assert.DoesNotContain("veteran-sword", list.Wearable(one, "offhand"));
        Assert.Contains("veteran-sword", list.Wearable(two, "offhand"));
        Assert.DoesNotContain("blaze-staff", list.Wearable(two, "offhand"));
    }

    [Fact]
    public void Every_answer_of_an_item_is_a_choice_of_its_filter()
    {
        foreach (var item in Report.Items)
        {
            foreach (var (facet, ids) in item.Facets)
            {
                var choices = Report.Facets.Single(f => f.Id == facet).Choices.Select(c => c.Id).ToList();
                Assert.All(ids, id => Assert.Contains(id, choices));
            }
        }
    }

    // The test items are in no code at all, so this is the page taking new data.
    [Fact]
    public void Items_added_to_the_data_show_up_with_their_new_kind_and_slot()
    {
        var report = new ItemList(ItemFixtures.Game).All();

        Assert.Contains(report.Items, i => i.Id == "test-relic");
        Assert.Contains(report.Facets.Single(f => f.Id == "slot").Choices, c => c.Id == "back");
        Assert.Contains(report.Facets.Single(f => f.Id == "kind").Choices, c => c.Id == "relic");
    }

    [Fact]
    public void What_a_character_can_wear_follows_the_points_put_in()
    {
        var bare = new CharacterBuild(
            "w", new[] { ClassId.Fighter }, Array.Empty<SkillLevel>(), Array.Empty<LoadoutEntry>())
        {
            CharacterLevel = 100,
        };
        var list = new ItemList(Game);
        var without = list.Wearable(bare);
        var with = list.Wearable(bare with { Stats = new StatAllocation(Agi: 30) });
        var needsAgi = Game.Items.Items.First(i => i.Requires.ContainsKey(StatId.Agi) && i.Requires.Count == 1);

        Assert.DoesNotContain(needsAgi.Id, without);
        Assert.Contains(needsAgi.Id, with);
    }
}
