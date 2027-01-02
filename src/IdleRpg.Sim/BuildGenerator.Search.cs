using System.Security.Cryptography;
using System.Text;
using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Sim;

/// <summary>
/// Starting builds for a search and the ways to change one a step at a time (task 44). Every method that
/// returns null found no legal build that way. Builds come out the same as after being saved and read, so
/// that a search resumed from a file goes on exactly as one that never stopped.
/// </summary>
public sealed partial class BuildGenerator
{
    /// <summary>A random class history whose line is this one.</summary>
    public IReadOnlyList<ClassId> LineHistory(Pcg32 rng, string line, LoadoutStyle split = LoadoutStyle.Mixed)
    {
        var parts = BuildLines.Parts(line);
        var levels = Split(rng, TopClassLevel, parts.Count, split);
        return History(rng, parts.Select((c, i) => (c, levels[i])).ToArray());
    }

    // Levels for this many classes, adding up to the total, each at least one. Mixed takes any such split with
    // the same chance; tall gives all but one class a single level; wide shares them as evenly as they go.
    private static int[] Split(Pcg32 rng, int total, int count, LoadoutStyle split)
    {
        if (count > total)
        {
            throw new ArgumentException($"{count} classes cannot share {total} class levels.");
        }

        var levels = new int[count];
        if (split == LoadoutStyle.Tall)
        {
            Array.Fill(levels, 1);
            levels[rng.NextInt(0, count - 1)] += total - count;
        }
        else if (split == LoadoutStyle.Wide)
        {
            Array.Fill(levels, total / count);
            foreach (var i in Shuffle(rng, Enumerable.Range(0, count).ToList()).Take(total % count))
            {
                levels[i]++;
            }
        }
        else
        {
            var cuts = Shuffle(rng, Enumerable.Range(1, total - 1).ToList()).Take(count - 1).Order().ToList();
            cuts.Add(total);
            for (var i = 0; i < count; i++)
            {
                levels[i] = cuts[i] - (i == 0 ? 0 : cuts[i - 1]);
            }
        }

        return levels;
    }

    /// <summary>A random build of a line, with the required items when they fit and skills taken in a style.</summary>
    public CharacterBuild? Seeded(
        Pcg32 rng, string line, CompanionChoice? companion, IReadOnlyList<string> required,
        LoadoutStyle style = LoadoutStyle.Mixed)
    {
        var build = Assemble(rng, "s", LineHistory(rng, line, style), required) with { Companion = companion };
        return required.All(id => build.Equipment.Values.Any(p => p.DefId == id))
            ? Settle(rng, build, null, style)
            : null;
    }

    /// <summary>Whether every required item is worn.</summary>
    public static bool Wears(CharacterBuild build, IReadOnlyList<string> required) =>
        required.All(id => build.Equipment.Values.Any(p => p.DefId == id));

    /// <summary>
    /// Equips the build again, keeping what it equipped before where that still fits, and checks it at the
    /// worst and best item values.
    /// </summary>
    public CharacterBuild? Settle(
        Pcg32 rng, CharacterBuild build, IReadOnlyList<LoadoutEntry>? keep, LoadoutStyle style = LoadoutStyle.Mixed)
    {
        build = build with { Loadout = Array.Empty<LoadoutEntry>() };
        var worst = ItemRolls.With(_data.Items, build, RollMode.Low);
        build = build with { Loadout = WholeLoadout(rng, worst, keep, style) };
        build = build with { StartCell = StartCell(build) };
        var legal = Problems(build).Count == 0
            && Problems(ItemRolls.With(_data.Items, build, RollMode.Low)).Count == 0
            && Problems(ItemRolls.With(_data.Items, build, RollMode.High)).Count == 0;
        return legal ? Named(build, "b" + Key(build)) : null;
    }

    /// <summary>What a build is, leaving its name out: two with the same key are the same build.</summary>
    public static string Key(CharacterBuild build) => Convert.ToHexString(
        SHA256.HashData(Encoding.UTF8.GetBytes(BuildJson.Write(Named(build, "x"))))).ToLowerInvariant()[..16];

