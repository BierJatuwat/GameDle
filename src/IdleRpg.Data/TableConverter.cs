using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;

namespace IdleRpg.Data;

/// <summary>
/// Turns the game data into tables. Every document has to be one this knows: a new kind of data is an error
/// here until it has a table, so none is left behind without a word.
/// </summary>
public static class TableConverter
{
    /// <summary>Folders of the data folder that the game never reads: what is beside it, or only says how to draw it.</summary>
    public static IReadOnlyList<string> Authoring { get; } = new[] { "drafts/", "history/", "definitions/looks/", "definitions/glossary/" };

    // Documents that are one object of settings, kept whole.
    private static readonly string[] Settings =
    {
        "content/stages/route.json",
        "definitions/character/capacity.json",
        "definitions/character/class-base-stats.json",
        "definitions/character/class-tiers.json",
        "definitions/character/companions.json",
        "definitions/character/progression.json",
        "definitions/character/stats.json",
        "definitions/engine/combat.json",
        "definitions/items/rolls.json",
        "definitions/shared/tags.json",
        "definitions/stages/stage-config.json",
    };

    private static readonly Dictionary<string, string> Lists = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["definitions/character/weapons.json"] = "weapons",
        ["definitions/items/groups.json"] = "item_groups",
        ["definitions/items/items.json"] = "items",
        ["definitions/items/kinds.json"] = "item_kinds",
        ["definitions/items/sets.json"] = "item_sets",
        ["definitions/items/skills.json"] = "skills",
        ["definitions/items/slots.json"] = "item_slots",
        ["definitions/items/tiers.json"] = "item_tiers",
        ["definitions/shared/events.json"] = "events",
        ["definitions/shared/retired-ids.json"] = "retired_ids",
        ["definitions/stages/enemies.json"] = "enemies",
    };

    /// <exception cref="GameDataException">
    /// A document no table takes, or one that cannot be written as columns: the same error loading it gives.
    /// </exception>
    public static ContentTables Convert(IContentSource source)
    {
        var tables = new ContentTables(ContentVersion.Of(source));
        var version = tables.ContentVersion;
        var balance = new Dictionary<(string Id, string Param), int?>();
        var all = source.Keys("").Where(k => k != StableIds.LockKey && !k.EndsWith(".md", StringComparison.Ordinal))
            .ToList();
        // Drafts, editing history, how things look and the glossary are beside the data, not part of it: carried whole.
        var keys = all.Where(k => !Authoring.Any(folder => k.StartsWith(folder, StringComparison.Ordinal))).ToList();
        foreach (var key in all.Except(keys))
        {
            try
            {
                using var kept = JsonDocument.Parse(source.Read(key).Text);
                tables["documents"].Add(version, key, "object", ContentVersion.Canonical(kept.RootElement));
            }
            catch (JsonException e)
            {
                throw Error(key.Substring(key.LastIndexOf('/') + 1), e.Message);
            }
        }

        // The numbers first: a column may hold one that its definition only names.
        foreach (var key in keys.Where(IsBalance))
        {
            Balance(tables, source, key, balance);
        }

        foreach (var key in keys.Where(k => !IsBalance(k)))
        {
            var table = TableOf(key, out var shape)
                ?? (shape == "object" ? null : throw Unknown(key));
            var text = source.Read(key).Text;
            JsonDocument document;
            try
            {
                document = JsonDocument.Parse(text);
            }
            catch (JsonException e)
            {
                throw Error(key.Substring(key.LastIndexOf('/') + 1), e.Message);
            }

            using (document)
            {
                var root = document.RootElement;
                // Something that is not the shape it should be is kept whole, for the loader to complain of.
                var fits = shape == "entity" ? root.ValueKind == JsonValueKind.Object
                    : shape == "list" && root.ValueKind == JsonValueKind.Array && root.GetArrayLength() >= 0
                        && root.EnumerateArray().All(e => e.ValueKind == JsonValueKind.Object);
                if (!fits)
                {
                    tables["documents"].Add(version, key, "object", ContentVersion.Canonical(root));
                    if (key == "definitions/shared/tags.json")
                    {
                        foreach (var tag in Objects(root, "tags"))
                        {
                            tables["tags"].Add(version, String(tag, "id"), String(tag, "axis"), String(tag, "name"));
                        }
                    }
                    else if (key == "definitions/character/companions.json")
                    {
                        foreach (var one in Objects(root, "types"))
                        {
                            tables["companions"].Add(version, String(one, "id"), String(one, "name"));
                        }
                    }

                    continue;
                }

                tables["documents"].Add(version, key, shape, null);
                var entries = shape == "list" ? root.EnumerateArray().ToList() : new List<JsonElement> { root };
                for (var i = 0; i < entries.Count; i++)
                {
                    Add(tables, table!, key, i, entries[i], balance);
                }
            }
        }

        return tables;
    }

    private static bool IsBalance(string key) =>
        key.StartsWith("balance/", StringComparison.Ordinal) && key.EndsWith(".csv", StringComparison.Ordinal);

    private static string? TableOf(string key, out string shape)
    {
        shape = "object";
        if (Settings.Contains(key))
        {
            return null;
        }

        var folder = key.Substring(0, Math.Max(0, key.LastIndexOf('/')));
        var table = !key.EndsWith(".json", StringComparison.Ordinal) ? null
            : folder == "content/stages/encounters" ? "encounters"
            : folder == "content/stages/campaigns" ? "campaigns"
            : folder == "definitions/character/skills" ? "skills"
            : folder == "definitions/character/builds" ? "builds"
            : Lists.TryGetValue(key, out var listed) ? listed
            : null;
        shape = table == null ? "" : folder.StartsWith("content/", StringComparison.Ordinal) ? "entity" : "list";
        return table;
    }

    private static void Balance(
        ContentTables tables, IContentSource source, string key, Dictionary<(string, string), int?> found)
    {
        // The loader's own reading says whether every line can be a row.
        var errors = new List<DataError>();
        _ = new BalanceTable(source, new[] { key }, errors);
        if (errors.Count > 0)
        {
            throw new GameDataException(errors);
        }

        tables["documents"].Add(tables.ContentVersion, key, "balance", null);
        var position = 0;
        foreach (var line in source.Read(key).Text.Split('\n').Skip(1).Where(l => l.Trim().Length > 0))
        {
            var cells = line.Split(',').Select(c => c.Trim()).ToArray();
            var value = Whole(cells[2]);
            tables["balance_numbers"].Add(
                tables.ContentVersion, key, position++, cells[0], cells[1], value, Whole(cells[3]), cells[4]);
            found[(cells[0], cells[1])] = value;
        }
    }

    private static int? Whole(string text) =>
        text.Length == 0 ? (int?)null : int.Parse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);

    private static void Add(
        ContentTables tables, string name, string key, int position, JsonElement entry,
        Dictionary<(string, string), int?> balance)
    {
        var version = tables.ContentVersion;
        var id = String(entry, "id");
        object?[] own = name switch
        {
            "skills" => new object?[]
            {
                String(entry, "name"), String(entry, "kind"), String(entry, "category"), Int(entry, "maxLevel"),
            },
            "items" => new object?[]
            {
                String(entry, "name"), String(entry, "kind"), String(entry, "slot"), String(entry, "weapon"),
                String(entry, "set"),
            },
            "item_slots" => new object?[] { String(entry, "name"), Int(entry, "positions") },
            "item_tiers" => new object?[] { Int(entry, "rows"), Int(entry, "chanceBp") },
            "item_groups" => new object?[] { String(entry, "name"), Int(entry, "weight") },
            "weapons" => new object?[]
            {
                String(entry, "name"), String(entry, "group"), Bool(entry, "twoHanded"), Bool(entry, "itemOnly"),
            },
            "enemies" => new object?[] { String(entry, "name"), String(entry, "behavior") },
            "events" => new object?[] { String(entry, "name"), String(entry, "view") },
            "retired_ids" => new object?[]
            {
                String(entry, "kind"), String(entry, "reason"), String(entry, "replacement"),
            },
            "builds" => Array.Empty<object?>(),
            "campaigns" => new object?[]
            {
                String(entry, "name"), String(entry, "status"), String(entry, "author"),
            },
            _ => new object?[] { String(entry, "name") },
        };
        tables[name].Add(new object?[] { version, key, position, id }
            .Concat(own).Append(ContentVersion.Canonical(entry)).ToArray());

        switch (name)
        {
            case "skills":
                foreach (var one in Objects(entry, "classes"))
                {
                    tables["skill_classes"].Add(version, id, String(one, "class"), Int(one, "unlockLevel"));
                }

                foreach (var tag in Strings(entry, "tags"))
                {
                    tables["skill_tags"].Add(version, id, tag);
                }

                break;
            case "items":
                if (entry.TryGetProperty("requires", out var requires) && requires.ValueKind == JsonValueKind.Object)
                {
                    foreach (var stat in requires.EnumerateObject())
                    {
                        var param = stat.Value.ValueKind == JsonValueKind.Object ? String(stat.Value, "$bal") : null;
                        var value = param != null && balance.TryGetValue((id ?? "", param), out var found) ? found
                            : stat.Value.ValueKind == JsonValueKind.Number && stat.Value.TryGetInt32(out var n) ? n
                            : (int?)null;
                        tables["item_requirements"].Add(version, id, stat.Name, value);
                    }
                }

                foreach (var row in Objects(entry, "rows"))
                {
                    tables["item_rows"].Add(version, id, String(row, "id"), String(row, "group"));
                }

                var skills = new SortedSet<string>(StringComparer.Ordinal);
                var tags = new SortedSet<string>(StringComparer.Ordinal);
                Mentions(entry, false, skills, tags);
                foreach (var skill in skills)
                {
                    tables["item_skills"].Add(version, id, skill);
                }

                foreach (var tag in tags)
                {
                    tables["item_tags"].Add(version, id, tag);
                }

                break;
            case "item_sets":
                foreach (var piece in Strings(entry, "pieces"))
                {
                    tables["item_set_pieces"].Add(version, id, piece);
                }

                break;
            case "enemies":
                foreach (var tag in Strings(entry, "tags"))
                {
                    tables["enemy_tags"].Add(version, id, tag);
                }

                break;
        }
    }

    // The skills an item names and the tags it looks for, however deep in its effects.
    private static void Mentions(JsonElement node, bool tagged, ISet<string> skills, ISet<string> tags)
    {
        if (node.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in node.EnumerateObject())
            {
                if (property.Name == "skill" && property.Value.ValueKind == JsonValueKind.String)
                {
                    skills.Add(property.Value.GetString()!);
                }

                Mentions(property.Value, tagged || property.Name == "filter" || property.Name == "tags", skills, tags);
            }
        }
        else if (node.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in node.EnumerateArray())
            {
                Mentions(item, tagged, skills, tags);
            }
        }
        else if (tagged && node.ValueKind == JsonValueKind.String)
        {
            // "element:fire" and "fire" are the same tag.
            var text = node.GetString()!;
            tags.Add(text.Substring(text.IndexOf(':') + 1));
        }
    }

    private static string? String(JsonElement o, string name) =>
        o.ValueKind == JsonValueKind.Object && o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString()
            : null;

    private static int? Int(JsonElement o, string name) =>
        o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n)
            ? n
            : (int?)null;

    private static bool Bool(JsonElement o, string name) =>
        o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    private static IEnumerable<JsonElement> Objects(JsonElement o, string name) =>
        o.ValueKind == JsonValueKind.Object && o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.Object)
            : Enumerable.Empty<JsonElement>();

    private static IEnumerable<string> Strings(JsonElement o, string name) =>
        o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!)
            : Enumerable.Empty<string>();

    private static GameDataException Unknown(string key) =>
        Error(key, "no table takes this document; add it to TableConverter and docs/shared/11-database-plan.md");

    private static GameDataException Error(string file, string message) =>
        new GameDataException(new List<DataError> { new DataError(file, "", "", message) });
}
