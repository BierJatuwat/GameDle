using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using IdleRpg.Core;
using IdleRpg.Data.Parsing;

namespace IdleRpg.Data;

/// <summary>Everything the game loads from data/. Immutable.</summary>
public sealed class GameData
{
    private GameData(
        IReadOnlyList<SkillDef> skills, IReadOnlyList<EnemyDef> enemies,
        StageConfig stage, CombatConfig combat, ClassBaseStats classStats, ClassTiers classTiers,
        CompanionRules companions, StatConfig stats, IReadOnlyList<WeaponDef> weapons,
        ItemCatalog items, IReadOnlyList<SkillDef> itemSkills)
    {
        Items = items;
        ItemSkills = itemSkills;
        Weapons = weapons;
        Companions = companions;
        Stats = stats;
        Skills = skills;
        Enemies = enemies;
        Stage = stage;
        Combat = combat;
        ClassStats = classStats;
        ClassTiers = classTiers;
    }

    /// <summary>In file order.</summary>
    public IReadOnlyList<SkillDef> Skills { get; }

    /// <summary>In file order.</summary>
    public IReadOnlyList<EnemyDef> Enemies { get; }

    public StageConfig Stage { get; }

    public CombatConfig Combat { get; }

    public ClassBaseStats ClassStats { get; }

    public ClassTiers ClassTiers { get; }

    public CompanionRules Companions { get; }

    public StatConfig Stats { get; }

    /// <summary>What a build can hold besides its class's own weapon, in file order.</summary>
    public IReadOnlyList<WeaponDef> Weapons { get; }

    public CapacityConfig Capacity => Combat.Capacity;

    /// <summary>Empty when the data has no items.</summary>
    public ItemCatalog Items { get; }

    /// <summary>Skills only items give, apart from Skills so that no class or tool picks them.</summary>
    public IReadOnlyList<SkillDef> ItemSkills { get; }

    private const string Definitions = "definitions";

    private const string Balance = "balance";

    // Every other CSV under balance/character holds skill numbers.
    private static readonly string[] CharacterTables = { "class-stats.csv", "class-tiers.csv", "companions.csv", "stats.csv", "capacity.csv", "weapons.csv" };

