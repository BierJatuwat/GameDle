using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Sim;

/// <summary>Random builds the rules allow. The same generator state gives the same build.</summary>
public sealed class BuildGenerator
{
    private const int MaxAttemptChunk = 12;
    private const int MinAttemptChunk = 3;

    private readonly GameData _data;
    private readonly Progression _progression;
    private readonly BuildValidator _validator;

    public BuildGenerator(GameData data)
    {
        _data = data;
        _progression = new Progression(data.Skills, data.Combat.Progression, data.ClassTiers);
        _validator = new BuildValidator(data.Skills, data.ClassTiers, data.Combat, data.Companions, data.Stats);
    }

    public static IReadOnlyList<ClassId> Classes { get; } = Enum.GetValues<ClassId>();

    /// <summary>A class history with these many levels of each class, in random order.</summary>
    public static IReadOnlyList<ClassId> History(Pcg32 rng, params (ClassId Class, int Levels)[] parts) =>
        Shuffle(rng, parts.SelectMany(p => Enumerable.Repeat(p.Class, p.Levels)).ToList());

    /// <summary>Two classes, one time in four three, each with at least one level.</summary>
    public static IReadOnlyList<ClassId> MixedHistory(Pcg32 rng, int total)
    {
        var count = total >= 3 && rng.NextInt(0, 3) == 0 ? 3 : 2;
        var picked = Shuffle(rng, Classes.ToList()).Take(count).ToList();
        var levels = picked.Select(_ => 1).ToArray();
        for (var i = count; i < total; i++)
        {
            levels[rng.NextInt(0, count - 1)]++;
        }

        return History(rng, picked.Select((c, i) => (c, levels[i])).ToArray());
    }

    /// <summary>
    /// Spends every point it can. With a focus, skills of those categories are bought first and
    /// equipped first. Subclasses null picks them at random.
    /// </summary>
    public CharacterBuild Build(
        Pcg32 rng, string name, IReadOnlyList<ClassId> history, IReadOnlyList<SkillCategory>? focus = null,
        IReadOnlyDictionary<ClassId, IReadOnlyList<string>>? subclasses = null)
    {
        var build = new CharacterBuild(name, history, Array.Empty<SkillLevel>(), Array.Empty<LoadoutEntry>())
        {
            SpentPoints = Array.Empty<SpentPoint>(),
        };
        build = build with { MagicalSecrets = Secrets(rng, build, focus) };
        build = Spend(rng, build, focus);
        build = build with
        {
            AwakeChoices = Awakes(rng, build),
            Element = Element(rng, build),
            Subclasses = subclasses ?? Subclasses(rng, build),
            Loadout = Loadout(rng, build, focus),
        };
        build = build with { StartCell = StartCell(history[0]) };

        var errors = _validator.Validate(build);
        return errors.Count == 0
            ? build
            : throw new InvalidOperationException(
                $"Generated an illegal build {name}: {string.Join("; ", errors.Select(e => e.Message))}");
    }

    /// <summary>
    /// The build at this character level with every point it can pay for spread evenly over these
    /// stats, cheapest first.
    /// </summary>
    public CharacterBuild WithStats(CharacterBuild build, int characterLevel, IReadOnlyList<StatId> focus)
    {
        var rules = _data.Stats;
        var stats = StatAllocation.None;
        var left = StatRules.Budget(rules, characterLevel);
        while (true)
        {
            var open = focus
                .Where(id => StatRules.NextCost(rules, stats.Of(id)) is { } cost && cost <= left)
                .OrderBy(stats.Of)
                .ToList();
            if (open.Count == 0)
            {
                return build with { CharacterLevel = characterLevel, Stats = stats };
            }

            left -= StatRules.NextCost(rules, stats.Of(open[0]))!.Value;
            stats = stats.With(open[0], stats.Of(open[0]) + 1);
        }
    }

    /// <summary>A build focused on one to three stats picked at random.</summary>
    public CharacterBuild WithRandomStats(Pcg32 rng, CharacterBuild build, int characterLevel)
    {
        var count = rng.NextInt(1, 3);
        return WithStats(build, characterLevel, Shuffle(rng, Enum.GetValues<StatId>().ToList()).Take(count).ToList());
    }

