using IdleRpg.Core;

namespace IdleRpg.Sim;

/// <summary>
/// Whole builds at the top level: classes, skills, stats, items and a companion (task 43). Every number
/// comes from the data, and the same generator state gives the same build.
/// </summary>
public sealed partial class BuildGenerator
{
    /// <summary>The line of a build that mixes classes; a pure one is named by its class.</summary>
    public const string MixedLine = "mixed";

    /// <summary>Stat points go in steps of this much.</summary>
    public const int StatStep = 20;

    // Streams of their own, away from the report's.
    private const ulong WholeStream = 2_000UL * 1_000_000UL;

    /// <summary>The five pure lines and the mixed one.</summary>
    public IReadOnlyList<string> Lines =>
        Classes.Select(c => c.ToString()).Append(MixedLine).ToList();

    /// <summary>The level builds are made at; null is the highest there is.</summary>
    public LevelStep? Step { get; init; }

    /// <summary>The classes a change may move levels into; null is all there are.</summary>
    public IReadOnlyList<string>? Allowed { get; init; }

    private int TopClassLevel => Step?.ClassLevels ?? _data.Combat.Progression.MaxClassLevel;

    private int TopCharacterLevel => Step?.CharacterLevel ?? _data.Stats.MaxCharacterLevel;

    private int TopTier => Step?.ItemTier ?? _data.Items.Tiers.Max(t => t.Rows);

    // Below the highest tier only rolled pieces that have rows enough are had: a set piece and a one of a kind
    // item come with every row they have, which is the highest tier's worth.
    private bool HadAtLevel(ItemDef item) => TopTier >= _data.Items.Tiers.Max(t => t.Rows)
        || (_data.Items.Kinds.First(k => k.Id == item.Kind).RollByTier && item.Rows.Count >= TopTier);

    /// <summary>
    /// No companion first, then every type with every set of its skills from one up to as many as it can
    /// take, in the order of the data.
    /// </summary>
    public static IReadOnlyList<CompanionChoice?> Companions(CompanionRules rules)
    {
        var all = new List<CompanionChoice?> { null };
        foreach (var type in rules.Types)
        {
            for (var mask = 1; mask < 1 << type.Skills.Count; mask++)
            {
                var skills = type.Skills.Where((_, i) => (mask & (1 << i)) != 0).Select(s => s.Id).ToList();
                if (skills.Count <= rules.MaxSkills)
                {
                    all.Add(new CompanionChoice(type.Id, skills));
                }
            }
        }

        return all;
    }

    /// <summary>The build number "index" of this seed. The lines take turns.</summary>
    public CharacterBuild WholeAt(ulong seed, int index) =>
        Whole(new Pcg32(seed, WholeStream + (ulong)index), $"W{seed}-{index:0000}", Lines[index % Lines.Count]);

    /// <summary>A whole build of a line: a class name, or <see cref="MixedLine"/>.</summary>
    public CharacterBuild Whole(Pcg32 rng, string name, string line)
    {
        var history = line == MixedLine
            ? MixedHistory(rng, TopClassLevel)
            : History(rng, (new ClassId(line), TopClassLevel));
        var build = Assemble(rng, name, history, Array.Empty<string>());
        var companions = Companions(_data.Companions);
        build = build with { Companion = companions[rng.NextInt(0, companions.Count - 1)] };
        return Refit(rng, build);
    }

    // Everything of a whole build but its companion and what it equips. The required items go on first, as far
    // as the hands and the stats allow.
    private CharacterBuild Assemble(
        Pcg32 rng, string name, IReadOnlyList<ClassId> history, IReadOnlyList<string> required,
        IReadOnlyList<string>? first = null)
    {
        var build = new CharacterBuild(name, history, Array.Empty<SkillLevel>(), Array.Empty<LoadoutEntry>())
        {
            SpentPoints = Array.Empty<SpentPoint>(),
            CharacterLevel = TopCharacterLevel,
            CurrentJobLevel = _data.Combat.Progression.JobLevelsPerClassLevel,
        };
        build = build with { MagicalSecrets = Secrets(rng, build, null) };
        var twoHands = OffHandPassive(rng, build);
        if (twoHands is { } passive)
        {
            build = Raise(build, passive.From, passive.Skill.Id, int.MaxValue);
            twoHands = build.LevelOf(passive.Skill.Id) > 0 ? passive : null;
        }

        foreach (var id in first ?? Array.Empty<string>())
        {
            // Skills to have whatever else is picked, where a class of the build teaches them.
            var skill = Def(id);
            if (skill.Classes.FirstOrDefault(c => Progression.Unlocked(build, c)) is { } taught)
            {
                build = Raise(build, taught.Class, id, int.MaxValue);
            }
        }

        build = Spend(rng, build, null);
        build = build with
        {
            AwakeChoices = Awakes(rng, build),
            Element = Element(rng, build),
            Subclasses = Subclasses(rng, build),
        };

        var gear = Gear(rng, twoHands?.Skill, required, build);
        build = build with
        {
            Stats = StatSpread.Random(rng, _data.Stats, TopCharacterLevel, StatStep, Needed(gear.Values)),
        };
        return build with { Equipment = Pieces(rng, name, gear) };
    }

