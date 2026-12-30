using System.Text.Json;
using System.Text.Json.Nodes;
using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Sim;

/// <summary>A class as it was called when a run was made, and the place of its colour on the charts.</summary>
public sealed record NamedClass(string Id, string Name, int Chart);

/// <summary>
/// What a result file calls the things it names (task 49), so that an old run still reads when one of them
/// has since been renamed or taken out. The classes are in the order of the data.
/// </summary>
public sealed record ResultNames(IReadOnlyList<NamedClass> Classes, IReadOnlyDictionary<string, string> Things)
{
    /// <summary>A skill, companion, set or weapon goes by its id; an item by "item:" and its id.</summary>
    public static ResultNames Of(GameData data, string dataFolder)
    {
        var listed = Listed(dataFolder);
        var ids = data.ClassStats.Order.Select(c => c.Name).ToList();
        var slots = ChartSlots(ids, id => Number(listed?[id]?["chart"]));
        var classes = ids.Select(id => new NamedClass(id, Text(listed?[id]?["name"]) ?? id, slots[id])).ToList();

        var things = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var skill in data.Skills.Concat(data.ItemSkills))
        {
            things.TryAdd(skill.Id, skill.Name);
        }

        foreach (var skill in data.Companions.Types.SelectMany(c => c.Skills))
        {
            things.TryAdd(skill.Id, skill.Name);
        }

        foreach (var set in data.Items.Sets)
        {
            things.TryAdd(set.Id, set.Name);
        }

        foreach (var weapon in data.Weapons)
        {
            things.TryAdd(weapon.Id, weapon.Name);
        }

        foreach (var item in data.Items.Items)
        {
            things.TryAdd("item:" + item.Id, item.Name);
        }

        return new ResultNames(classes, things);
    }

    /// <summary>
    /// The colour of each class: the one the looks file writes for it, and for one it says nothing of the
    /// next that no class owns. The pages use this too.
    /// </summary>
    public static IReadOnlyDictionary<string, int> ChartSlots(IReadOnlyList<string> ids, Func<string, int?> written)
    {
        var taken = ids.Select(written).OfType<int>().ToHashSet();
        var slots = new Dictionary<string, int>(StringComparer.Ordinal);
        var next = 1;
        foreach (var id in ids)
        {
            var slot = written(id);
            if (slot is null)
            {
                while (taken.Contains(next))
                {
                    next++;
                }

                slot = next;
                taken.Add(next);
            }

            slots[id] = slot.Value;
        }

        return slots;
    }

    // A looks file that is not there or cannot be read leaves every class its id.
    private static JsonObject? Listed(string dataFolder)
    {
        var path = Path.Combine(dataFolder, "definitions", "looks", "looks.json");
        try
        {
            return File.Exists(path) ? JsonNode.Parse(File.ReadAllText(path))?["classes"] as JsonObject : null;
        }
        catch (Exception e) when (e is IOException or JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    private static int? Number(JsonNode? node) => node is JsonValue v && v.TryGetValue<int>(out var n) ? n : null;

    private static string? Text(JsonNode? node) => node is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
}