    /// <summary>
    /// The same build with one skill traded away: its points go to other skills, and an equipped one
    /// gives its slot to the best unused active. Points that other skills require stay, unequipped.
    /// Null when nothing can take its place.
    /// </summary>
    public CharacterBuild? Swap(Pcg32 rng, CharacterBuild build, string skillId)
    {
        var level = build.LevelOf(skillId);
        for (var keep = 0; keep < level; keep++)
        {
            var trimmed = Trim(build, skillId, keep);
            if (_validator.Validate(trimmed).Any(e => e.Code != BuildErrorCodes.AwakeChoiceMissing))
            {
                continue;
            }

            var changed = Spend(rng, trimmed, null, skillId);
            var changedAwakes = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var pair in Awakes(rng, changed))
            {
                changedAwakes[pair.Key] = changed.AwakeChoices is { } old && old.TryGetValue(pair.Key, out var had)
                    ? had
                    : pair.Value;
            }

            changed = changed with { AwakeChoices = changedAwakes, Element = changed.Element ?? Element(rng, changed) };
            if (Def(skillId).Kind == SkillKind.Active && build.Loadout.Any(l => l.SkillId == skillId))
            {
                var equipped = changed.Loadout.Select(l => l.SkillId).ToHashSet(StringComparer.Ordinal);
                var replacement = changed.LearnedSkillIds()
                    .Where(id => id != skillId && !equipped.Contains(id) && Def(id).Kind == SkillKind.Active)
                    .OrderByDescending(id => changed.LevelOf(id))
                    .ThenBy(id => id, StringComparer.Ordinal)
                    .FirstOrDefault();
                if (replacement is null)
                {
                    return null;
                }

                changed = changed with
                {
                    Loadout = build.Loadout
                        .Select(l => l.SkillId == skillId ? new LoadoutEntry(replacement) : l)
                        .ToList(),
                };
            }

            return _validator.Validate(changed).Count == 0 ? changed : null;
        }