    /// <summary>
    /// The build with its skills equipped for the room it has now, its start cell set, and checked. Used
    /// after the stats, items or companion of a build change. The room is what the worst item values give,
    /// so that the same loadout is allowed whatever the pieces roll.
    /// </summary>
    public CharacterBuild Refit(Pcg32 rng, CharacterBuild build)
    {
        build = build with { Loadout = Array.Empty<LoadoutEntry>() };
        var worst = ItemRolls.With(_data.Items, build, RollMode.Low);
        build = build with { Loadout = WholeLoadout(rng, worst) };
        build = build with { StartCell = StartCell(build) };

        var errors = Problems(build)
            .Concat(Problems(ItemRolls.With(_data.Items, build, RollMode.Low)))
            .Concat(Problems(ItemRolls.With(_data.Items, build, RollMode.High)))
            .Distinct()
            .ToList();
        return errors.Count == 0
            ? build
            : throw new InvalidOperationException($"Generated an illegal build {build.Name}: {string.Join("; ", errors)}");
    }

    /// <summary>Everything the item rules and the build rules say against a build as it is worn.</summary>
    public IReadOnlyList<string> Problems(CharacterBuild build)
    {
        var outfit = Wearing.Of(_data.Items, build, _data.Skills);
        return outfit.Problems.Select(p => $"{p.Code}: {p.Message}")
            .Concat(_validator.Validate(build, outfit.Effects).Select(e => $"{e.Code}: {e.Message}"))
            .ToList();
    }

    // One time in three, for a build whose classes have a passive that allows a second weapon.
    private (SkillDef Skill, ClassId From)? OffHandPassive(Pcg32 rng, CharacterBuild build)
    {
        var open = _data.Skills
            .Where(s => s.OffHand is not null)
            .SelectMany(s => s.Classes
                .Where(c => Progression.Unlocked(build, c))
                .Select(c => (Skill: s, From: c.Class)))
            .ToList();
        return open.Count > 0 && rng.NextInt(0, 2) == 0 ? open[rng.NextInt(0, open.Count - 1)] : null;
    }

    private static StatAllocation Needed(IEnumerable<ItemDef> worn)
    {
        var needed = StatAllocation.None;
        foreach (var (stat, value) in worn.SelectMany(i => i.Requires))
        {
            needed = needed.With(stat, Math.Max(needed.Of(stat), value));
        }

        return needed;
    }

