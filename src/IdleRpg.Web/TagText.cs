using System.Linq;
using IdleRpg.Core;

namespace IdleRpg.Web;

/// <summary>Tags as the pages show them. Every name comes from the registry.</summary>
public static class TagText
{
    public sealed record Shown(string Axis, string AxisName, string Name);

    private static Shown Of(TagRegistry registry, TagDef tag) =>
        new(tag.Axis, registry.Axes.First(a => a.Id == tag.Axis).Name, tag.Name);

    /// <summary>All the tags of one occurrence, in registry order.</summary>
    public static IReadOnlyList<Shown> Of(TagRegistry registry, TagSet set) =>
        registry.In(set).Select(t => Of(registry, t)).ToList();

    /// <summary>
    /// What a skill's card shows: its kind, element and keywords, and for one aimed at enemies, how many
    /// and how far. Read off the skill's base form.
    /// </summary>
    public static IReadOnlyList<Shown> Card(TagRegistry registry, SkillDef skill)
    {
        var found = skill.Tags
            .Select(registry.Written)
            .Where(i => i >= 0 && registry.Tags[i].Axis is "kind" or "element" or "keyword")
            .ToList();
        if (skill.Targeting is { Affects: Affects.Enemies } targeting)
        {
            found.Add(registry.IndexOf("spread", TagRules.IsSpread(skill) ? "multi" : "single"));
            found.Add(registry.IndexOf("reach", TagRules.IsMelee(targeting.Range) ? "melee" : "ranged"));
        }

        return found.Where(i => i >= 0).Select(i => Of(registry, registry.Tags[i])).ToList();
    }
}
