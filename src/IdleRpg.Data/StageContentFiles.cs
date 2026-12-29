using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using IdleRpg.Core;
using IdleRpg.Data.Parsing;

namespace IdleRpg.Data;

/// <summary>A content file that could not be read; it is left out and nothing else is.</summary>
public sealed class BrokenContent
{
    public BrokenContent(string file, IReadOnlyList<DataError> errors)
    {
        File = file;
        Errors = errors;
    }

    public string File { get; }

    public IReadOnlyList<DataError> Errors { get; }
}

/// <summary>
/// Reads and writes game master content: encounters/&lt;id&gt;.json, route.json and
/// campaigns/&lt;id&gt;.json. Only the shape is checked here; the rules are checked by the stage node.
/// </summary>
public static class StageContentFiles
{
    public const string RouteFile = "route.json";

    public const string Encounters = "encounters";

    public const string Campaigns = "campaigns";

    public static (StageContent Content, IReadOnlyList<BrokenContent> Broken) Load(string directory) =>
        Load(new FileContentSource(directory), "");

    /// <param name="under">Where the content lies in the source, "" or ending in "/".</param>
    public static (StageContent Content, IReadOnlyList<BrokenContent> Broken) Load(IContentSource source, string under)
    {
        var broken = new List<BrokenContent>();

        List<T> Folder<T>(string folder, Func<string, string, (T?, IReadOnlyList<DataError>)> read, Func<T, string> id)
            where T : class
        {
            var found = new List<T>();
            var prefix = under + folder + "/";
            foreach (var key in source.Keys(under + folder))
            {
                var file = key.Substring(prefix.Length);
                if (file.IndexOf('/') >= 0 || !file.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var name = folder + "/" + file;
                var (value, errors) = ReadDocument(source, key, name, read);
                if (value != null && id(value) != file.Substring(0, file.Length - ".json".Length))
                {
                    errors = new[] { new DataError(name, id(value), "id", "must be the name of the file") };
                    value = null;
                }

                if (value == null)
                {
                    broken.Add(new BrokenContent(name, errors));
                }
                else
                {
                    found.Add(value);
                }
            }

            return found;
        }

        var encounters = Folder<Encounter>(Encounters, ReadEncounter, e => e.Id);
        var campaigns = Folder<Campaign>(Campaigns, ReadCampaign, c => c.Id);
        Route? route = null;
        if (source.Has(under + RouteFile))
        {
            var (value, errors) = ReadDocument(source, under + RouteFile, RouteFile, ReadRoute);
            route = value;
            if (value == null)
            {
                broken.Add(new BrokenContent(RouteFile, errors));
            }
        }

        return (new StageContent(encounters.AsReadOnly(), route, campaigns.AsReadOnly()), broken.AsReadOnly());
    }

    public static (Encounter?, IReadOnlyList<DataError>) ReadEncounter(string json, string file) =>
        Read(json, file, o => new Encounter(
            o.Int("formatVersion"), o.String("id"), o.String("name"), o.OptionalString("note") ?? "",
            o.Objects("waves", w => new EncounterWave(
                w.OptionalInt("enterWhenLeft"), w.Objects("enemies", Enemy)))));

    public static (Route?, IReadOnlyList<DataError>) ReadRoute(string json, string file) =>
        Read(json, file, o => new Route(
            o.Int("formatVersion"),
            o.Objects("segments", s => new RouteSegment(s.Int("from"), s.Int("to"), s.Objects("choices", Choice))),
            o.Has("overrides")
                ? o.Objects("overrides", s => new RouteOverride(s.Int("stage"), s.Objects("choices", Choice)))
                : Array.Empty<RouteOverride>()));

    public static (Campaign?, IReadOnlyList<DataError>) ReadCampaign(string json, string file) =>
        Read(json, file, o => new Campaign(
            o.Int("formatVersion"), o.String("id"), o.String("name"), o.OptionalString("description") ?? "",
            o.OptionalString("author") ?? "", o.Enum<CampaignStatus>("status"), o.Int("partyMin"),
            o.Int("partyMax"), o.OptionalInt("recommendedLevel", 1),
            o.Objects("stages", s => new CampaignStage(
                s.String("name"), s.OptionalString("intro") ?? "", s.String("encounter"), s.Int("level"),
                s.OptionalInt("healAfterBp")))));

    public static string Write(Encounter encounter) => Write(w =>
    {
        w.WriteNumber("formatVersion", encounter.FormatVersion);
        w.WriteString("id", encounter.Id);
        w.WriteString("name", encounter.Name);
        w.WriteString("note", encounter.Note);
        WriteList(w, "waves", encounter.Waves, wave =>
        {
            w.WriteNumber("enterWhenLeft", wave.EnterWhenLeft);
            WriteList(w, "enemies", wave.Enemies, enemy =>
            {
                w.WriteString("enemy", enemy.Enemy);
                w.WriteNumber("count", enemy.Count);
                w.WriteNumber("levelOffset", enemy.LevelOffset);
                w.WriteNumber("hpScaleBp", enemy.HpScaleBp);
                w.WriteNumber("atkScaleBp", enemy.AtkScaleBp);
                if (enemy.Cells.Count > 0)
                {
                    WriteList(w, "cells", enemy.Cells, cell =>
                    {
                        w.WriteNumber("col", cell.Col);
                        w.WriteNumber("row", cell.Row);
                    });
                }

                w.WriteString("variant", enemy.Variant);
            });
        });
    });

    public static string Write(Route route) => Write(w =>
    {
        w.WriteNumber("formatVersion", route.FormatVersion);
        WriteList(w, "segments", route.Segments, segment =>
        {
            w.WriteNumber("from", segment.From);
            w.WriteNumber("to", segment.To);
            WriteList(w, "choices", segment.Choices, choice => WriteChoice(w, choice));
        });
        WriteList(w, "overrides", route.Overrides, one =>
        {
            w.WriteNumber("stage", one.Stage);
            WriteList(w, "choices", one.Choices, choice => WriteChoice(w, choice));
        });
    });

    public static string Write(Campaign campaign) => Write(w =>
    {
        w.WriteNumber("formatVersion", campaign.FormatVersion);
        w.WriteString("id", campaign.Id);
        w.WriteString("name", campaign.Name);
        w.WriteString("description", campaign.Description);
        w.WriteString("author", campaign.Author);
        w.WriteString("status", campaign.Status == CampaignStatus.Published ? "published" : "draft");
        w.WriteNumber("partyMin", campaign.PartyMin);
        w.WriteNumber("partyMax", campaign.PartyMax);
        w.WriteNumber("recommendedLevel", campaign.RecommendedLevel);
        WriteList(w, "stages", campaign.Stages, stage =>
        {
            w.WriteString("name", stage.Name);
            w.WriteString("intro", stage.Intro);
            w.WriteString("encounter", stage.Encounter);
            w.WriteNumber("level", stage.Level);
            w.WriteNumber("healAfterBp", stage.HealAfterBp);
        });
    });

    private static EncounterEnemy Enemy(JsonObject o) =>
        new EncounterEnemy(o.String("enemy"), o.Int("count"))
        {
            LevelOffset = o.OptionalInt("levelOffset"),
            HpScaleBp = o.OptionalInt("hpScaleBp", Bp.One),
            AtkScaleBp = o.OptionalInt("atkScaleBp", Bp.One),
            Cells = o.Has("cells")
                ? o.Objects("cells", c => new[] { c.Int("col"), c.Int("row") })
                    .Select(c => HexCell.FromOffset(c[0], c[1])).ToList().AsReadOnly()
                : (IReadOnlyList<HexCell>)System.Array.Empty<HexCell>(),
            Variant = o.OptionalString("variant") ?? "normal",
        };

    private static RouteChoice Choice(JsonObject o) =>
        new RouteChoice(o.String("name"), o.String("encounter"), o.OptionalInt("levelOffset"));

    private static (T?, IReadOnlyList<DataError>) ReadDocument<T>(
        IContentSource source, string key, string name, Func<string, string, (T?, IReadOnlyList<DataError>)> read)
        where T : class
    {
        try
        {
            return read(source.Read(key).Text, name);
        }
        catch (ContentUnreadableException e)
        {
            return (null, new[] { new DataError(name, "", "", e.Message) });
        }
    }

    private static (T?, IReadOnlyList<DataError>) Read<T>(string json, string file, Func<JsonObject, T> parse)
        where T : class
    {
        var errors = new List<DataError>();
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = JsonObject.From(new JsonContext(file, errors), document.RootElement, "", "");
            if (root != null)
            {
                var value = parse(root);
                root.Finish();
                if (errors.Count == 0)
                {
                    return (value, errors);
                }
            }
        }
        catch (JsonException e)
        {
            errors.Add(new DataError(file, "", "", e.Message));
        }

        return (null, errors.AsReadOnly());
    }

    // A fixed field order and line ending, so a change reads as a small diff.
    private static string Write(Action<Utf8JsonWriter> body)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(
            stream, new JsonWriterOptions { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            writer.WriteStartObject();
            body(writer);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray()).Replace("\r\n", "\n") + "\n";
    }

    private static void WriteList<T>(Utf8JsonWriter writer, string name, IReadOnlyList<T> items, Action<T> item)
    {
        writer.WriteStartArray(name);
        foreach (var value in items)
        {
            writer.WriteStartObject();
            item(value);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    private static void WriteChoice(Utf8JsonWriter writer, RouteChoice choice)
    {
        writer.WriteString("name", choice.Name);
        writer.WriteString("encounter", choice.Encounter);
        writer.WriteNumber("levelOffset", choice.LevelOffset);
    }
}