    // Which item goes in each position. A set is put on first one time in four; the rest is filled at
    // random. An item whose requirements cannot be paid on top of the others is passed over.
    private IReadOnlyDictionary<string, ItemDef> Gear(
        Pcg32 rng, SkillDef? twoHands, IReadOnlyList<string> required, CharacterBuild build)
    {
        var catalog = _data.Items;
        var positions = Wearing.Positions(catalog).ToList();
        var chosen = new Dictionary<string, ItemDef>(StringComparer.Ordinal);
        var budget = StatRules.Budget(_data.Stats, TopCharacterLevel);
        var heavy = false;

        bool Free(ItemDef item) => HadAtLevel(item) && chosen.Values.All(i => i.Id != item.Id)
            && StatRules.Spent(_data.Stats, Needed(chosen.Values.Append(item))) <= budget;

        bool Put(string key, SlotDef slot, IReadOnlyList<ItemDef> from)
        {
            var open = from.Where(Free).ToList();
            if (open.Count == 0)
            {
                return false;
            }

            var item = open[rng.NextInt(0, open.Count - 1)];
            chosen[key] = item;
            heavy |= slot.HoldsWeapon && Wearing.TwoHanded(catalog, item);
            return true;
        }

        var weaponSlot = positions.First(p => p.Slot.HoldsWeapon);
        bool Holds(ItemDef item) => item.Slot == weaponSlot.Slot.Id;

        foreach (var id in required)
        {
            var item = catalog.Find(id)!;
            var at = positions.FirstOrDefault(p => p.Slot.Id == item.Slot && !chosen.ContainsKey(p.Key)
                && !(p.Slot.TakenByTwoHanded && heavy));
            if (at.Key is not null)
            {
                Put(at.Key, at.Slot, new[] { item });
            }
        }

        // Two weapons are settled first, so that nothing else takes the hands.
        if (twoHands?.OffHand is { } rule && required.Count == 0)
        {
            var second = positions.First(p => p.Slot.TakesSecondWeapon);
            // One time in two, a build that has mastered its passive takes one of the further pairs.
            var further = twoHands.Mastered(build) is { } mastery && rng.NextInt(0, 1) == 0 ? mastery : null;
            var mains = further?.Main ?? rule.Main;
            var others = further?.Weapons ?? rule.Weapons;
            // Only a further pair names two-handed weapons.
            bool Fits(ItemDef i) => further != null || !Wearing.TwoHanded(catalog, i);
            var first = catalog.Items.Where(i => Holds(i) && i.Weapon is { } w && mains.Contains(w) && Fits(i));
            if (Put(weaponSlot.Key, weaponSlot.Slot, first.ToList()))
            {
                Put(second.Key, second.Slot, catalog.Items
                    .Where(i => Holds(i) && i.Weapon is { } w && others.Contains(w) && Fits(i))
                    .ToList());
            }
        }

        if (catalog.Sets.Count > 0 && rng.NextInt(0, 3) == 0)
        {
            var set = catalog.Sets[rng.NextInt(0, catalog.Sets.Count - 1)];
            foreach (var id in set.Pieces)
            {
                var item = catalog.Find(id)!;
                var at = positions.FirstOrDefault(p => p.Slot.Id == item.Slot && !chosen.ContainsKey(p.Key)
                    && !(p.Slot.TakenByTwoHanded && heavy));
                if (at.Key is not null)
                {
                    Put(at.Key, at.Slot, new[] { item });
                }
            }
        }

        // The weapon before the rest, so that a two-handed one is known to take the other hand.
        foreach (var (key, slot) in positions.OrderBy(p => p.Slot.HoldsWeapon ? 0 : 1))
        {
            if (!chosen.ContainsKey(key) && !(slot.TakenByTwoHanded && heavy))
            {
                var items = catalog.Items.Where(i => i.Slot == slot.Id);
                // A two-handed weapon cannot come once the other hand is taken.
                if (slot.HoldsWeapon && positions.Any(p => p.Slot.TakenByTwoHanded && chosen.ContainsKey(p.Key)))
                {
                    items = items.Where(i => !Wearing.TwoHanded(catalog, i));
                }

                Put(key, slot, items.ToList());
            }
        }

        return chosen;
    }

    // The pieces themselves, at the level's tier with every roll in the middle. Which row a rolled item lacks
    // is part of the build.
    private IReadOnlyDictionary<string, ItemInstance> Pieces(
        Pcg32 rng, string name, IReadOnlyDictionary<string, ItemDef> gear)
    {
        const int middle = ItemInstance.Positions / 2;
        var catalog = _data.Items;
        var pieces = new Dictionary<string, ItemInstance>(StringComparer.Ordinal);
        foreach (var (key, _) in Wearing.Positions(catalog))
        {
            if (!gear.TryGetValue(key, out var item))
            {
                continue;
            }

            var rolled = catalog.Kinds.First(k => k.Id == item.Kind).RollByTier;
            var tier = rolled ? TopTier : 0;
            var rows = item.Rows.Select(r => r.Id).ToList();
            var taken = rolled
                ? Shuffle(rng, rows.ToList()).Take(tier).ToHashSet(StringComparer.Ordinal)
                : rows.ToHashSet(StringComparer.Ordinal);
            pieces[key] = new ItemInstance($"{name}-{key.Replace(':', '-')}", item.Id)
            {
                Tier = tier,
                Base = item.Base.Select(_ => middle).ToList(),
                Rows = rows.Where(taken.Contains).Select(r => new ItemRowRoll(r, middle)).ToList(),
            };
        }

        return pieces;
    }

