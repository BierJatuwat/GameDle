using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Sim;

/// <summary>
/// What a champion loses without one thing (task 53). Change is the stages it falls; below 0 it does better
/// without. Illegal marks a build the rules no longer allow, measured all the same to compare with. A Stage of
/// null could not be measured, and Note says why: it is never 0 for that.
/// </summary>
public sealed record Removal(string Kind, string Id, int? Stage, int? Change, bool Illegal, string? Note);

/// <summary>A build with one thing taken off it, and nothing put in its place.</summary>
public sealed record Without(string Kind, string Id, CharacterBuild Build);

public static class Removals
{
    public const string Item = "item";
    public const string Skill = "skill";
    public const string Passives = "passives";
    public const string Companion = "companion";

    /// <summary>Each worn piece, each equipped skill, the passives of each class and the companion, one at a time.</summary>
    public static IReadOnlyList<Without> Of(GameData data, CharacterBuild build)
    {
        var without = new List<Without>();
        foreach (var (key, piece) in build.Equipment.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            without.Add(new Without(
                Item, piece.DefId,
                build with
                {
                    Equipment = build.Equipment.Where(p => p.Key != key)
                        .ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal),
                }));
        }

        foreach (var entry in build.Loadout)
        {
            without.Add(new Without(
                Skill, entry.SkillId,
                build with { Loadout = build.Loadout.Where(e => e.SkillId != entry.SkillId).ToList() }));
        }

        var passive = data.Skills.Where(s => s.Kind == SkillKind.Passive).Select(s => s.Id)
            .ToHashSet(StringComparer.Ordinal);
        var points = build.SpentPoints ?? Array.Empty<SpentPoint>();
        foreach (var from in data.ClassStats.Order.Where(c => points.Any(p => p.From == c && passive.Contains(p.SkillId))))
        {
            without.Add(new Without(
                Passives, from.ToString(),
                build with { SpentPoints = points.Where(p => !(p.From == from && passive.Contains(p.SkillId))).ToList() }));
        }

        if (build.Companion is { } companion)
        {
            without.Add(new Without(Companion, companion.Type, build with { Companion = null }));
        }

        return without.Select(w => w with { Build = Usable(data, w.Build) }).ToList();
    }

    // A skill that came only from what was taken off goes with it, as it would in the game.
    private static CharacterBuild Usable(GameData data, CharacterBuild build)
    {
        var equipment = Wearing.Of(data.Items, build, data.Skills).Effects;
        var granted = EquipmentRules.Granted(equipment).Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
        bool Has(string id) => build.LevelOf(id) > 0 || granted.Contains(id)
            || (data.Skills.FirstOrDefault(s => s.Id == id) is { } skill
                && EquipmentRules.LevelBonus(data.Combat.Tags, equipment, build, skill) > 0);
        return build with { Loadout = build.Loadout.Where(e => Has(e.SkillId)).ToList() };
    }
}
