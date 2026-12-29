using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using IdleRpg.Core;
using IdleRpg.Data.Parsing;

namespace IdleRpg.Data;

/// <summary>
/// A player's build as JSON (docs/character/03 section 9). Reading checks only the shape; whether the build
/// is allowed is BuildValidator's job.
/// </summary>
public static class BuildJson
{
    private const string File = "build.json";

    public static CharacterBuild Read(string json)
    {
        var errors = new List<DataError>();
        CharacterBuild? build = null;
        try
        {
            using var document = JsonDocument.Parse(BuildFormat.ToCurrent(json, File));
            var root = JsonObject.From(new JsonContext(File, errors), document.RootElement, "", "");
            if (root != null)
            {
                build = Parse(root);
                root.Finish();
            }
        }
        catch (JsonException e)
        {
            errors.Add(new DataError(File, "", "", e.Message));
        }

        if (errors.Count > 0)
        {
            throw new GameDataException(errors);
        }

        return build!;
    }

    public static string Write(CharacterBuild build)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            json.WriteStartObject();
            json.WriteNumber("formatVersion", BuildFormat.Current);
            json.WriteString("name", build.Name);
            var unknown = 0;
            Strings(json, "classHistory", build.ClassLevels.Select(c =>
                Enum.IsDefined(typeof(ClassId), c) ? c.ToString() : build.UnknownClasses[unknown++]));
            json.WriteNumber("currentJobLevel", build.CurrentJobLevel);
            // A build that never touched stats is written as it always was.
            if (build.CharacterLevel != 1 || build.Stats != StatAllocation.None)
            {
                json.WriteNumber("characterLevel", build.CharacterLevel);
                json.WriteStartObject("stats");
                foreach (StatId stat in Enum.GetValues(typeof(StatId)))
                {
                    json.WriteNumber(Camel(stat.ToString()), build.Stats.Of(stat));
                }

                json.WriteEndObject();
            }

            if (build.SpentPoints is { } spent)
            {
                json.WriteStartArray("spentPoints");
                foreach (var point in spent)
                {
                    json.WriteStartObject();
                    json.WriteString("skill", point.SkillId);
                    json.WriteString("from", point.From.ToString());
                    json.WriteNumber("points", point.Points);
                    json.WriteEndObject();
                }

                json.WriteEndArray();
            }
            else
            {
                json.WriteStartArray("skills");
                foreach (var skill in build.SkillLevels)
                {
                    json.WriteStartObject();
                    json.WriteString("skill", skill.SkillId);
                    json.WriteNumber("level", skill.Level);
                    json.WriteEndObject();
                }

                json.WriteEndArray();
            }

            json.WriteStartObject("awakeChoices");
            foreach (var choice in build.AwakeChoices.OrderBy(c => c.Key, StringComparer.Ordinal))
            {
                json.WriteNumber(choice.Key, choice.Value);
            }

            json.WriteEndObject();
            json.WriteStartObject("subclasses");
            foreach (var picked in build.Subclasses.OrderBy(s => s.Key))
            {
                Strings(json, picked.Key.ToString(), picked.Value);
            }

            json.WriteEndObject();
            if (build.GaugeUses is { } uses)
            {
                Strings(json, "gaugeUses", uses.Select(u => u.UseId));
            }

            if (build.MagicalSecrets.Count > 0)
            {
                Strings(json, "magicalSecrets", build.MagicalSecrets);
            }

            if (build.Companion is { } companion)
            {
                json.WriteStartObject("companion");
                json.WriteString("type", companion.Type);
                Strings(json, "skills", companion.Skills);
                if (companion.StartCell is { } at)
                {
                    json.WriteStartObject("startCell");
                    json.WriteNumber("col", at.Col);
                    json.WriteNumber("row", at.Row);
                    json.WriteEndObject();
                }

                json.WriteEndObject();
            }

            Strings(json, "loadout", build.Loadout.Select(l => l.SkillId));
            if (build.Loadout.Any(l => l.Rank != null))
            {
                json.WriteStartObject("ranks");
                foreach (var entry in build.Loadout.Where(l => l.Rank != null))
                {
                    json.WriteNumber(entry.SkillId, entry.Rank!.Value);
                }

                json.WriteEndObject();
            }

