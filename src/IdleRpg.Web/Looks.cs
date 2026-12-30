using System.Text.Json;
using System.Text.Json.Nodes;
using IdleRpg.Data;

namespace IdleRpg.Web;

/// <summary>
/// How everything of the game is drawn, for every page from one place: data/definitions/looks/looks.json laid
/// over what the data has. Whatever the file does not list still gets a look, the same one every time, and is
/// named among the missing. Nothing here touches a fight.
/// </summary>
public static class Looks
{
    public const string Key = "definitions/looks/looks.json";

    public static JsonObject Of(GameData data, IContentSource content)
    {
        var (file, problem) = Read(content);
        var missing = new JsonArray();
        var spare = file["spare"] as JsonObject ?? new JsonObject();
        var spareEnemies = (spare["enemies"] as JsonArray)?.OfType<JsonObject>().ToList() ?? new List<JsonObject>();

        JsonObject? Listed(string section, string id) => (file[section] as JsonObject)?[id] as JsonObject;

        void Missing(string kind, string id, string name) =>
            missing.Add(new JsonObject { ["kind"] = kind, ["id"] = id, ["name"] = name });

        var enemies = new JsonObject();
        foreach (var enemy in data.Enemies.OrderBy(e => e.Id, StringComparer.Ordinal))
        {
            var listed = Listed("enemies", enemy.Id);
            if (listed is null)
            {
                Missing("enemy", enemy.Id, enemy.Name);
            }

            // By the name, so that the same enemy looks the same every time the pages are opened.
            var look = Copy(listed ?? (spareEnemies.Count > 0 ? spareEnemies[Pick(enemy.Id, spareEnemies.Count)] : null));
            look["label"] ??= enemy.Name;
            look["about"] ??= enemy.About;
            look["boss"] = enemy.Tags.Contains(Core.UnitTag.Boss);
            enemies[enemy.Id] = look;
        }

        var groups = new JsonObject();
        foreach (var preset in data.Stage.Presets)
        {
            var listed = Listed("groups", preset.Id);
            if (listed is null)
            {
                Missing("group", preset.Id, preset.Id);
            }

            var look = Copy(listed);
            look["hint"] ??= "";
            groups[preset.Id] = look;
        }

        var companions = new JsonObject();
        foreach (var type in data.Companions.Types.OrderBy(t => t.Id, StringComparer.Ordinal))
        {
            var listed = Listed("companions", type.Id);
            if (listed is null)
            {
                Missing("companion", type.Id, type.Name);
            }

            var look = Copy(listed);
            look["name"] ??= type.Name;
            companions[type.Id] = look;
        }

        var weapons = new JsonObject();
        // Those only drawn, such as what an enemy holds, come with their looks.
        foreach (var (id, look) in file["weapons"] as JsonObject ?? new JsonObject())
        {
            if (look is JsonObject one)
            {
                weapons[id] = Copy(one);
            }
        }

        foreach (var weapon in data.Weapons.OrderBy(w => w.Id, StringComparer.Ordinal))
        {
            if (weapons[weapon.Id] is not null)
            {
                continue;
            }

            Missing("weapon", weapon.Id, weapon.Name);
            // One drawn like the common weapon of its kind.
            weapons[weapon.Id] = Copy((spare["weapons"] as JsonObject)?[weapon.Group] as JsonObject);
        }

        var classes = Classes(file["classes"] as JsonObject, data, Missing);

        return new JsonObject
        {
            ["enemies"] = enemies,
            // For what a fight kept from before names that the data no longer has.
            ["unknownEnemy"] = Copy(spareEnemies.FirstOrDefault()),
            ["groups"] = groups,
            ["companions"] = companions,
            ["weapons"] = weapons,
            ["classes"] = classes,
            ["friendlySkills"] = Strings(data.Enemies.SelectMany(e => e.Skills)
                .Where(s => s.Targeting?.Affects == Core.Affects.Allies).Select(s => s.Id)),
            // What there is, so that a page can leave out what refers to something that is not there any more.
            ["known"] = new JsonObject
            {
                ["enemies"] = Strings(data.Enemies.Select(e => e.Id)),
                ["groups"] = Strings(data.Stage.Presets.Select(p => p.Id)),
                ["companions"] = Strings(data.Companions.Types.Select(t => t.Id)),
                ["weapons"] = Strings(data.Weapons.Select(w => w.Id)),
                ["items"] = Strings(data.Items.Items.Select(i => i.Id)),
                ["skills"] = Strings(data.Skills.Select(s => s.Id)),
            },
            ["missing"] = missing,
            ["problem"] = problem,
        };
    }

    // The order of a class's colour on the charts is written in the file; one that says none takes the next free.
    private static JsonObject Classes(JsonObject? file, GameData data, Action<string, string, string> missing)
    {
        var ids = data.Skills.SelectMany(s => s.Classes).Select(c => c.Class).Distinct().OrderBy(c => c)
            .Select(c => c.ToString()).ToList();
        var taken = ids.Select(id => Slot(file?[id])).OfType<int>().ToHashSet();
        var classes = new JsonObject();
        var next = 1;
        foreach (var id in ids)
        {
            var listed = file?[id] as JsonObject;
            var look = Copy(listed);
            look["name"] ??= id;
            if (Slot(look) is null)
            {
                missing("class", id, id);
                while (taken.Contains(next))
                {
                    next++;
                }

                look["chart"] = next;
                taken.Add(next);
            }

            classes[id] = look;
        }

        return classes;

        static int? Slot(JsonNode? look) =>
            look is JsonObject o && o["chart"] is JsonValue v && v.TryGetValue<int>(out var slot) ? slot : null;
    }

    private static (JsonObject File, string? Problem) Read(IContentSource content)
    {
        try
        {
            if (!content.Has(Key))
            {
                return (new JsonObject(), $"ไม่มีไฟล์ {Key}");
            }

            return JsonNode.Parse(content.Read(Key).Text) is JsonObject file
                ? (file, null)
                : (new JsonObject(), $"{Key} ต้องเป็น object");
        }
        catch (Exception e) when (e is JsonException or ContentUnreadableException)
        {
            // A file that cannot be read must not stop the pages.
            return (new JsonObject(), $"อ่าน {Key} ไม่ได้: {e.Message}");
        }
    }

    private static JsonObject Copy(JsonObject? from) => from?.DeepClone() as JsonObject ?? new JsonObject();

    private static JsonArray Strings(IEnumerable<string> values) =>
        new(values.Distinct().OrderBy(v => v, StringComparer.Ordinal).Select(v => (JsonNode)v).ToArray());

    // Not string.GetHashCode, which differs from one run of the program to the next.
    private static int Pick(string id, int count) =>
        (int)(id.Aggregate(2166136261u, (hash, letter) => unchecked((hash ^ letter) * 16777619u)) % (uint)count);
}
