using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Tests;

public class TagTests
{
    private static readonly GameData Game = GameData.Load(TestPaths.GameData);

    private static TagRegistry Tags => Game.Combat.Tags;

    private static TagDef Tag(string id, string axis = "element", params string[] parents) =>
        new(id, id, id, axis, parents);

    [Fact]
    public void A_narrow_tag_brings_every_wider_one()
    {
        var fire = Tags.With("element", "fire");

        Assert.True(Tags.Has(fire, "element", "fire"));
        Assert.True(Tags.Has(fire, "element", "elemental"));
        Assert.False(Tags.Has(fire, "element", "cold"));
        var stun = Tags.With("status", "stun");
        Assert.True(Tags.Has(stun, "status", "disabled"));
        Assert.True(Tags.Has(stun, "status", "control"));
    }

    [Fact]
    public void A_filter_takes_all_any_and_none_and_an_empty_one_takes_everything()
    {
        var hit = Tags.With("element", "fire").Union(Tags.With("source", "basic"));
        bool Matches(string[] all, string[] any, string[] none) =>
            Tags.Compile(new TagFilterDef(all, any, none)).Matches(hit);

        Assert.True(Matches(new string[0], new string[0], new string[0]));
        Assert.True(TagFilter.Everything.Matches(TagSet.Empty));
        Assert.True(Matches(new[] { "elemental", "direct" }, new string[0], new string[0]));
        Assert.False(Matches(new[] { "elemental", "skill" }, new string[0], new string[0]));
        Assert.True(Matches(new string[0], new[] { "cold", "basic" }, new string[0]));
        Assert.False(Matches(new string[0], new[] { "cold", "skill" }, new string[0]));
        Assert.False(Matches(new string[0], new string[0], new[] { "direct" }));
    }

    [Fact]
    public void A_word_two_axes_share_needs_the_axis_and_skills_mean_the_written_one()
    {
        Assert.Equal(-2, Tags.Resolve("poison"));
        Assert.Equal(Tags.IndexOf("status", "poison"), Tags.Resolve("status:poison"));
        Assert.Equal(Tags.IndexOf("element", "poison"), Tags.Written("poison"));
        Assert.Equal(-1, Tags.Written("critical"));
    }

    [Fact]
    public void More_than_64_tags_still_compare()
    {
        var tags = Enumerable.Range(0, 200).Select(i => i == 0 ? Tag("t0") : Tag($"t{i}", "element", $"t{i - 1}"))
            .ToList();
        var registry = new TagRegistry(new[] { new TagAxisDef("element", "e", true, true) }, tags);

        var last = registry.With("element", "t199");

        Assert.True(registry.Has(last, "element", "t0"));
        Assert.True(registry.Has(last, "element", "t150"));
        Assert.False(registry.Has(registry.With("element", "t70"), "element", "t134"));
    }

    [Theory]
    [InlineData("shared/tags.json", "\"id\":\"fire\"", "\"id\":\"cold\"", "two tags of the axis have this id")]
    [InlineData("shared/tags.json", "\"in\": [\"elemental\"]", "\"in\": [\"nothing\"]", "unknown tag 'nothing'")]
    [InlineData("shared/tags.json", "\"in\": [\"elemental\"]", "\"in\": [\"direct\"]", "belongs to another axis")]
    [InlineData("shared/tags.json", "\"id\": \"elemental\"", "\"id\": \"elemental\", \"in\": [\"fire\"]", "in a circle")]
    [InlineData("shared/events.json", "\"id\": \"fallen\"", "\"id\": \"fallen\", \"in\": [\"kill\"]", "in a circle")]
    [InlineData("shared/events.json", "\"id\": \"helped\"", "\"id\": \"fallen\"", "two events have this id")]
    public void A_broken_registry_does_not_load_and_says_where(string file, string old, string changed, string message)
    {
        var error = Load(file, old, changed);

        Assert.Contains(error.Errors, e => e.Message.Contains(message) && e.File == Path.GetFileName(file));
    }

    [Fact]
    public void A_skill_with_an_unknown_tag_does_not_load()
    {
        var error = Load("character/skills/sorcerer.json", "\"fire\"", "\"ember\"");

        Assert.Contains(error.Errors, e => e.Field == "tags" && e.Message == "unknown tag 'ember'" && e.Id != "");
    }

    // The game data with one piece of one file replaced; spacing around the ids does not matter.
    private static GameDataException Load(string file, string old, string changed)
    {
        var copy = Directory.CreateTempSubdirectory("tags").FullName;
        foreach (var source in Directory.GetFiles(TestPaths.GameData, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(copy, Path.GetRelativePath(TestPaths.GameData, source));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(source, target);
        }

        var path = Path.Combine(copy, "definitions", file);
        var text = File.ReadAllText(path);
        var pattern = System.Text.RegularExpressions.Regex.Escape(old).Replace("\\ ", "\\s*").Replace(":", ":\\s*")
            .Replace("\\[", "\\[\\s*").Replace("]", "\\s*]");
        var regex = new System.Text.RegularExpressions.Regex(pattern);
        Assert.Matches(regex, text);
        File.WriteAllText(path, regex.Replace(text, changed, 1));
        try
        {
            return Assert.Throws<GameDataException>(() => GameData.Load(copy));
        }
        finally
        {
            Directory.Delete(copy, true);
        }
    }
}
