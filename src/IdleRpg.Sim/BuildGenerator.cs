using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Sim;

/// <summary>
/// How a random build fills its capacity: random skills at random ranks, many cheap ones, or the
/// dearest at the highest ranks.
/// </summary>
public enum LoadoutStyle
{
    Mixed,
    Wide,
    Tall,
}

/// <summary>
/// A build planned before its points are spent: a few late damage skills, or many early ones.
/// </summary>
public enum PlannedStyle
{
    Heavy,
    Light,
}

/// <summary>Random builds the rules allow. The same generator state gives the same build.</summary>
public sealed partial class BuildGenerator
{
    private const int MaxAttemptChunk = 12;
    private const int MinAttemptChunk = 3;
    private const int HeavyTargets = 3;
    private const int LightTargets = 8;
    private const int LightUnlockMax = 3;
    private const int RequirementLevel = 5;

    private readonly GameData _data;
    private readonly Progression _progression;
    private readonly BuildValidator _validator;

    public BuildGenerator(GameData data, bool lowerTiersFirst = true)
    {
        _data = data;
        _progression = new Progression(data.Skills, data.Combat.Progression, data.ClassTiers)
        {
            LowerTiersFirst = lowerTiersFirst,
        };
        _validator = new BuildValidator(
            data.Skills, data.ClassTiers, data.Combat, data.Companions, data.Stats, data.Weapons,
            lowerTiersFirst: lowerTiersFirst);
    }

    public IReadOnlyList<ClassId> Classes => _data.ClassStats.Order;

    /// <summary>A class history with these many levels of each class, in random order.</summary>
    public static IReadOnlyList<ClassId> History(Pcg32 rng, params (ClassId Class, int Levels)[] parts) =>
        Shuffle(rng, parts.SelectMany(p => Enumerable.Repeat(p.Class, p.Levels)).ToList());