    // Takes actives until nothing more fits: the learned ones, those an item gives and those an item
    // lends. A skill from an item is usually taken first, or it would hardly ever be carried.
    private IReadOnlyList<LoadoutEntry> WholeLoadout(
        Pcg32 rng, CharacterBuild build, IReadOnlyList<LoadoutEntry>? keep = null,
        LoadoutStyle style = LoadoutStyle.Mixed)
    {
        var tags = _data.Combat.Tags;
        var levels = _data.Combat.Progression.AwakeLevels;
        var equipment = Wearing.Of(_data.Items, build, _data.Skills).Effects;
        var worn = EquipmentRules.Worn(build, equipment);
        var use = CapacityRules.Use(_data.Capacity, _data.Skills, levels, build, equipment, tags);
        var left = use.Pool - use.Used;

        var granted = EquipmentRules.Granted(equipment);
        var lent = _data.Skills.Where(s => build.LevelOf(s.Id) < 1
            && EquipmentRules.LevelBonus(tags, equipment, build, s) > 0);
        var learned = build.LearnedSkillIds().Where(id => build.LevelOf(id) > 0).Select(Def);
        var order = learned.Concat(lent).Concat(granted)
            .Where(s => s.Kind == SkillKind.Active)
            .Select(s =>
            {
                var fromItem = build.LevelOf(s.Id) < 1;
                var first = fromItem && rng.NextInt(0, 3) > 0;
                return (Skill: s, First: first, Weight: build.LevelOf(s.Id) + rng.NextInt(0, 10));
            })
            .ToList()
            .OrderBy(s => s.First ? 0 : 1)
            .ThenByDescending(s => s.Weight)
            .ThenBy(s => s.Skill.Id, StringComparer.Ordinal)
            .Select(s => s.Skill)
            .ToList();

        var chosen = new List<LoadoutEntry>();
        var kept = (keep ?? Array.Empty<LoadoutEntry>())
            .Select(e => (Skill: order.FirstOrDefault(s => s.Id == e.SkillId), e.Rank))
            .Where(e => e.Skill is not null)
            .Select(e => (Skill: e.Skill!, e.Rank))
            .ToList();
        var fill = order.Where(s => kept.All(k => k.Skill.Id != s.Id)).Select(s => (Skill: s, Rank: (int?)null));
        if (style != LoadoutStyle.Mixed)
        {
            fill = fill.OrderBy(f => (style == LoadoutStyle.Tall ? -1 : 1) * CapacityRules
                .Line(_data.Capacity, _data.Skills, worn, f.Skill, 0, equipment, tags).Cost);
        }

        foreach (var (skill, wished) in kept.Concat(fill))
        {
            if (chosen.Count == _data.Combat.MaxActiveSlots)
            {
                break;
            }

            var open = Awakening.UnlockedRank(build.LevelOf(skill.Id), levels);
            var rank = wished is { } w ? Math.Min(w, open)
                : style == LoadoutStyle.Wide ? 0
                : style == LoadoutStyle.Tall ? open
                : rng.NextInt(0, open);
            for (; rank >= 0; rank--)
            {
                var cost = CapacityRules
                    .Line(_data.Capacity, _data.Skills, worn, skill, rank, equipment, tags).Cost;
                if (cost <= left)
                {
                    chosen.Add(new LoadoutEntry(skill.Id) { Rank = rank });
                    left -= cost;
                    break;
                }
            }
        }

        // An order that was kept stays; a new one is drawn.
        return keep is null ? Shuffle(rng, chosen) : chosen;
    }

    // As the fight will have it behave: the build's own word, else the weapon's, else the first class's.
    private HexCell StartCell(CharacterBuild build)
    {
        var equipment = Wearing.Of(_data.Items, build, _data.Skills).Effects;
        var weapon = WeaponRules.Held(_data.Weapons, EquipmentRules.Worn(build, equipment));
        var behavior = build.Behavior ?? weapon?.DefaultBehavior
            ?? _data.ClassStats.Classes[build.ClassLevels[0]].DefaultBehavior;
        return HexCell.FromOffset(3, behavior switch
        {
            Behavior.KeepDistance => 0,
            Behavior.GuardBack => 1,
            _ => _data.Combat.Board.PlayerRows - 1,
        });
    }
}
