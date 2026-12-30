using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Sim;

/// <summary>When a thing is worth a look (task 44). Shown in the report beside what they caught.</summary>
public sealed record WatchRules(
    int CommonSharePercent, int LineUsesPercent, int BehindStages, int WinsPresets, int WinsWithinStages,
    int FewChoices)
{
    /// <summary>
    /// Common: used by at least 80% of the lines, a line using a thing when half of its champions do. Behind:
    /// a line's mean best stage this far under the best line's. Everywhere: one build within a stage of the
    /// first in this many enemy groups. A slot with two items or fewer to choose from is never called common.
    /// </summary>
    public static WatchRules Default { get; } = new(80, 50, 8, 3, 1, 2);
}

/// <summary>How often each thing is in the champions, and what about that is out of the ordinary.</summary>
public static class WatchList
{
    public const string Stat = "stat";
    public const string Skill = "skill";
    public const string Item = "item";
    public const string Weapon = "weapon";
    public const string Companion = "companion";

    // A stat counts as used from this many points.
    private const int StatUsedFrom = 40;

    /// <summary>The things one build uses: stats raised, skills equipped or passive, items, weapon, companion.</summary>
    public static IEnumerable<(string Kind, string Id)> Of(GameData data, CharacterBuild build, string companion)
    {
        foreach (var stat in Enum.GetValues<StatId>().Where(s => build.Stats.Of(s) >= StatUsedFrom))
        {
            yield return (Stat, stat.ToString().ToLowerInvariant());
        }

        var passives = build.LearnedSkillIds()
            .Where(id => build.LevelOf(id) > 0 && data.Skills.First(s => s.Id == id).Kind == SkillKind.Passive);
        foreach (var id in build.Loadout.Select(l => l.SkillId).Concat(passives).Distinct())
        {
            yield return (Skill, id);
        }

        foreach (var id in build.Equipment.Values.Select(p => p.DefId).Distinct())
        {
            yield return (Item, id);
        }

        if (BuildLines.Weapon(data, build) is { Length: > 0 } weapon)
        {
            yield return (Weapon, weapon);
        }

        yield return (Companion, companion);
    }

    public static IReadOnlyList<Use> Uses(
        GameData data, IReadOnlyList<(string Line, CharacterBuild Build, string Companion)> champions)
    {
        var all = champions
            .SelectMany(c => Of(data, c.Build, c.Companion).Select(t => (c.Line, t.Kind, t.Id)))
            .ToList();
        var sizes = champions.GroupBy(c => c.Line).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);

        Use Make(string kind, string id, string? line, int count) => new(
            kind, id, line, count,
            (int)Math.Round(100m * count / (line is null ? champions.Count : sizes[line]), MidpointRounding.AwayFromZero));

        return all.GroupBy(a => (a.Kind, a.Id)).Select(g => Make(g.Key.Kind, g.Key.Id, null, g.Count()))
            .Concat(all.GroupBy(a => (a.Kind, a.Id, a.Line)).Select(g => Make(g.Key.Kind, g.Key.Id, g.Key.Line, g.Count())))
            .OrderBy(u => u.Line, StringComparer.Ordinal)
            .ThenBy(u => u.Kind, StringComparer.Ordinal)
            .ThenByDescending(u => u.Count)
            .ThenBy(u => u.Id, StringComparer.Ordinal)
            .ToList();
    }

    public static IEnumerable<string> FewChoiceItems(GameData data, WatchRules rules) => data.Items.Slots
        .Where(s => data.Items.Items.Count(i => i.Slot == s.Id) <= rules.FewChoices)
        .SelectMany(s => data.Items.Items.Where(i => i.Slot == s.Id).Select(i => i.Id));

    public static IReadOnlyList<Watch> Find(
        GameData data, WatchRules rules, IReadOnlyList<Use> uses, IReadOnlyList<Champion> champions,
        IReadOnlyList<CrossScore> cross, int maxStage)
    {
        var found = new List<Watch>();
        var lines = champions.Select(c => c.Line).Distinct().Count();

        // Common: nearly every line leans on it.
        var few = FewChoiceItems(data, rules).ToHashSet(StringComparer.Ordinal);
        foreach (var thing in uses.Where(u => u.Line is not null && u.Share >= rules.LineUsesPercent)
            .GroupBy(u => (u.Kind, u.Id)))
        {
            var share = lines == 0 ? 0 : 100 * thing.Count() / lines;
            if (share >= rules.CommonSharePercent && !(thing.Key.Kind == Item && few.Contains(thing.Key.Id)))
            {
                found.Add(new Watch("common", $"{thing.Key.Kind}:{thing.Key.Id}", $"used by {thing.Count()} of {lines} lines"));
            }
        }

        // Unused: in no champion at all.
        var used = uses.Where(u => u.Line is null).Select(u => (u.Kind, u.Id)).ToHashSet();
        found.AddRange(data.Items.Items.Where(i => !used.Contains((Item, i.Id)))
            .Select(i => new Watch("unused", $"{Item}:{i.Id}", "in no champion")));
        found.AddRange(data.Skills.Where(s => !used.Contains((Skill, s.Id)))
            .Select(s => new Watch("unused", $"{Skill}:{s.Id}", "in no champion")));

        // Behind: a line far under the best one.
        var means = champions.GroupBy(c => c.Line)
            .Select(g => (Line: g.Key, Mean: decimal.Round((decimal)g.Sum(c => c.Stage) / g.Count(), 1)))
            .OrderByDescending(m => m.Mean)
            .ThenBy(m => m.Line, StringComparer.Ordinal)
            .ToList();
        found.AddRange(means.Where(m => means[0].Mean - m.Mean >= rules.BehindStages)
            .Select(m => new Watch("behind", m.Line, $"mean best stage {m.Mean}, {means[0].Line} has {means[0].Mean}")));

        // Everywhere: one build near the top against many enemy groups.
        var firsts = champions.GroupBy(c => c.Preset)
            .ToDictionary(g => g.Key, g => g.Max(c => c.Stage), StringComparer.Ordinal);
        foreach (var one in cross)
        {
            var near = one.Stages
                .Where(s => firsts.TryGetValue(s.Key, out var first) && s.Value >= first - rules.WinsWithinStages)
                .Select(s => s.Key)
                .ToList();
            if (near.Count >= rules.WinsPresets)
            {
                found.Add(new Watch(
                    "everywhere", one.Build,
                    $"first of {one.From}, within {rules.WinsWithinStages} stage of the first in {near.Count}: {string.Join(", ", near)}"));
            }
        }

        var capped = champions.Count(c => c.Stage >= maxStage);
        if (capped > 0)
        {
            found.Add(new Watch("ceiling", $"stage {maxStage}", $"{capped} champions reach it and are ordered by clear time"));
        }

        return found;
    }
}