    /// <summary>
    /// Loads the data directory: definitions/ says what things do, balance/ holds their numbers.
    /// Throws with every problem found, not just the first.
    /// </summary>
    /// <param name="rules">Item rules besides the built-in ones, whose handlers the caller registers.</param>
    public static GameData Load(string path, IReadOnlyList<RuleDef>? rules = null)
    {
        var errors = new List<DataError>();
        var read = new HashSet<string>(StringComparer.Ordinal);

        BalanceTable Table(params string[] files)
        {
            read.UnionWith(files);
            return new BalanceTable(path, files, errors);
        }

        T? Parse<T>(
            string file, Func<JsonContext, JsonElement, T?> parse, BalanceTable table, Func<JsonNode?> definition)
            where T : class
        {
            var node = definition();
            if (node == null)
            {
                return null;
            }

            var resolved = table.Resolve(node, file);
            table.ReportUnused();
            using var document = JsonDocument.Parse(resolved!.ToJsonString());
            return parse(new JsonContext(file, errors), document.RootElement);
        }

        JsonNode? Json(string relative)
        {
            try
            {
                return JsonNode.Parse(File.ReadAllText(Path.Combine(path, Definitions, relative)));
            }
            catch (Exception e) when (e is IOException || e is JsonException || e is UnauthorizedAccessException)
            {
                errors.Add(new DataError(Path.GetFileName(relative), "", "", e.Message));
                return null;
            }
        }

        var skillTables = CsvFiles(path, Balance + "/character")
            .Where(f => !CharacterTables.Contains(Path.GetFileName(f)))
            .ToArray();
        var skills = Parse(
            "skills.json", SkillParser.ParseSkills, Table(skillTables), () => ReadSkills(path, errors));
        var enemies = Parse(
            "enemies.json", EnemyParser.ParseEnemies, Table("balance/stages/enemies.csv"),
            () => Json("stages/enemies.json"));
        var stage = Parse(
            "stage-config.json", ConfigParser.ParseStage, Table("balance/stages/stages.csv"),
            () => Json("stages/stage-config.json"));
        var combat = Parse(
            "combat-config.json", ConfigParser.ParseCombat, Table("balance/engine/combat.csv"),
            () => Merge(Json("engine/combat.json"), Json("character/progression.json")));
        var classStats = Parse(
            "class-base-stats.json", ConfigParser.ParseClassStats, Table("balance/character/class-stats.csv"),
            () => Json("character/class-base-stats.json"));
        var classTiers = Parse(
            "class-tiers.json", ConfigParser.ParseClassTiers, Table("balance/character/class-tiers.csv"),
            () => Json("character/class-tiers.json"));
        var companions = Parse(
            "companions.json", CompanionParser.Parse, Table("balance/character/companions.csv"),
            () => Json("character/companions.json"));

        var stats = Parse(
            "stats.json", ConfigParser.ParseStats, Table("balance/character/stats.csv"),
            () => Json("character/stats.json"));

        var capacity = Parse(
            "capacity.json", ConfigParser.ParseCapacity, Table("balance/character/capacity.csv"),
            () => Json("character/capacity.json"));

        var weapons = Parse(
            "weapons.json", WeaponParser.Parse, Table("balance/character/weapons.csv"),
            () => Json("character/weapons.json"));

        T? Shared<T>(string file, Func<JsonContext, JsonElement, T?> parse)
            where T : class
        {
            var node = Json("shared/" + file);
            if (node == null)
            {
                return null;
            }

            using var document = JsonDocument.Parse(node.ToJsonString());
            return parse(new JsonContext(file, errors), document.RootElement);
        }

        var tags = Shared("tags.json", TagParser.ParseTags);
        var events = Shared("events.json", TagParser.ParseEvents);

        // Items are read after the skills are settled; their numbers are claimed here.
        var hasItems = Directory.Exists(Path.Combine(path, Definitions, "items"))
            && Directory.GetFiles(Path.Combine(path, Definitions, "items"), "*.json").Length > 0;
        var itemTables = Table(CsvFiles(path, Balance + "/items"));

        foreach (var stray in CsvFiles(path, Balance).Where(f => !read.Contains(f)))
        {
            errors.Add(new DataError(stray, "", "", "nothing reads this balance file"));
        }

        Validator.Validate(skills, enemies, stage, errors);
        Validator.ValidateTiers(classTiers, errors);
        Validator.ValidateWeapons(weapons, errors);
        Validator.ValidateForms(skills, weapons, errors);
        Validator.ValidateTags(tags, skills, weapons, errors, enemies, companions, events);

        if (errors.Count > 0)
        {
            throw new GameDataException(errors);
        }

        combat = combat! with { Capacity = capacity!, Tags = tags!, Events = events! };
        // The one place that says a damaging skill of no element is untyped.
        skills = skills!.Select(s => s with { Tags = Typed(s.Tags, s.Category, s.Effects, tags!) }).ToList().AsReadOnly();
        enemies = enemies!
            .Select(e => e with
            {
                Skills = e.Skills.Select(k => k with { Tags = Typed(k.Tags, k.Category, k.Effects, tags!) })
                    .ToList().AsReadOnly(),
            })
            .ToList().AsReadOnly();
        companions = companions! with
        {
            Types = companions.Types
                .Select(c => c with
                {
                    Skills = c.Skills.Select(k => k with { Tags = Typed(k.Tags, k.Category, k.Effects, tags!) })
                        .ToList().AsReadOnly(),
                })
                .ToList().AsReadOnly(),
        };

        var items = ItemCatalog.Empty with { Weapons = weapons! };
        IReadOnlyList<SkillDef> itemSkills = Array.Empty<SkillDef>();
        if (hasItems)
        {
            (items, itemSkills) = ReadItems(
                path, itemTables, skills, weapons!, rules == null ? ItemRules.Known : ItemRules.Known.Concat(rules).ToList(),
                errors, typed => Typed(typed.Tags, typed.Category, typed.Effects, tags!));
            Validator.ValidateItems(items, itemSkills, skills, tags!, events!, errors);
            if (errors.Count > 0)
            {
                throw new GameDataException(errors);
            }
        }

        return new GameData(
            skills, enemies, stage!, combat!, classStats!, classTiers!, companions, stats!, weapons!, items, itemSkills);
    }

