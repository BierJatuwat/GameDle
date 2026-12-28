using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Tests;

public class TagRuleTests
{
    private static readonly GameData Game = GameData.Load(TestPaths.GameData);

    private static TagRegistry Tags => Game.Combat.Tags;

    [Fact]
    public void Every_class_has_a_tag_and_every_status_a_group()
    {
        foreach (var id in Enum.GetValues<ClassId>())
        {
            Assert.True(Tags.IndexOf("class", TagRegistry.ClassTag(id)) >= 0, id.ToString());
        }

        foreach (var status in Enum.GetValues<StatusId>())
        {
            var name = status.ToString();
            var tag = Tags.With("status", char.ToLowerInvariant(name[0]) + name[1..]);
            Assert.Equal(StatusRules.IsImmobilizing(status), Tags.Has(tag, "status", "disabled"));
        }
    }
}
