using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Sim;

/// <summary>When a thing is worth a look (task 44). Shown in the report beside what they caught.</summary>
public sealed record WatchRules(
    int CommonSharePercent, int LineUsesPercent, int BehindStages, int WinsPresets, int WinsWithinStages,
    int FewChoices, int LoopCooldownMs, int LoopCooldownPercent, int LoopTimes, int RunawayStages)
{
    /// <summary>
    /// Common: used by at least 80% of the lines, a line using a thing when half of its champions do. Behind:
    /// a line's mean best stage this far under the best line's. Everywhere: one build within a stage of the
    /// first in this many enemy groups. A slot with two items or fewer to choose from is never called common.
    /// Loop: a skill of a cooldown this long cast again before this share of it, this many times in a row.
    /// Runaway: the first of an enemy group this many stages over the second.
    /// </summary>
    public static WatchRules Default { get; } = new(80, 50, 8, 3, 1, 2, 12_000, 25, 3, 8);
}

/// <summary>A skill that came round far sooner than its cooldown, several times running.</summary>
public sealed record Loop(string Skill, string Build, string Preset, int Times, int CooldownMs, int GapMs);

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

    /// <summary>
    /// The skills of the character (unit 1) that looped in one fight: the longest run of casts each within the
    /// rules' share of the cooldown after the one before. GapMs is the mean wait of that run.
    /// </summary>
    public static IEnumerable<Loop> Loops(
        WatchRules rules, UnitSpec character, IReadOnlyList<BattleEvent> events, string build, string preset)
    {
        foreach (var skill in character.Skills)
        {
            var cooldown = skill.Def.CooldownAt(skill.Level);
            if (cooldown < rules.LoopCooldownMs)
            {
                continue;
            }

            var casts = events.OfType<CastEvent>()
                .Where(c => c.UnitId == 1 && c.SkillId == skill.Def.Id)
                .Select(c => c.T)
                .ToList();
            var run = new List<int>();
            var longest = new List<int>();
            for (var i = 1; i < casts.Count; i++)
            {
                var gap = casts[i] - casts[i - 1];
                if (gap * 100L >= (long)cooldown * rules.LoopCooldownPercent)
                {
                    run.Clear();
                    continue;
                }

                run.Add(gap);
                if (run.Count > longest.Count)
                {
                    longest = run.ToList();
                }
            }

            if (longest.Count >= rules.LoopTimes)
            {
                yield return new Loop(
                    skill.Def.Id, build, preset, longest.Count, cooldown, longest.Sum() / longest.Count);
            }
        }
    }

    private static SortedDictionary<string, object> Values(params (string Name, object Value)[] values) =>
        new(values.ToDictionary(v => v.Name, v => v.Value), StringComparer.Ordinal);

    public static IReadOnlyList<Watch> Find(
        GameData data, WatchRules rules, IReadOnlyList<Use> uses, IReadOnlyList<Champion> champions,
        IReadOnlyList<CrossScore> cross, int maxStage, IReadOnlyList<Loop>? loops = null)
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
                found.Add(new Watch("common", $"{thing.Key.Kind}:{thing.Key.Id}", $"used by {thing.Count()} of {lines} lines")
                {
                    Values = Values(("lines", thing.Count()), ("ofLines", lines)),
                });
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
            .Select(m => new Watch("behind", m.Line, $"mean best stage {m.Mean}, {means[0].Line} has {means[0].Mean}")
            {
                Values = Values(("stage", m.Mean), ("best", means[0].Mean), ("bestLine", means[0].Line)),
            }));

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
                    $"first of {one.From}, within {rules.WinsWithinStages} stage of the first in {near.Count}: {string.Join(", ", near)}")
                {
                    Values = Values(("first", one.From), ("groups", near)),
                });
            }
        }

        // Loop: each skill of a build once, against the group where it went on longest.
        foreach (var loop in (loops ?? Array.Empty<Loop>())
            .GroupBy(l => (l.Build, l.Skill))
            .Select(g => g.OrderByDescending(l => l.Times).ThenBy(l => l.Preset, StringComparer.Ordinal).First())
            .OrderBy(l => l.Skill, StringComparer.Ordinal)
            .ThenBy(l => l.Build, StringComparer.Ordinal))
        {
            found.Add(new Watch(
                "loop", $"{Skill}:{loop.Skill}",
                $"{loop.Build} against {loop.Preset}: cast again {loop.Times} times running after {loop.GapMs} ms, "
                + $"cooldown {loop.CooldownMs} ms")
            {
                Values = Values(
                    ("skill", loop.Skill), ("build", loop.Build), ("preset", loop.Preset), ("times", loop.Times),
                    ("cooldownMs", loop.CooldownMs), ("gapMs", loop.GapMs)),
            });
        }

        // Runaway: the first of a group far ahead of the second.
        foreach (var group in champions.GroupBy(c => c.Preset))
        {
            var two = Score.Rank(group, c => new Score(c.Stage, c.ClearMs), c => c.Build).Take(2).ToList();
            if (two.Count == 2 && two[0].Stage - two[1].Stage >= rules.RunawayStages)
            {
                var ahead = two[0].Stage - two[1].Stage;
                found.Add(new Watch("runaway", two[0].Line, $"first of {group.Key} is {ahead} stages over the second")
                {
                    Values = Values(("line", two[0].Line), ("preset", group.Key), ("ahead", ahead)),
                });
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