    // The files of definitions/items, each one a part of one object.
    private static (ItemCatalog, IReadOnlyList<SkillDef>) ReadItems(
        string path, BalanceTable table, IReadOnlyList<SkillDef> skills, IReadOnlyList<WeaponDef> weapons,
        IReadOnlyList<RuleDef> rules, List<DataError> errors, Func<SkillDef, IReadOnlyList<string>> typed)
    {
        var directory = Path.Combine(path, Definitions, "items");
        JsonNode Part(string name, Func<JsonNode> missing)
        {
            var file = Path.Combine(directory, name);
            if (!File.Exists(file))
            {
                return missing();
            }

            try
            {
                return JsonNode.Parse(File.ReadAllText(file)) ?? missing();
            }
            catch (Exception e) when (e is IOException || e is JsonException || e is UnauthorizedAccessException)
            {
                errors.Add(new DataError(name, "", "", e.Message));
                return missing();
            }
        }

        JsonArray List(string name) => Part(name, () => new JsonArray()) as JsonArray ?? new JsonArray();

        static IEnumerable<System.Text.Json.Nodes.JsonObject> Objects(JsonNode? list) =>
            (list as JsonArray)?.OfType<System.Text.Json.Nodes.JsonObject>()
                ?? Enumerable.Empty<System.Text.Json.Nodes.JsonObject>();

        // Each balance line is found by an id: give every holder of numbers one of its own.
        var items = List("items.json");
        foreach (var item in Objects(items))
        {
            foreach (var row in Objects(item["rows"]))
            {
                row["id"] = item["id"]?.ToString() + "/" + row["id"]?.ToString();
            }
        }

        var sets = List("sets.json");
        foreach (var set in Objects(sets))
        {
            foreach (var bonus in Objects(set["bonuses"]))
            {
                bonus["$id"] = set["id"]?.ToString();
            }
        }

        var tiers = List("tiers.json");
        foreach (var tier in Objects(tiers))
        {
            tier["$id"] = "tier" + tier["rows"]?.ToString();
        }

        var rolls = Part("rolls.json", () => new System.Text.Json.Nodes.JsonObject());
        if (rolls is System.Text.Json.Nodes.JsonObject rollRules)
        {
            rollRules["$id"] = "rolls";
        }

        var definitionSkills = new JsonArray();
        foreach (var skill in Objects(List("skills.json")).ToList())
        {
            var copy = (System.Text.Json.Nodes.JsonObject)JsonNode.Parse(skill.ToJsonString())!;
            copy["classes"] = new JsonArray();
            definitionSkills.Add(copy);
        }

        var all = new System.Text.Json.Nodes.JsonObject
        {
            ["slots"] = List("slots.json"),
            ["kinds"] = List("kinds.json"),
            ["tiers"] = tiers,
            ["groups"] = List("groups.json"),
            ["rolls"] = rolls,
            ["items"] = items,
            ["sets"] = sets,
        };
        var resolvedSkills = table.Resolve(definitionSkills, "skills.json")!;
        var resolved = table.Resolve(all, "items.json")!;
        table.ReportUnused();

        var context = new JsonContext("items/skills.json", errors) { Classless = true };
        context.Skills = id => skills.FirstOrDefault(s => s.Id == id);
        using var skillDocument = JsonDocument.Parse(resolvedSkills.ToJsonString());
        var itemSkills = SkillParser.ParseSkills(context, skillDocument.RootElement)
            .Select(s => s with { Tags = typed(s) })
            .ToList()
            .AsReadOnly();

        SkillDef? Own(string id) => itemSkills.FirstOrDefault(s => s.Id == id);
        var itemContext = new JsonContext("items.json", errors)
        {
            Skills = id => Own(id) ?? skills.FirstOrDefault(s => s.Id == id),
            ItemSkills = Own,
            Rules = rules,
        };
        using var document = JsonDocument.Parse(resolved.ToJsonString());
        return (ItemParser.Parse(itemContext, document.RootElement, weapons), itemSkills);
    }

