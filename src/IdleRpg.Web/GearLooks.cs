using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Web;

/// <summary>
/// What one unit wears, as far as the pages need it to say where something in the log came from. Worn is the
/// slot of each item; Copies is, for a skill of the unit's own that an item makes go out more than once, that
/// item. Both name an item as the log does, "item:&lt;id&gt;".
/// </summary>
public sealed record GearLook(IReadOnlyDictionary<string, string> Worn, IReadOnlyDictionary<string, string> Copies);

public static class GearLooks
{
    /// <summary>By unit id. Characters are placed in the order of the party, so their ids run in that order too.</summary>
    public static IReadOnlyDictionary<int, GearLook> Of(
        GameData data, IReadOnlyDictionary<int, UnitLook> units, IReadOnlyList<Fielded> party) =>
        units.Where(u => u.Value.Kind == "character").OrderBy(u => u.Key)
            .Zip(party, (unit, fielded) => (unit.Key, Look: One(data, fielded)))
            .ToDictionary(p => p.Key, p => p.Look);

    private static GearLook One(GameData data, Fielded fielded)
    {
        var worn = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var copies = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var piece in fielded.Build.Equipment.Values)
        {
            if (data.Items.Items.FirstOrDefault(i => i.Id == piece.DefId) is { } item)
            {
                worn["item:" + item.Id] = item.Slot;
            }
        }

        var skills = data.Skills.Concat(data.ItemSkills).ToList();
        foreach (var source in fielded.Worn.Sources)
        {
            foreach (var patch in source.Effects.OfType<SkillPatchBonus>().Where(p => p.Patch.Copies is not null))
            {
                foreach (var skill in skills.Where(s => EquipmentRules.Selects(data.Combat.Tags, patch.Skills, s)))
                {
                    copies[skill.Id] = source.Id;
                }
            }
        }

        return new GearLook(worn, copies);
    }
}
