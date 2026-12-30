using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Web;

/// <summary>A character as it went into a fight: its build and what it wore.</summary>
public sealed record Fielded(CharacterBuild Build, EquipmentEffects Worn);

/// <summary>
/// What a unit is, for drawing it. Kind is character, companion, enemy or summon; Class is a character's main
/// class; Ref is the id of a companion, an enemy or a summon. A weapon is null when none is held beyond the class's own.
/// </summary>
public sealed record UnitLook(string Kind, string? Class, string? Ref, string? Weapon, string? OffHand);

/// <summary>The tags of one skill or damage source that say how to draw it, as tag ids.</summary>
public sealed record SourceLook(
    IReadOnlyList<string> Kind, IReadOnlyList<string> Element,
    IReadOnlyList<string> Spread, IReadOnlyList<string> Reach)
{
    /// <summary>The classes whose trees hold the skill; empty for what is no class's skill.</summary>
    public IReadOnlyList<string> Classes { get; init; } = Array.Empty<string>();

    /// <summary>single, circle, cone, line, wall or chain; null for what aims at nothing of its own.</summary>
    public string? Shape { get; init; }

    /// <summary>enemies, allies or self; null as above.</summary>
    public string? Targets { get; init; }

    /// <summary>damage, heal, shield, buff, debuff, status, area, move, summon: whichever it can do.</summary>
    public IReadOnlyList<string> Effects { get; init; } = Array.Empty<string>();

    /// <summary>
    /// How long what the skill leaves behind lasts, and how many times its blow can grow on the same one, as
    /// written in its effects; null where it says neither. The log has no event of either.
    /// </summary>
    public int? LastsMs { get; init; }

    public int? MaxStacks { get; init; }

    /// <summary>For each unit that used it: melee or ranged, by what that unit fought this fight with.</summary>
    public IReadOnlyDictionary<int, string> Poses { get; init; } = new Dictionary<int, string>();
}

/// <summary>
/// What the 3D page has to know besides the event log. Nothing here is worked out from the rules: it is read
/// off what went into the fight and off the tags the engine put on what happened.
/// </summary>
public static class FightLooks
{
    public static IReadOnlyDictionary<int, UnitLook> Units(
        BattleInput input, BattleResult result, IReadOnlyList<Fielded> characters)
    {
        // The engine places characters first, then companions, then enemies; those of later waves come in the
        // order they were listed, each batch after its wave event (BattleEngine.PlaceStartingUnits and
        // SpawnReserves). Any other unit that appears was summoned while the fight went on.
        var listed = input.Units
            .OrderBy(u => u.Side == Side.Enemy ? 2 : u.Tags.Contains(UnitTag.Companion) ? 1 : 0)
            .Concat(input.Reserves)
            .Concat(input.Waves.SelectMany(w => w.Units))
            .ToList();
        var looks = new SortedDictionary<int, UnitLook>();
        var next = 0;
        var arriving = input.Units.Count;
        foreach (var e in result.Events)
        {
            if (e is WaveEvent wave)
            {
                arriving += wave.Count;
            }

            // A companion that comes back spawns again with its own id, and keeps the look it has.
            if (e is not SpawnEvent spawn || looks.ContainsKey(spawn.UnitId))
            {
                continue;
            }

            if (arriving == 0)
            {
                looks[spawn.UnitId] = new UnitLook("summon", null, spawn.Name, null, null);
                continue;
            }

            arriving--;
            var at = next++;
            var spec = listed[at];
            looks[spawn.UnitId] = spec.Side == Side.Enemy
                ? new UnitLook("enemy", null, spec.Name, null, null)
                : spec.Tags.Contains(UnitTag.Companion)
                    ? new UnitLook("companion", null, spec.Name, null, null)
                    : Character(characters[at]);
        }

        return looks;
    }

    private static UnitLook Character(Fielded fielded)
    {
        var levels = fielded.Build.ClassLevels;
        // The class with most levels; of equals, the one taken first.
        var main = levels.Distinct().OrderByDescending(c => levels.Count(l => l == c)).First();
        return new UnitLook(
            "character", main.ToString(), null, EquipmentRules.Worn(fielded.Build, fielded.Worn).Weapon,
            fielded.Worn.OffHandWeapon);
    }