        return null;
    }

    // Takes the skill's points down to "keep" and everything about it out of the loadout.
    private static CharacterBuild Trim(CharacterBuild build, string skillId, int keep)
    {
        var spent = new List<SpentPoint>();
        var left = keep;
        foreach (var point in build.SpentPoints!)
        {
            if (point.SkillId != skillId)
            {
                spent.Add(point);
            }
            else if (left > 0)
            {
                var kept = Math.Min(left, point.Points);
                spent.Add(point with { Points = kept });
                left -= kept;
            }
        }

        var awakes = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var pair in build.AwakeChoices ?? new Dictionary<string, int>())
        {
            if (pair.Key != skillId)
            {
                awakes[pair.Key] = pair.Value;
            }
        }

        return build with
        {
            SpentPoints = spent,
            AwakeChoices = awakes,
            Loadout = build.Loadout.Where(l => l.SkillId != skillId).ToList(),
        };
    }

    private HexCell StartCell(ClassId first) =>
        HexCell.FromOffset(3, _data.ClassStats.Classes[first].DefaultBehavior switch
        {
            Behavior.KeepDistance => 0,
            Behavior.GuardBack => 1,
            _ => _data.Combat.Board.PlayerRows - 1,
        });

    private SkillDef Def(string id) => _data.Skills.First(s => s.Id == id);

    private static bool Wanted(SkillDef skill, IReadOnlyList<SkillCategory>? focus) =>
        focus is not null && skill.Category is { } category && focus.Contains(category);

    private IReadOnlyList<string> Secrets(Pcg32 rng, CharacterBuild build, IReadOnlyList<SkillCategory>? focus)
    {
        var slots = _progression.SecretSlots(build);
        return slots == 0
            ? Array.Empty<string>()
            : Shuffle(rng, _data.Skills.Where(s => _progression.CanBeSecret(build, s)).ToList())
                .OrderBy(s => Wanted(s, focus) ? 0 : 1)
                .Take(slots)
                .Select(s => s.Id)
                .ToList();
    }

    private CharacterBuild Spend(
        Pcg32 rng, CharacterBuild build, IReadOnlyList<SkillCategory>? focus, string? never = null)
    {
        var spent = build.SpentPoints!.ToList();
        while (true)
        {
            var open = _progression.LearnableNow(build).Where(o => o.SkillId != never).ToList();
            if (open.Count == 0)
            {
                return build;
            }

            var wanted = open.Where(o => Wanted(Def(o.SkillId), focus)).ToList();
            var pool = wanted.Count > 0 ? wanted : open;
            var pick = pool[rng.NextInt(0, pool.Count - 1)];
            var free = _progression.PointsFor(build, pick.From)
                - spent.Where(p => p.From == pick.From).Sum(p => p.Points);
            var room = _progression.Cap(build, Def(pick.SkillId)) - build.LevelOf(pick.SkillId);
            var points = Math.Min(Math.Min(free, room), rng.NextInt(MinAttemptChunk, MaxAttemptChunk));
            spent.Add(new SpentPoint(pick.SkillId, pick.From, points));
            build = build with { SpentPoints = spent.ToList() };
        }
    }

    private IReadOnlyDictionary<string, int> Awakes(Pcg32 rng, CharacterBuild build)
    {
        var chosen = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var id in build.LearnedSkillIds())
        {
            var awake = Def(id).Awakes.FirstOrDefault(a => a.Choices.Count > 0);
            if (awake is not null && build.LevelOf(id) >= _data.Combat.Progression.AwakeLevels[awake.Tier - 1])
            {
                chosen[id] = rng.NextInt(0, awake.Choices.Count - 1);
            }
        }

        return chosen;
    }

    private SkillTag? Element(Pcg32 rng, CharacterBuild build)
    {
        if (!build.LearnedSkillIds()
            .Any(id => Def(id).Effects.Any(e => e is ModifierEffect { Choice: "element" })))
        {
            return null;
        }

        var elements = new[] { SkillTag.Fire, SkillTag.Cold, SkillTag.Lightning, SkillTag.Force };
        return elements[rng.NextInt(0, elements.Length - 1)];
    }

    private IReadOnlyDictionary<ClassId, IReadOnlyList<string>> Subclasses(Pcg32 rng, CharacterBuild build)
    {
        var picked = new Dictionary<ClassId, IReadOnlyList<string>>();
        foreach (var classId in build.ClassLevels.Distinct().OrderBy(c => c))
        {
            var tier = _progression.Tier(build, classId);
            var slots = _data.Combat.Progression.SubclassTiers.Count(t => tier >= t);
            var options = _data.ClassTiers.Gauges.Where(g => g.Class == classId)
                .SelectMany(g => g.Uses.Where(u => !u.IsBase && u.MinTier <= tier).Select(u => u.Id))
                .ToList();
            if (slots > 0 && options.Count > 0)
            {
                picked[classId] = Shuffle(rng, options).Take(slots).ToList();
            }
        }

        return picked;
    }

    // Mostly the skills with the most points in them, in a random order of priority.
    private IReadOnlyList<LoadoutEntry> Loadout(Pcg32 rng, CharacterBuild build, IReadOnlyList<SkillCategory>? focus)
    {
        var active = build.LearnedSkillIds()
            .Where(id => Def(id).Kind == SkillKind.Active)
            .Select(id => (Id: id, Weight: build.LevelOf(id) + rng.NextInt(0, 10)))
            .ToList();
        var chosen = active
            .OrderBy(a => Wanted(Def(a.Id), focus) ? 0 : 1)
            .ThenByDescending(a => a.Weight)
            .ThenBy(a => a.Id, StringComparer.Ordinal)
            .Take(_data.Combat.MaxActiveSlots)
            .Select(a => new LoadoutEntry(a.Id))
            .ToList();
        return Shuffle(rng, chosen);
    }

    private static List<T> Shuffle<T>(Pcg32 rng, List<T> list)
    {
        for (var i = list.Count - 1; i > 0; i--)
        {
            var j = rng.NextInt(0, i);
            (list[i], list[j]) = (list[j], list[i]);
        }

        return list;
    }
}