    private static IReadOnlyList<string> Typed(
        IReadOnlyList<string> written, SkillCategory? category, IReadOnlyList<EffectDef> effects, TagRegistry tags)
    {
        var damaging = category is SkillCategory.SingleDamage or SkillCategory.AoeDamage or SkillCategory.Finisher
            || Damages(effects);
        return !damaging || written.Any(t => tags.Written(t) is var i && i >= 0 && tags.Tags[i].Axis == "element")
            ? written
            : written.Append("untyped").ToList().AsReadOnly();
    }

    private static bool Damages(IReadOnlyList<EffectDef> effects) => effects.Any(e => e switch
    {
        DamageEffect => true,
        OverTimeEffect o => o.Kind == OverTimeKind.Damage,
        AreaEffect a => Damages(a.Effects),
        TriggerEffect t => Damages(t.Effects),
        _ => false,
    });

    private static string[] CsvFiles(string root, string directory)
    {
        var full = Path.Combine(root, directory);
        return Directory.Exists(full)
            ? Directory.GetFiles(full, "*.csv", SearchOption.AllDirectories)
                .Select(f => directory + f.Substring(full.Length).Replace('\\', '/'))
                .OrderBy(f => f, StringComparer.Ordinal)
                .ToArray()
            : Array.Empty<string>();
    }

    // One file per class. "order" puts the skills back in one list; it is not part of a skill.
    private static JsonNode? ReadSkills(string root, List<DataError> errors)
    {
        var directory = Path.Combine(root, Definitions, "character", "skills");
        var found = new List<(int Order, string Id, JsonNode Skill)>();
        try
        {
            foreach (var file in Directory.GetFiles(directory, "*.json").OrderBy(f => f, StringComparer.Ordinal))
            {
                var name = Path.GetFileName(file);
                if (!(JsonNode.Parse(File.ReadAllText(file)) is JsonArray list))
                {
                    errors.Add(new DataError(name, "", "", "must be a list of skills"));
                    continue;
                }

                while (list.Count > 0)
                {
                    var node = list[0]!;
                    list.RemoveAt(0);
                    var order = 0;
                    var id = "";
                    if (node is System.Text.Json.Nodes.JsonObject skill)
                    {
                        id = skill["id"]?.ToString() ?? "";
                        if (skill["order"] is JsonValue value && value.TryGetValue<int>(out var number))
                        {
                            order = number;
                            skill.Remove("order");
                        }
                        else
                        {
                            errors.Add(new DataError(name, id, "order", "needs a whole number"));
                        }
                    }

                    found.Add((order, id, node));
                }
            }
        }
        catch (Exception e) when (e is IOException || e is JsonException || e is UnauthorizedAccessException)
        {
            errors.Add(new DataError("skills.json", "", "", e.Message));
            return null;
        }

        return new JsonArray(found
            .OrderBy(s => s.Order)
            .ThenBy(s => s.Id, StringComparer.Ordinal)
            .Select(s => (JsonNode?)s.Skill)
            .ToArray());
    }

    private static JsonNode? Merge(JsonNode? first, JsonNode? second)
    {
        if (!(first is System.Text.Json.Nodes.JsonObject a) || !(second is System.Text.Json.Nodes.JsonObject b))
        {
            return null;
        }

        foreach (var property in b.ToList())
        {
            b.Remove(property.Key);
            a[property.Key] = property.Value;
        }

        return a;
    }
}