            json.WriteStartObject("conditions");
            var conditions = build.Loadout.Select(l => (Id: l.SkillId, l.Conditions))
                .Concat((build.GaugeUses ?? Array.Empty<GaugeUseChoice>())
                    .Select(u => (Id: u.UseId, Conditions: u.Condition)));
            foreach (var (id, condition) in conditions)
            {
                if (condition != null)
                {
                    Condition(json, id, condition);
                }
            }

            foreach (var song in build.SongConditions.OrderBy(s => s.Key, StringComparer.Ordinal))
            {
                Condition(json, song.Key, song.Value);
            }

            json.WriteEndObject();
            if (build.Behavior is { } behavior)
            {
                json.WriteString("behavior", Camel(behavior.ToString()));
            }

            if (build.Weapon is { } weapon)
            {
                json.WriteString("weapon", weapon);
            }

            if (build.Element is { } element)
            {
                json.WriteString("element", element);
            }

            if (build.Equipment.Count > 0)
            {
                Equipment(json, build.Equipment);
            }

            if (build.StartCell is { } cell)
            {
                json.WriteStartObject("startCell");
                json.WriteNumber("col", cell.Col);
                json.WriteNumber("row", cell.Row);
                json.WriteEndObject();
            }

            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void Equipment(Utf8JsonWriter json, IReadOnlyDictionary<string, ItemInstance> worn)
    {
        json.WriteStartObject("equipment");
        foreach (var pair in worn.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            var item = pair.Value;
            json.WriteStartObject(pair.Key);
            json.WriteNumber("formatVersion", item.FormatVersion);
            json.WriteString("uid", item.Uid);
            json.WriteString("item", item.DefId);
            json.WriteNumber("tier", item.Tier);
            json.WriteStartArray("base");
            foreach (var position in item.Base)
            {
                json.WriteNumberValue(position);
            }

            json.WriteEndArray();
            json.WriteStartArray("rows");
            foreach (var row in item.Rows)
            {
                json.WriteStartObject();
                json.WriteString("row", row.RowId);
                json.WriteNumber("position", row.Position);
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteStartArray("extras");
            foreach (var extra in item.Extras)
            {
                json.WriteStartObject();
                json.WriteString("source", extra.Source);
                json.WritePropertyName("effect");
                using (var effect = JsonDocument.Parse(extra.Json))
                {
                    effect.RootElement.WriteTo(json);
                }

                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        json.WriteEndObject();
    }

    private static IReadOnlyDictionary<string, ItemInstance> Equipment(JsonObject owner)
    {
        var worn = new Dictionary<string, ItemInstance>(StringComparer.Ordinal);
        if (!owner.Has("equipment") || owner.Object("equipment") is not { } all)
        {
            return worn;
        }

        foreach (var key in all.FieldNames())
        {
            if (all.Object(key) is not { } o)
            {
                continue;
            }

            var version = o.Int("formatVersion");
            if (version != ItemInstance.CurrentFormat)
            {
                o.Error("formatVersion", $"this game reads format {ItemInstance.CurrentFormat}");
            }

            worn[key] = new ItemInstance(o.String("uid"), o.String("item"))
            {
                FormatVersion = version,
                Tier = o.Int("tier"),
                Base = o.IntList("base"),
                Rows = o.Objects("rows", r => new ItemRowRoll(r.String("row"), r.Int("position"))),
                Extras = o.Has("extras") ? o.Objects("extras", Extra) : Array.Empty<ItemExtra>(),
            };
            if (worn[key].Base.Concat(worn[key].Rows.Select(r => r.Position))
                .Any(p => p < 0 || p >= ItemInstance.Positions))
            {
                o.Error("position", $"must be from 0 to {ItemInstance.Positions - 1}");
            }

            o.Finish();
        }

        return worn;
    }

    // An effect added to a piece later: anything that needs no skill of its own.
    private static ItemExtra Extra(JsonObject o)
    {
        var source = o.String("source");
        var json = o.RawText("effect");
        ItemEffect effect = new CapacityGrant();
        if (o.Object("effect") is { } written)
        {
            effect = ItemParser.Effect(written);
            written.Finish();
        }

        using (var document = JsonDocument.Parse(json.Length == 0 ? "{}" : json))
        {
            using var stream = new MemoryStream();
            using (var writer = new Utf8JsonWriter(stream))
            {
                document.RootElement.WriteTo(writer);
            }

            return new ItemExtra(source, effect, Encoding.UTF8.GetString(stream.ToArray()));
        }
    }

    private static CharacterBuild Parse(JsonObject o)
    {
        o.OptionalInt("formatVersion", BuildFormat.Current);
        var unknown = new List<string>();
        ClassId Class(string name)
        {
            foreach (ClassId id in Enum.GetValues(typeof(ClassId)))
            {
                if (id.ToString() == name)
                {
                    return id;
                }
            }

            unknown.Add(name);
            return (ClassId)(-1);
        }

        var history = o.StringList("classHistory").Select(Class).ToList();
        var spent = o.Has("spentPoints")
            ? o.Objects("spentPoints", p => new SpentPoint(p.String("skill"), Class(p.String("from")), p.Int("points")))
            : null;
        var levels = o.Has("skills")
            ? o.Objects("skills", s => new SkillLevel(s.String("skill"), s.Int("level")))
            : Array.Empty<SkillLevel>();

        var awakes = new Dictionary<string, int>(StringComparer.Ordinal);
        if (o.Has("awakeChoices") && o.Object("awakeChoices") is { } chosen)
        {
            foreach (var skill in chosen.FieldNames())
            {
                awakes[skill] = chosen.Int(skill);
            }
        }

        var subclasses = new Dictionary<ClassId, IReadOnlyList<string>>();
        if (o.Has("subclasses") && o.Object("subclasses") is { } picks)
        {
            foreach (var name in picks.FieldNames())
            {
                var list = picks.StringList(name);
                var id = Class(name);
                if (Enum.IsDefined(typeof(ClassId), id))
                {
                    subclasses[id] = list;
                }
            }
        }

        var conditions = new Dictionary<string, SkillConditions>(StringComparer.Ordinal);
        if (o.Has("conditions") && o.Object("conditions") is { } all)
        {
            foreach (var id in all.FieldNames())
            {
                if (all.Object(id) is { } one)
                {
                    conditions[id] = Condition(one);
                    one.Finish();
                }
            }
        }

        SkillConditions? Of(string id) => conditions.TryGetValue(id, out var found) ? found : null;
        var ranks = new Dictionary<string, int>(StringComparer.Ordinal);
        if (o.Has("ranks") && o.Object("ranks") is { } rankObject)
        {
            foreach (var id in rankObject.FieldNames())
            {
                ranks[id] = rankObject.Int(id);
            }
        }

        var loadout = o.StringList("loadout")
            .Select(id => new LoadoutEntry(id, Of(id)) { Rank = ranks.TryGetValue(id, out var rank) ? rank : (int?)null })
            .ToList();
        HexCell? start = null;
        if (o.Has("startCell") && o.Object("startCell") is { } cell)
        {
            start = HexCell.FromOffset(cell.Int("col"), cell.Int("row"));
            cell.Finish();
        }

        return new CharacterBuild(o.OptionalString("name") ?? "character", history, levels, loadout)
        {
            CurrentJobLevel = o.OptionalInt("currentJobLevel", 20),
            CharacterLevel = o.OptionalInt("characterLevel", 1),
            Stats = Stats(o),
            SpentPoints = spent,
            AwakeChoices = awakes,
            Subclasses = subclasses,
            GaugeUses = o.Has("gaugeUses")
                ? o.StringList("gaugeUses").Select(id => new GaugeUseChoice(id, Of(id))).ToList()
                : null,
            Behavior = o.Has("behavior") ? o.Enum<Behavior>("behavior") : (Behavior?)null,
            Element = o.OptionalString("element"),
            // Empty means the same as leaving it out.
            Weapon = o.OptionalString("weapon") is { Length: > 0 } weapon ? weapon : null,
            StartCell = start,
            Equipment = Equipment(o),
            Companion = Companion(o),
            MagicalSecrets = o.Has("magicalSecrets") ? o.StringList("magicalSecrets") : Array.Empty<string>(),
            UnknownClasses = unknown,
            SongConditions = conditions
                .Where(c => c.Key is "songHeal" or "songCharm")
                .ToDictionary(c => c.Key, c => c.Value, StringComparer.Ordinal),
        };
    }

    internal static StatAllocation Stats(JsonObject owner)
    {
        if (!owner.Has("stats") || owner.Object("stats") is not { } o)
        {
            return StatAllocation.None;
        }

        var stats = StatAllocation.None;
        foreach (StatId stat in Enum.GetValues(typeof(StatId)))
        {
            stats = stats.With(stat, o.OptionalInt(Camel(stat.ToString())));
        }

        o.Finish();
        return stats;
    }

    internal static CompanionChoice? Companion(JsonObject owner)
    {
        if (!owner.Has("companion") || owner.Object("companion") is not { } o)
        {
            return null;
        }

        HexCell? start = null;
        if (o.Has("startCell") && o.Object("startCell") is { } cell)
        {
            start = HexCell.FromOffset(cell.Int("col"), cell.Int("row"));
            cell.Finish();
        }

        var choice = new CompanionChoice(o.String("type"), o.StringList("skills"), start);
        o.Finish();
        return choice;
    }

    private static SkillConditions Condition(JsonObject o)
    {
        int? Number(string field) => o.Has(field) ? o.Int(field) : (int?)null;
        StatusId? Status(string field) => o.Has(field) ? o.Enum<StatusId>(field) : (StatusId?)null;
        // Builds saved before task 28 may still carry this; it is read and dropped.
        Number("mpAboveBp");
        return new SkillConditions
        {
            SelfHpBelowBp = Number("selfHpBelowBp"),
            AllyHpBelowBp = Number("allyHpBelowBp"),
            TargetHpBelowBp = Number("targetHpBelowBp"),
            MinTargets = Number("minTargets"),
            EnemyCastingBig = o.OptionalBool("enemyCastingBig"),
            TargetHasStatus = Status("targetHasStatus"),
            TargetLacksStatus = Status("targetLacksStatus"),
            BossOnly = o.OptionalBool("bossOnly"),
            AdjacentEnemiesAtLeast = Number("adjacentEnemiesAtLeast"),
            InDangerArea = o.OptionalBool("inDangerArea"),
        };
    }

    private static void Condition(Utf8JsonWriter json, string id, SkillConditions c)
    {
        void Number(string field, int? value)
        {
            if (value is { } number)
            {
                json.WriteNumber(field, number);
            }
        }

        void Status(string field, StatusId? value)
        {
            if (value is { } status)
            {
                json.WriteString(field, status == StatusId.DeathMark ? "death-mark" : Camel(status.ToString()));
            }
        }

        json.WriteStartObject(id);
        Number("selfHpBelowBp", c.SelfHpBelowBp);
        Number("allyHpBelowBp", c.AllyHpBelowBp);
        Number("targetHpBelowBp", c.TargetHpBelowBp);
        Number("minTargets", c.MinTargets);
        if (c.EnemyCastingBig)
        {
            json.WriteBoolean("enemyCastingBig", true);
        }

        Status("targetHasStatus", c.TargetHasStatus);
        Status("targetLacksStatus", c.TargetLacksStatus);
        if (c.BossOnly)
        {
            json.WriteBoolean("bossOnly", true);
        }

        Number("adjacentEnemiesAtLeast", c.AdjacentEnemiesAtLeast);
        if (c.InDangerArea)
        {
            json.WriteBoolean("inDangerArea", true);
        }

        json.WriteEndObject();
    }

    private static void Strings(Utf8JsonWriter json, string name, IEnumerable<string> values)
    {
        json.WriteStartArray(name);
        foreach (var value in values)
        {
            json.WriteStringValue(value);
        }

        json.WriteEndArray();
    }

    private static string Camel(string name) => char.ToLowerInvariant(name[0]) + name.Substring(1);
}