    /// <summary>Two classes, one time in four three, each with at least one level.</summary>
    public IReadOnlyList<ClassId> MixedHistory(Pcg32 rng, int total)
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
        IReadOnlyDictionary<ClassId, IReadOnlyList<string>>? subclasses = null, string? weapon = null)
    {
        var build = new CharacterBuild(name, history, Array.Empty<SkillLevel>(), Array.Empty<LoadoutEntry>())
        {
            Weapon = weapon,
            SpentPoints = Array.Empty<SpentPoint>(),
            CharacterLevel = CharacterLevelFor(history.Count),
        };
        build = build with { MagicalSecrets = Secrets(rng, build, focus) };
        build = Spend(rng, build, focus);
        build = build with
        {
            AwakeChoices = Awakes(rng, build),
            Element = Element(rng, build),
            Subclasses = subclasses ?? Subclasses(rng, build),
            Loadout = Loadout(rng, build, focus, LoadoutStyle.Mixed),
        };
        return Finished(build);
    }

    /// <summary>
    /// A build of one class that picks its target skills first and spends toward them: the targets to
    /// their caps one at a time, then what they require to 5, then the passives, then the rest of what
    /// they require, then anything.
    /// </summary>
    public CharacterBuild Planned(Pcg32 rng, string name, ClassId classId, int level, PlannedStyle style)
    {
        var build = new CharacterBuild(
            name, Enumerable.Repeat(classId, level).ToList(), Array.Empty<SkillLevel>(), Array.Empty<LoadoutEntry>())
        {
            SpentPoints = Array.Empty<SpentPoint>(),
            CharacterLevel = CharacterLevelFor(level),
        };
        build = build with { MagicalSecrets = Secrets(rng, build, null) };
        var targets = Targets(rng, build, classId, style);
        foreach (var id in targets)
        {
            build = Raise(build, classId, id, int.MaxValue);
        }

        var required = Required(classId, targets);
        foreach (var id in required)
        {
            build = Raise(build, classId, id, RequirementLevel);
        }

        var passives = _data.Skills
            .Where(s => s.Kind == SkillKind.Passive && s.OffHand is null && s.Classes.Any(c => c.Class == classId && c.UnlockLevel <= level))
            .Select(s => s.Id)
            .ToList();
        foreach (var id in Shuffle(rng, passives))
        {
            build = Raise(build, classId, id, int.MaxValue);
        }

        foreach (var id in required)
        {
            build = Raise(build, classId, id, int.MaxValue);
        }

        build = Spend(rng, build, null);
        build = build with
        {
            AwakeChoices = Awakes(rng, build),
            Element = Element(rng, build),
            Subclasses = Subclasses(rng, build),
        };
        return Finished(build with { Loadout = PlannedLoadout(build, targets) });
    }

    private CharacterBuild Finished(CharacterBuild build)
    {
        build = build with { StartCell = StartCell(build.ClassLevels[0]) };
        var errors = _validator.Validate(build);
        return errors.Count == 0
            ? build
            : throw new InvalidOperationException(
                $"Generated an illegal build {build.Name}: {string.Join("; ", errors.Select(e => e.Message))}");
    }

    private IReadOnlyList<string> Targets(Pcg32 rng, CharacterBuild build, ClassId classId, PlannedStyle style)
    {
        var level = build.ClassLevels.Count;
        var lateUnlock = level >= 6 ? 6 : 4;
        var actives = _data.Skills
            .Where(s => s.Kind == SkillKind.Active
                && s.Classes.Any(c => c.Class == classId && c.UnlockLevel <= level
                    && (style == PlannedStyle.Heavy ? c.UnlockLevel >= lateUnlock : c.UnlockLevel <= LightUnlockMax)))
            .ToList();
        var picked = style == PlannedStyle.Heavy
            ? Shuffle(rng, actives.Where(IsDamage).ToList()).Take(HeavyTargets)
            : Shuffle(rng, actives).OrderBy(s => IsDamage(s) ? 0 : 1).Take(LightTargets);
        return picked.Select(s => s.Id).ToList();
    }

    private static bool IsDamage(SkillDef skill) => skill.Category is
        SkillCategory.SingleDamage or SkillCategory.AoeDamage or SkillCategory.Finisher;

    // Every skill the targets require, however far down, nearest first.
    private IReadOnlyList<string> Required(ClassId classId, IReadOnlyList<string> targets)
    {
        var found = new List<string>();
        var queue = new Queue<string>(targets);
        while (queue.Count > 0)
        {
            foreach (var tree in Def(queue.Dequeue()).Classes.Where(c => c.Class == classId))
            {
                foreach (var id in tree.Requires.Select(r => Provider(classId, r)).OfType<string>())
                {
                    if (!found.Contains(id))
                    {
                        found.Add(id);
                        queue.Enqueue(id);
                    }
                }
            }
        }

        return found;
    }

    // The skill that answers a requirement; any skill of a level answers with the first by id.
    private string? Provider(ClassId classId, SkillRequirement requirement) =>
        requirement.SkillId ?? _data.Skills
            .Where(s => s.Classes.Any(c => c.Class == classId && c.UnlockLevel == requirement.AnyOfUnlockLevel))
            .Select(s => s.Id)
            .OrderBy(id => id, StringComparer.Ordinal)
            .FirstOrDefault();

    // Buys the skill up to the goal or its cap, buying what it requires first.
    private CharacterBuild Raise(CharacterBuild build, ClassId classId, string id, int goal)
    {
        var skill = Def(id);
        var wanted = Math.Min(goal, _progression.Cap(build, skill));
        while (build.LevelOf(id) < wanted)
        {
            build = PayBelow(build, classId, skill);
            var open = _progression.LearnableNow(build).FirstOrDefault(o => o.SkillId == id);
            if (open is not null)
            {
                var free = _progression.PointsFor(build, open.From)
                    - build.SpentPoints!.Where(p => p.From == open.From).Sum(p => p.Points);
                var points = Math.Min(free, wanted - build.LevelOf(id));
                build = build with
                {
                    SpentPoints = build.SpentPoints!.Append(new SpentPoint(id, open.From, points)).ToList(),
                };
                continue;
            }

            var spent = build.SpentPoints!.Count;
            foreach (var requirement in skill.Classes.Where(c => c.Class == classId).SelectMany(c => c.Requires))
            {
                if (Provider(classId, requirement) is { } need)
                {
                    build = Raise(build, classId, need, requirement.Level);
                }
            }

            if (build.SpentPoints!.Count == spent)
            {
                break;
            }
        }

        return build;
    }

    // Puts points into lower tiers until the class may have them in this skill's tier: passives first,
    // then the lowest tier, by id. Nothing here is drawn at random, so later picks are not shifted.
    private CharacterBuild PayBelow(CharacterBuild build, ClassId classId, SkillDef skill)
    {
        var tier = _progression.SkillTier(skill, classId);
        int shortfall;
        while ((shortfall = _progression.LowerTierShortfall(build, skill, classId)) > 0)
        {
            var open = _progression.LearnableNow(build)
                .Where(o => o.From == classId && Def(o.SkillId).OffHand is null
                    && _progression.SkillTier(Def(o.SkillId), classId) < tier)
                .OrderBy(o => Def(o.SkillId).Kind == SkillKind.Passive ? 0 : 1)
                .ThenBy(o => _progression.SkillTier(Def(o.SkillId), classId))
                .ThenBy(o => o.SkillId, StringComparer.Ordinal)
                .FirstOrDefault();
            if (open is null)
            {
                break;
            }

            var free = _progression.PointsFor(build, classId)
                - build.SpentPoints!.Where(p => p.From == classId).Sum(p => p.Points);
            var room = _progression.Cap(build, Def(open.SkillId)) - build.LevelOf(open.SkillId);
            var points = Math.Min(Math.Min(free, room), shortfall);
            build = build with
            {
                SpentPoints = build.SpentPoints!.Append(new SpentPoint(open.SkillId, classId, points)).ToList(),
            };
        }

        return build;
    }

    // The targets in order at the highest rank that fits, then whatever else has the most points.
    private IReadOnlyList<LoadoutEntry> PlannedLoadout(CharacterBuild build, IReadOnlyList<string> targets)
    {
        var levels = _data.Combat.Progression.AwakeLevels;
        var use = CapacityRules.Use(_data.Capacity, _data.Skills, levels, build);
        var left = use.Pool - use.Used;
        var learned = build.LearnedSkillIds()
            .Where(id => Def(id).Kind == SkillKind.Active)
            .ToList();
        var chosen = new List<LoadoutEntry>();
        foreach (var id in targets.Where(learned.Contains).Concat(learned
            .Where(id => !targets.Contains(id))
            .OrderByDescending(build.LevelOf)
            .ThenBy(id => id, StringComparer.Ordinal)))
        {
            if (chosen.Count == _data.Combat.MaxActiveSlots)
            {
                break;
            }

            for (var rank = Awakening.UnlockedRank(build.LevelOf(id), levels); rank >= 0; rank--)
            {
                var cost = CapacityRules.Line(_data.Capacity, _data.Skills, build, Def(id), rank).Cost;
                if (cost <= left)
                {
                    chosen.Add(new LoadoutEntry(id) { Rank = rank });
                    left -= cost;
                    break;
                }
            }
        }

        return chosen;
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

    /// <summary>
    /// The same build with its skills equipped again for the capacity it has now. The same generator
    /// state picks in the same order, so only the room differs.
    /// </summary>
    public CharacterBuild Reequip(Pcg32 rng, CharacterBuild build)
    {
        // Unequipped first, or what it carries now would count against the room.
        var bare = build with { Loadout = Array.Empty<LoadoutEntry>() };
        return Finished(bare with { Loadout = Loadout(rng, bare, null, LoadoutStyle.Mixed) });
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
                var fitted = changed.LearnedSkillIds()
                    .Where(id => id != skillId && !equipped.Contains(id) && Def(id).Kind == SkillKind.Active)
                    .OrderByDescending(id => changed.LevelOf(id))
                    .ThenBy(id => id, StringComparer.Ordinal)
                    .SelectMany(id => Enumerable
                        .Range(0, Awakening.UnlockedRank(changed.LevelOf(id), _data.Combat.Progression.AwakeLevels) + 1)
                        .Reverse()
                        .Select(rank => changed with
                        {
                            Loadout = build.Loadout
                                .Select(l => l.SkillId == skillId ? new LoadoutEntry(id) { Rank = rank } : l)
                                .ToList(),
                        }))
                    .FirstOrDefault(candidate => _validator.Validate(candidate).Count == 0);
                if (fitted is null)
                {
                    return null;
                }

                changed = fitted;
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
            var open = _progression.LearnableNow(build)
                // Random builds never hold two weapons.
                .Where(o => o.SkillId != never && Def(o.SkillId).OffHand is null)
                .ToList();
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

    private string? Element(Pcg32 rng, CharacterBuild build)
    {
        if (!build.LearnedSkillIds()
            .Any(id => Def(id).Effects.Any(e => e is ModifierEffect { Choice: "element" })))
        {
            return null;
        }

        var elements = new[] { "fire", "cold", "lightning", "force" };
        return elements[rng.NextInt(0, elements.Length - 1)];
    }

    private IReadOnlyDictionary<ClassId, IReadOnlyList<string>> Subclasses(Pcg32 rng, CharacterBuild build)
    {
        var picked = new Dictionary<ClassId, IReadOnlyList<string>>();
        foreach (var classId in Classes.Where(build.ClassLevels.Contains))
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

    /// <summary>The same points and picks, with only the loadout refilled in another style.</summary>
    public CharacterBuild WithStyle(Pcg32 rng, CharacterBuild build, LoadoutStyle style)
    {
        var empty = build with { Loadout = Array.Empty<LoadoutEntry>() };
        return empty with { Loadout = Loadout(rng, empty, null, style) };
    }

    /// <summary>The character level that goes with this many class levels, as the sim takes it.</summary>
    public static int CharacterLevelFor(int classLevels)
    {
        (int Classes, int Character)[] points = { (1, 10), (3, 26), (5, 41), (10, 80) };
        for (var i = 1; i < points.Length; i++)
        {
            var (low, high) = (points[i - 1], points[i]);
            if (classLevels <= high.Classes)
            {
                return low.Character
                    + ((classLevels - low.Classes) * (high.Character - low.Character) / (high.Classes - low.Classes));
            }
        }

        return points[points.Length - 1].Character;
    }

    // Takes learned actives until nothing more fits, then puts them in a random order of priority.
    private IReadOnlyList<LoadoutEntry> Loadout(
        Pcg32 rng, CharacterBuild build, IReadOnlyList<SkillCategory>? focus, LoadoutStyle style)
    {
        var levels = _data.Combat.Progression.AwakeLevels;
        var use = CapacityRules.Use(_data.Capacity, _data.Skills, levels, build);
        var left = use.Pool - use.Used;
        int Cost(string id, int rank) =>
            CapacityRules.Line(_data.Capacity, _data.Skills, build, Def(id), rank).Cost;
        int Unlocked(string id) => Awakening.UnlockedRank(build.LevelOf(id), levels);

        // Mostly the skills with the most points in them.
        var active = build.LearnedSkillIds()
            .Where(id => Def(id).Kind == SkillKind.Active)
            .Select(id => (Id: id, Weight: build.LevelOf(id) + rng.NextInt(0, 10)))
            .ToList()
            .OrderBy(a => Wanted(Def(a.Id), focus) ? 0 : 1)
            .ThenBy(a => style switch
            {
                LoadoutStyle.Wide => Cost(a.Id, 0),
                LoadoutStyle.Tall => -Cost(a.Id, Unlocked(a.Id)),
                _ => 0,
            })
            .ThenByDescending(a => a.Weight)
            .ThenBy(a => a.Id, StringComparer.Ordinal)
            .Select(a => a.Id)
            .ToList();

        var chosen = new List<(string Id, int Rank)>();
        foreach (var id in active)
        {
            if (chosen.Count == _data.Combat.MaxActiveSlots)
            {
                break;
            }

            var rank = style switch
            {
                LoadoutStyle.Wide => 0,
                LoadoutStyle.Tall => Unlocked(id),
                _ => rng.NextInt(0, Unlocked(id)),
            };
            while (rank >= 0 && Cost(id, rank) > left)
            {
                rank--;
            }

            if (rank >= 0)
            {
                chosen.Add((id, rank));
                left -= Cost(id, rank);
            }
        }

        // A wide loadout puts what is still free into ranks.
        for (var i = 0; style == LoadoutStyle.Wide && i < chosen.Count; i++)
        {
            var (id, rank) = chosen[i];
            while (rank < Unlocked(id) && Cost(id, rank + 1) - Cost(id, rank) <= left)
            {
                left -= Cost(id, rank + 1) - Cost(id, rank);
                rank++;
            }

            chosen[i] = (id, rank);
        }

        return Shuffle(rng, chosen.Select(c => new LoadoutEntry(c.Id) { Rank = c.Rank }).ToList());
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
