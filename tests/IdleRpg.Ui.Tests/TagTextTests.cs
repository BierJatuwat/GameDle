using IdleRpg.Core;
using IdleRpg.Data;
using IdleRpg.Web;

namespace IdleRpg.Tests;

public class TagTextTests
{
    private static readonly GameData Game = GameData.Load(TestPaths.GameData);

    private static TagRegistry Tags => Game.Combat.Tags;

    [Fact]
    public void A_skill_card_shows_names_from_the_registry()
    {
        var shown = TagText.Card(Tags, Game.Skills.Single(s => s.Id == "toxic-cloud"));

        Assert.Equal(new[] { "kind", "element", "spread", "reach" }, shown.Select(t => t.Axis));
        Assert.Contains(shown, t => t.Name == Tags.Tags[Tags.IndexOf("element", "poison")].Name);
    }

    [Fact]
    public void Only_a_hit_carries_tags_to_the_page()
    {
        var hit = new DamageEvent(0, 1, 2, "basic", 5, 0, 10, false, AtkType.P)
        {
            Tags = Tags.With("source", "basic"),
        };
        var cast = new CastEvent(0, 1, "x", 2, 0, Array.Empty<HexCell>()) { Tags = Tags.With("source", "skill") };

        var written = EventJson.Write(hit, Tags)["tags"]!.AsArray();

        Assert.Equal(2, written.Count);
        Assert.Null(EventJson.Write(cast, Tags)["tags"]);
        Assert.Null(EventJson.Write(hit)["tags"]);
    }
}