    /// <summary>The same build under another name, as read back from its own file.</summary>
    public static CharacterBuild Named(CharacterBuild build, string name)
    {
        var worn = new Dictionary<string, ItemInstance>(StringComparer.Ordinal);
        foreach (var (key, piece) in build.Equipment.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            worn[key] = piece with { Uid = $"{name}-{key.Replace(':', '-')}" };
        }

        var awakes = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (key, choice) in build.AwakeChoices.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            awakes[key] = choice;
        }

        return BuildJson.Read(BuildJson.Write(build with { Name = name, Equipment = worn, AwakeChoices = awakes }));
    }

    // ---- One change at a time ----

    /// <summary>One skill loses all its points, which go to other skills.</summary>
    public CharacterBuild? DropSkill(Pcg32 rng, CharacterBuild build)
    {
        var owned = build.LearnedSkillIds().ToList();
        if (owned.Count == 0)
        {
            return null;
        }

        var dropped = owned[rng.NextInt(0, owned.Count - 1)];
        return Respend(rng, build, build.ClassLevels, null, dropped, build.MagicalSecrets);
    }

    /// <summary>One skill the build could have is raised as far as it goes, before the others.</summary>
    public CharacterBuild? RaiseSkill(Pcg32 rng, CharacterBuild build)
    {
        var open = _data.Skills
            .Where(s => s.OffHand is null && _progression.Cap(build, s) > build.LevelOf(s.Id))
            .ToList();
        return open.Count == 0
            ? null
            : Respend(rng, build, build.ClassLevels, open[rng.NextInt(0, open.Count - 1)].Id, null, build.MagicalSecrets);
    }

    /// <summary>
    /// A few class levels move, or the order they were taken in changes. The line can change with them; the
    /// search keeps only lines it was asked for.
    /// </summary>
    public CharacterBuild? Relevel(Pcg32 rng, CharacterBuild build)
    {
        var history = build.ClassLevels.ToList();
        var move = rng.NextInt(1, 3);
        var from = history[rng.NextInt(0, history.Count - 1)];
        var allowed = Classes.Where(c => Allowed?.Contains(c.ToString()) != false).ToList();
        var own = allowed.Where(history.Contains).ToList();
        // Mostly between the classes it has already, now and then into another.
        var targets = own.Count > 1 && rng.NextInt(0, 3) > 0 ? own : allowed;
        var to = targets[rng.NextInt(0, targets.Count - 1)];
        for (var i = 0; i < move && from != to && history.Contains(from); i++)
        {
            history[history.IndexOf(from)] = to;
        }

        history = Shuffle(rng, history);
        return history.SequenceEqual(build.ClassLevels)
            ? null
            : Respend(rng, build, history, null, null, build.MagicalSecrets);
    }

    /// <summary>A Bard's secrets are drawn again.</summary>
    public CharacterBuild? Resecret(Pcg32 rng, CharacterBuild build) =>
        _progression.SecretSlots(build) == 0
            ? null
            : Respend(rng, build, build.ClassLevels, null, null, Secrets(rng, build, null));

    /// <summary>Another awake choice, element or set of subclasses.</summary>
    public CharacterBuild? Rechoose(Pcg32 rng, CharacterBuild build)
    {
        var chosen = build.AwakeChoices.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();
        switch (rng.NextInt(0, 2))
        {
            case 0 when chosen.Count > 0:
                var id = chosen[rng.NextInt(0, chosen.Count - 1)];
                var count = Def(id).Awakes.First(a => a.Choices.Count > 0).Choices.Count;
                var awakes = build.AwakeChoices.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
                awakes[id] = (awakes[id] + 1) % count;
                return Settle(rng, build with { AwakeChoices = awakes }, build.Loadout);
            case 1 when build.Element is not null:
                return Settle(rng, build with { Element = Element(rng, build) }, build.Loadout);
            default:
                return Settle(rng, build with { Subclasses = Subclasses(rng, build) }, build.Loadout);
        }
    }

    /// <summary>A change to what is equipped: one skill traded, a rank, or the order.</summary>
    public CharacterBuild? Reload(Pcg32 rng, CharacterBuild build)
    {
        var loadout = build.Loadout.ToList();
        if (loadout.Count == 0)
        {
            return null;
        }

        var at = rng.NextInt(0, loadout.Count - 1);
        switch (rng.NextInt(0, 2))
        {
            case 0:
                loadout.RemoveAt(at);
                break;
            case 1:
                var highest = Awakening.UnlockedRank(
                    build.LevelOf(loadout[at].SkillId), _data.Combat.Progression.AwakeLevels);
                loadout[at] = loadout[at] with { Rank = rng.NextInt(0, highest) };
                break;
            default:
                var other = rng.NextInt(0, loadout.Count - 1);
                (loadout[at], loadout[other]) = (loadout[other], loadout[at]);
                break;
        }

        return Settle(rng, build, loadout);
    }

    /// <summary>A step of stat moves from one stat to another, and what that frees is put back in.</summary>
    public CharacterBuild? Restat(Pcg32 rng, CharacterBuild build, int step)
    {
        var all = Enum.GetValues<StatId>();
        var needed = Needed(Worn(build).Values);
        var lower = all.Where(s => build.Stats.Of(s) > needed.Of(s)).ToList();
        if (lower.Count == 0)
        {
            return null;
        }

        var from = lower[rng.NextInt(0, lower.Count - 1)];
        var others = all.Where(s => s != from).ToList();
        var to = others[rng.NextInt(0, others.Count - 1)];
        var stats = build.Stats.With(from, Math.Max(needed.Of(from), build.Stats.Of(from) - step));
        // The one gaining goes first; what it cannot take goes to the rest, never back to the one lowered.
        var order = new[] { to }.Concat(Shuffle(rng, others.Where(s => s != to).ToList())).ToList();
        stats = Fill(stats, order);
        return stats == build.Stats ? null : Settle(rng, build with { Stats = stats }, build.Loadout);
    }

    /// <summary>One piece for another, all of them, or the row a rolled piece lacks.</summary>
    public CharacterBuild? Regear(Pcg32 rng, CharacterBuild build, IReadOnlyList<string> required)
    {
        var catalog = _data.Items;
        var positions = Wearing.Positions(catalog).ToList();
        var worn = build.Equipment.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        var choice = rng.NextInt(0, 9);
        if (choice == 0)
        {
            var offHand = build.LearnedSkillIds().Select(Def).FirstOrDefault(s => s.OffHand is not null);
            var gear = Gear(rng, offHand, required, build);
            worn = new Dictionary<string, ItemInstance>(Pieces(rng, "s", gear), StringComparer.Ordinal);
        }
        else if (choice <= 2)
        {
            var rolled = positions.Where(p => worn.TryGetValue(p.Key, out var piece)
                    && piece.Rows.Count < catalog.Find(piece.DefId)!.Rows.Count)
                .Select(p => p.Key)
                .ToList();
            if (rolled.Count == 0)
            {
                return null;
            }

            var key = rolled[rng.NextInt(0, rolled.Count - 1)];
            var item = catalog.Find(worn[key].DefId)!;
            worn[key] = Pieces(rng, "s", new Dictionary<string, ItemDef> { [key] = item })[key];
        }
        else
        {
            var (key, slot) = positions[rng.NextInt(0, positions.Count - 1)];
            var open = catalog.Items
                .Where(i => i.Slot == slot.Id && HadAtLevel(i) && worn.Values.All(p => p.DefId != i.Id))
                .ToList();
            if (open.Count == 0)
            {
                return null;
            }

            var item = open[rng.NextInt(0, open.Count - 1)];
            worn[key] = Pieces(rng, "s", new Dictionary<string, ItemDef> { [key] = item })[key];
            if (slot.HoldsWeapon && Wearing.TwoHanded(catalog, item))
            {
                foreach (var other in positions.Where(p => p.Slot.TakenByTwoHanded))
                {
                    worn.Remove(other.Key);
                }
            }
        }

        var changed = build with { Equipment = worn };
        if (!Wears(changed, required))
        {
            return null;
        }

        return WithStatsFor(rng, changed) is { } statted ? Settle(rng, statted, build.Loadout) : null;
    }

    /// <summary>The classes, skills and picks of one build with the stats and items of another.</summary>
    public CharacterBuild? Cross(Pcg32 rng, CharacterBuild skills, CharacterBuild gear) =>
        Settle(
            rng,
            skills with
            {
                Stats = gear.Stats,
                Equipment = gear.Equipment,
                Companion = rng.NextInt(0, 1) == 0 ? skills.Companion : gear.Companion,
            },
            skills.Loadout);

    /// <summary>Another companion, one of these.</summary>
    public CharacterBuild? Accompany(Pcg32 rng, CharacterBuild build, IReadOnlyList<CompanionChoice> companions)
    {
        var picked = companions[rng.NextInt(0, companions.Count - 1)];
        return Settle(rng, build with { Companion = picked }, build.Loadout);
    }

    private Dictionary<string, ItemDef> Worn(CharacterBuild build) =>
        build.Equipment.ToDictionary(p => p.Key, p => _data.Items.Find(p.Value.DefId)!, StringComparer.Ordinal);

    // Points go one at a time into the first stat of the order that can still take one.
    private StatAllocation Fill(StatAllocation stats, IReadOnlyList<StatId> order)
    {
        var rules = _data.Stats;
        var left = StatRules.Budget(rules, TopCharacterLevel) - StatRules.Spent(rules, stats);
        while (order.Where(s => StatRules.NextCost(rules, stats.Of(s)) is { } cost && cost <= left)
            .Cast<StatId?>().FirstOrDefault() is { } one)
        {
            left -= StatRules.NextCost(rules, stats.Of(one))!.Value;
            stats = stats.With(one, stats.Of(one) + 1);
        }

        return stats;
    }

    // Raises the stats the worn items ask for, paid for out of the largest of the others.
    private CharacterBuild? WithStatsFor(Pcg32 rng, CharacterBuild build)
    {
        var rules = _data.Stats;
        var all = Enum.GetValues<StatId>();
        var needed = Needed(Worn(build).Values);
        var stats = build.Stats;
        foreach (var stat in all)
        {
            stats = stats.With(stat, Math.Max(stats.Of(stat), needed.Of(stat)));
        }

        var budget = StatRules.Budget(rules, TopCharacterLevel);
        while (StatRules.Spent(rules, stats) > budget)
        {
            var largest = all.Where(s => stats.Of(s) > needed.Of(s))
                .OrderByDescending(stats.Of)
                .Cast<StatId?>()
                .FirstOrDefault();
            if (largest is not { } down)
            {
                return null;
            }

            stats = stats.With(down, stats.Of(down) - 1);
        }

        return build with { Stats = Fill(stats, Shuffle(rng, all.ToList())) };
    }

    // Puts the points of a build in again for a new class history, raising what it had in the order it was
    // bought, one skill first or one left out. What is left over goes anywhere.
    private CharacterBuild? Respend(
        Pcg32 rng, CharacterBuild build, IReadOnlyList<ClassId> history, string? first, string? never,
        IReadOnlyList<string> secrets)
    {
        var wanted = build.LearnedSkillIds()
            .Where(id => id != never && id != first)
            .Select(id => (Id: id, Level: build.LevelOf(id)))
            .ToList();
        if (first is not null)
        {
            wanted.Insert(0, (first, int.MaxValue));
        }

        var bare = build with
        {
            ClassLevels = history,
            MagicalSecrets = secrets,
            SpentPoints = Array.Empty<SpentPoint>(),
            Loadout = Array.Empty<LoadoutEntry>(),
            AwakeChoices = new Dictionary<string, int>(),
        };
        foreach (var (id, level) in wanted)
        {
            var skill = Def(id);
            if (skill.Classes.Select(c => c.Class).Where(history.Contains).Cast<ClassId?>().FirstOrDefault() is { } from)
            {
                bare = Raise(bare, from, id, level);
            }
            else if (_progression.IsSecret(bare, skill))
            {
                bare = Raise(bare, _progression.SecretPayers(bare, skill).First(), id, level);
            }
        }

        bare = Spend(rng, bare, null, never);
        var awakes = Awakes(rng, bare)
            .ToDictionary(
                p => p.Key,
                p => build.AwakeChoices.TryGetValue(p.Key, out var had) ? had : p.Value,
                StringComparer.Ordinal);
        var sameClasses = history.OrderBy(c => c.Name, StringComparer.Ordinal)
            .SequenceEqual(build.ClassLevels.OrderBy(c => c.Name, StringComparer.Ordinal));
        bare = bare with
        {
            AwakeChoices = awakes,
            Element = build.Element ?? Element(rng, bare),
            Subclasses = sameClasses ? build.Subclasses : Subclasses(rng, bare),
        };
        return Settle(rng, bare, build.Loadout);
    }
}