    /// <summary><paramref name="units"/> is what <see cref="Units"/> made of the same fight.</summary>
    public static IReadOnlyDictionary<string, SourceLook> Looks(
        GameData data, BattleResult result, IReadOnlyDictionary<int, UnitLook> units)
    {
        var registry = data.Combat.Tags;
        var found = new SortedDictionary<string, SortedSet<int>>(StringComparer.Ordinal);
        void Add(string id, IEnumerable<int> tags)
        {
            if (!found.TryGetValue(id, out var set))
            {
                found[id] = set = new SortedSet<int>();
            }

            set.UnionWith(tags.Where(t => t >= 0));
        }

        var done = new Dictionary<string, SortedSet<string>>(StringComparer.Ordinal);
        var users = new Dictionary<string, SortedSet<int>>(StringComparer.Ordinal);
        void Did(string id, string effect)
        {
            if (!done.TryGetValue(id, out var set))
            {
                done[id] = set = new SortedSet<string>(StringComparer.Ordinal);
            }

            set.Add(effect);
        }

        void By(string id, int unit)
        {
            if (!users.TryGetValue(id, out var set))
            {
                users[id] = set = new SortedSet<int>();
            }

            set.Add(unit);
        }

        var sides = new Dictionary<int, Side>();
        foreach (var spawn in result.Events.OfType<SpawnEvent>())
        {
            sides[spawn.UnitId] = spawn.Side;
        }
        foreach (var e in result.Events)
        {
            switch (e)
            {
                case CastStartEvent c: By(c.SkillId, c.UnitId); break;
                case CastEvent c: By(c.SkillId, c.UnitId); break;
                case AutoCastEvent a: By(a.SkillId, a.UnitId); break;
                case MobilityEvent m: By(m.SkillId, m.UnitId); Did(m.SkillId, "move"); break;
                case DamageEvent d: By(d.SourceId, d.UnitId); Did(d.SourceId, "damage"); break;
                case MissEvent m: By(m.SourceId, m.UnitId); break;
                case HealEvent h: By(h.SourceId, h.UnitId); Did(h.SourceId, "heal"); break;
                case ShieldGainEvent s: By(s.SourceId, s.UnitId); Did(s.SourceId, "shield"); break;
                case AreaCreateEvent a: By(a.SourceId, a.UnitId); Did(a.SourceId, "area"); break;
                case StatusApplyEvent s: By(s.SourceId, s.UnitId); Did(s.SourceId, "status"); break;
                case ModifierApplyEvent m:
                    By(m.SourceId, m.UnitId);
                    Did(m.SourceId, sides[m.UnitId] == sides[m.TargetId] ? "buff" : "debuff");
                    break;
            }
        }

        IEnumerable<int> Of(TagSet set) => Enumerable.Range(0, registry.Tags.Count).Where(set.Contains);

        foreach (var e in result.Events)
        {
            switch (e)
            {
                case CastStartEvent c: Add(c.SkillId, Array.Empty<int>()); break;
                case CastEvent c: Add(c.SkillId, Of(c.Tags)); break;
                case AutoCastEvent a: Add(a.SkillId, Array.Empty<int>()); break;
                case DamageEvent d: Add(d.SourceId, Of(d.Tags)); break;
                case MissEvent m: Add(m.SourceId, Array.Empty<int>()); break;
                case HealEvent h: Add(h.SourceId, Of(h.Tags)); break;
                case ShieldGainEvent s: Add(s.SourceId, Of(s.Tags)); break;
                case AreaCreateEvent a: Add(a.SourceId, Array.Empty<int>()); break;
                case StatusApplyEvent s: Add(s.SourceId, Array.Empty<int>()); break;
                case ModifierApplyEvent m: Add(m.SourceId, Array.Empty<int>()); break;
                case MobilityEvent m: Add(m.SkillId, Array.Empty<int>()); break;
            }
        }

        // What a skill says of itself, for those that did nothing that carries tags.
        var skills = data.Skills.Concat(data.ItemSkills)
            .Concat(data.Enemies.SelectMany(e => e.Skills).Select(s => (Id: s.Id, s.Tags, s.Targeting))
                .Select(s => Bare(s.Id, s.Tags, s.Targeting)))
            .Concat(data.Companions.Types.SelectMany(t => t.Skills).Select(s => Bare(s.Id, s.Tags, s.Targeting)))
            .GroupBy(s => s.Id, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        // A companion's skills have their effects only in the companion's data.
        var own = data.Companions.Types.SelectMany(t => t.Skills)
            .GroupBy(k => k.Id, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First().Effects, StringComparer.Ordinal);
        foreach (var (id, set) in found)
        {
            // An item's cast is named "item:<id>/<skill>".
            if (!skills.TryGetValue(id.Substring(id.LastIndexOf('/') + 1), out var skill))
            {
                continue;
            }

            set.UnionWith(skill.Tags.Select(registry.Written).Where(t => t >= 0));
            if (skill.Targeting is { Affects: Affects.Enemies } targeting)
            {
                if (!set.Any(t => registry.Tags[t].Axis == "spread"))
                {
                    set.Add(registry.IndexOf("spread", TagRules.IsSpread(skill) ? "multi" : "single"));
                }

                if (!set.Any(t => registry.Tags[t].Axis == "reach"))
                {
                    set.Add(registry.IndexOf("reach", TagRules.IsMelee(targeting.Range) ? "melee" : "ranged"));
                }
            }
        }

        var classes = data.Skills.GroupBy(s => s.Id, StringComparer.Ordinal)
            .ToDictionary(
                g => g.Key, g => g.First().Classes.Select(c => c.Class.ToString()).ToList(), StringComparer.Ordinal);
        return found.ToDictionary(p => p.Key, p =>
        {
            IReadOnlyList<string> Axis(string axis) => p.Value
                .Where(t => t >= 0 && registry.Tags[t].Axis == axis)
                .Select(t => registry.Tags[t].Id)
                .ToList();
            var name = p.Key.Substring(p.Key.LastIndexOf('/') + 1);
            var skill = skills.GetValueOrDefault(name);
            var effects = new SortedSet<string>(StringComparer.Ordinal);
            if (done.TryGetValue(p.Key, out var seen))
            {
                effects.UnionWith(seen);
            }

            if (skill is not null)
            {
                Written(effects, skill);
            }

            var written = own.GetValueOrDefault(name) ?? Array.Empty<EffectDef>();
            int? Param(string key) => written.OfType<CustomEffect>()
                .Select(c => c.Params.TryGetValue(key, out var text) && int.TryParse(text, out var value) ? value : (int?)null)
                .FirstOrDefault(v => v is not null);
            return new SourceLook(Axis("kind"), Axis("element"), Axis("spread"), Axis("reach"))
            {
                LastsMs = Param("durationMs"),
                MaxStacks = Param("maxStacks"),
                Classes = classes.GetValueOrDefault(name) ?? (IReadOnlyList<string>)Array.Empty<string>(),
                Shape = skill?.Targeting?.Shape.Type.ToString().ToLowerInvariant(),
                Targets = skill?.Targeting?.Affects.ToString().ToLowerInvariant(),
                Effects = effects.ToList(),
                Poses = users.TryGetValue(p.Key, out var by)
                    ? by.ToDictionary(id => id, id => Pose(data, units[id], skill))
                    : new Dictionary<int, string>(),
            };
        });
    }

    // A character's way of using a skill goes by the weapon held; others have no weapon, only a reach.
    private static string Pose(GameData data, UnitLook unit, SkillDef? skill) =>
        unit.Kind == "character"
            ? data.Weapons.Any(w => w.Id == unit.Weapon && w.Group != WeaponGroups.Melee) ? "ranged" : "melee"
            : skill?.Targeting is { } targeting && !TagRules.IsMelee(targeting.Range) && targeting.Range > 0
                ? "ranged"
                : "melee";

    // What the skill itself says it can do, so that a miss or a heal of nothing still shows as what it is.
    private static void Written(SortedSet<string> effects, SkillDef skill)
    {
        void Read(IEnumerable<EffectDef> list, Affects affects)
        {
            foreach (var effect in list)
            {
                switch (effect)
                {
                    case DamageEffect: effects.Add("damage"); break;
                    case HealEffect: effects.Add("heal"); break;
                    case ShieldEffect: effects.Add("shield"); break;
                    case StatusEffect: effects.Add("status"); break;
                    case SummonEffect: effects.Add("summon"); break;
                    case DisplaceEffect: effects.Add("move"); break;
                    case NextHitEffect: effects.Add("buff"); break;
                    case OverTimeEffect o: effects.Add(o.Kind == OverTimeKind.Heal ? "heal" : "damage"); break;
                    case ModifierEffect m: effects.Add(m.Target == Affects.Enemies ? "debuff" : "buff"); break;
                    case AreaEffect a:
                        effects.Add("area");
                        Read(a.Effects, affects);
                        break;
                }
            }
        }

        var target = skill.Targeting?.Affects ?? Affects.Self;
        Read(skill.Effects, target);
        foreach (var form in skill.Forms)
        {
            Read(form.Effects, target);
        }

        if (skill.Mobility is not null)
        {
            effects.Add("move");
        }
    }

    // An enemy's or a companion's skill, as much of it as its looks need.
    private static SkillDef Bare(string id, IReadOnlyList<string> tags, TargetingDef? targeting) =>
        new(id, id, SkillKind.Active, Array.Empty<SkillClassDef>(), 1, null, null, tags, 0, 0, false, targeting,
            Array.Empty<EffectDef>());
}
