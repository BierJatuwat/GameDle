using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Web;

/// <summary>A character as it went into a fight: its build and what it wore.</summary>
public sealed record Fielded(CharacterBuild Build, EquipmentEffects Worn);

/// <summary>
/// What a unit is, for drawing it. Kind is character, companion or enemy; Class is a character's main class;
/// Ref is the id of a companion or an enemy. A weapon is null when none is held beyond the class's own.
/// </summary>
public sealed record UnitLook(string Kind, string? Class, string? Ref, string? Weapon, string? OffHand);

/// <summary>The tags of one skill or damage source that say how to draw it, as tag ids.</summary>
public sealed record SourceLook(
    IReadOnlyList<string> Kind, IReadOnlyList<string> Element,
    IReadOnlyList<string> Spread, IReadOnlyList<string> Reach);

/// <summary>
/// What the 3D page has to know besides the event log. Nothing here is worked out from the rules: it is read
/// off what went into the fight and off the tags the engine put on what happened.
/// </summary>
public static class FightLooks
{
    public static IReadOnlyDictionary<int, UnitLook> Units(
        BattleInput input, BattleResult result, IReadOnlyList<Fielded> characters)
    {
        // The engine numbers characters first, then companions, then enemies; those who come later follow,
        // in the order they were listed (BattleEngine.PlaceStartingUnits and SpawnReserves).
        var listed = input.Units
            .OrderBy(u => u.Side == Side.Enemy ? 2 : u.Tags.Contains(UnitTag.Companion) ? 1 : 0)
            .Concat(input.Reserves)
            .Concat(input.Waves.SelectMany(w => w.Units))
            .ToList();
        var looks = new SortedDictionary<int, UnitLook>();
        foreach (var spawn in result.Events.OfType<SpawnEvent>())
        {
            var spec = listed[spawn.UnitId - 1];
            var look = spec.Side == Side.Enemy
                ? new UnitLook("enemy", null, spec.Name, null, null)
                : spec.Tags.Contains(UnitTag.Companion)
                    ? new UnitLook("companion", null, spec.Name, null, null)
                    : Character(characters[spawn.UnitId - 1]);
            looks[spawn.UnitId] = look;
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

    public static IReadOnlyDictionary<string, SourceLook> Looks(GameData data, BattleResult result)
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

        IEnumerable<int> Of(TagSet set) => Enumerable.Range(0, registry.Tags.Count).Where(set.Contains);

        foreach (var e in result.Events)
        {
            switch (e)
            {
                case CastStartEvent c: Add(c.SkillId, Array.Empty<int>()); break;
                case CastEvent c: Add(c.SkillId, Of(c.Tags)); break;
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

        return found.ToDictionary(p => p.Key, p =>
        {
            IReadOnlyList<string> Axis(string axis) => p.Value
                .Where(t => t >= 0 && registry.Tags[t].Axis == axis)
                .Select(t => registry.Tags[t].Id)
                .ToList();
            return new SourceLook(Axis("kind"), Axis("element"), Axis("spread"), Axis("reach"));
        });
    }

    // An enemy's or a companion's skill, as much of it as its looks need.
    private static SkillDef Bare(string id, IReadOnlyList<string> tags, TargetingDef? targeting) =>
        new(id, id, SkillKind.Active, Array.Empty<SkillClassDef>(), 1, null, null, tags, 0, 0, false, targeting,
            Array.Empty<EffectDef>());
}
