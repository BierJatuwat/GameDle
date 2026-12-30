using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using IdleRpg.Core;

namespace IdleRpg.Data;

/// <summary>An id that was taken out of the game, and what stands in for it.</summary>
public sealed class RetiredId
{
    public RetiredId(string kind, string id, string reason, string? replacement = null)
    {
        Kind = kind;
        Id = id;
        Reason = reason;
        Replacement = replacement;
    }

    public string Kind { get; }

    public string Id { get; }

    public string Reason { get; }

    /// <summary>An id of the same kind.</summary>
    public string? Replacement { get; }
}

/// <summary>
/// Once an id has been part of the game it keeps meaning the same thing: saved builds and saved progress
/// name it. ids.lock lists every id there has been; one that goes away must be retired.
/// </summary>
public static class StableIds
{
    public const string LockKey = "ids.lock";

    public const string RetiredKey = "definitions/shared/retired-ids.json";

    public const string Command = "dotnet run --project src/IdleRpg.Sim -- ids";

    public const string ContentUnder = "content/stages/";

    public static IReadOnlyList<string> Kinds { get; } = new[]
    {
        "skill", "item", "item-row", "set", "enemy", "weapon", "companion", "class", "tag", "event", "encounter",
        "campaign",
    };

    /// <summary>Every id in the data now. Draft campaigns are left out unless asked for.</summary>
    public static IReadOnlyList<(string Kind, string Id)> Of(GameData data, StageContent content, bool drafts)
    {
        var found = new List<(string Kind, string Id)>();
        void Add(string kind, IEnumerable<string> ids) => found.AddRange(ids.Select(id => (kind, id)));

        Add("skill", data.Skills.Concat(data.ItemSkills).Select(s => s.Id));
        Add("item", data.Items.Items.Select(i => i.Id));
        Add("item-row", data.Items.Items.SelectMany(
            i => i.Rows.Select(r => r.Id.IndexOf('/') >= 0 ? r.Id : i.Id + "/" + r.Id)));
        Add("set", data.Items.Sets.Select(s => s.Id));
        Add("enemy", data.Enemies.Select(e => e.Id));
        Add("weapon", data.Weapons.Select(w => w.Id));
        Add("companion", data.Companions.Types.Select(c => c.Id));
        Add("class", data.ClassStats.Order.Select(c => c.Name));
        Add("tag", data.Combat.Tags.Tags.Select(t => t.Id));
        Add("event", data.Combat.Events.Events.Select(e => e.Id));
        Add("encounter", content.Encounters.Select(e => e.Id));
        Add("campaign", content.Campaigns.Where(c => drafts || c.Status == CampaignStatus.Published).Select(c => c.Id));
        return Sorted(found);
    }

    public static IReadOnlyList<(string Kind, string Id)> Locked(IContentSource source)
    {
        if (!source.Has(LockKey))
        {
            return Array.Empty<(string, string)>();
        }

        return source.Read(LockKey).Text.Split('\n')
            .Select(l => l.Trim().Split(' '))
            .Where(p => p.Length == 2)
            .Select(p => (p[0], p[1]))
            .ToList();
    }

    public static IReadOnlyList<RetiredId> Retired(IContentSource source)
    {
        if (!source.Has(RetiredKey))
        {
            return Array.Empty<RetiredId>();
        }

        try
        {
            using var document = JsonDocument.Parse(source.Read(RetiredKey).Text);
            return document.RootElement.EnumerateArray()
                .Select(e => new RetiredId(
                    e.GetProperty("kind").GetString()!,
                    e.GetProperty("id").GetString()!,
                    e.GetProperty("reason").GetString()!,
                    e.TryGetProperty("replacement", out var r) ? r.GetString() : null))
                .ToList();
        }
        catch (Exception e) when (e is JsonException || e is InvalidOperationException || e is KeyNotFoundException)
        {
            throw new GameDataException(new List<DataError>
            {
                new DataError("retired-ids.json", "", "", "needs a list of kind, id, reason and an optional replacement: " + e.Message),
            });
        }
    }

    /// <summary>The list of retired ids with one more at its end.</summary>
    public static string WriteRetired(IEnumerable<RetiredId> retired)
    {
        var options = new JsonWriterOptions { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        using var stream = new System.IO.MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, options))
        {
            writer.WriteStartArray();
            foreach (var one in retired)
            {
                writer.WriteStartObject();
                writer.WriteString("kind", one.Kind);
                writer.WriteString("id", one.Id);
                writer.WriteString("reason", one.Reason);
                if (one.Replacement != null)
                {
                    writer.WriteString("replacement", one.Replacement);
                }

                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        }

        return Encoding.UTF8.GetString(stream.ToArray()).Replace("\r\n", "\n") + "\n";
    }

    /// <summary>Everything wrong between the data, the lock and the retired list.</summary>
    public static IReadOnlyList<DataError> Check(IContentSource source)
    {
        var data = GameData.Load(source);
        var (content, broken) = StageContentFiles.Load(source, ContentUnder);
        var exists = new HashSet<(string, string)>(Of(data, content, true));
        var locked = new HashSet<(string, string)>(Locked(source));
        var retired = Retired(source);
        var gone = new Dictionary<(string, string), RetiredId>();
        var errors = broken.SelectMany(b => b.Errors).ToList();

        void Problem(string file, string kind, string id, string message) =>
            errors.Add(new DataError(file, id, kind, message));

        foreach (var one in retired)
        {
            if (!Kinds.Contains(one.Kind) || one.Id.Length == 0 || one.Reason.Length == 0)
            {
                Problem("retired-ids.json", one.Kind, one.Id, $"needs a kind ({string.Join(", ", Kinds)}), an id and a reason");
            }
            else if (gone.ContainsKey((one.Kind, one.Id)))
            {
                Problem("retired-ids.json", one.Kind, one.Id, "listed more than once");
            }
            else
            {
                gone.Add((one.Kind, one.Id), one);
            }
        }

        foreach (var one in gone.Values)
        {
            if (exists.Contains((one.Kind, one.Id)))
            {
                Problem("retired-ids.json", one.Kind, one.Id, "is retired and cannot be used again");
            }

            if (one.Replacement == null)
            {
                continue;
            }

            var seen = new HashSet<string> { one.Id };
            string? next = one.Replacement;
            while (next != null && gone.TryGetValue((one.Kind, next), out var step) && seen.Add(next))
            {
                next = step.Replacement;
            }

            if (next != null && seen.Contains(next))
            {
                Problem("retired-ids.json", one.Kind, one.Id, "its replacements go round in a circle");
            }
            else if (next == null || !exists.Contains((one.Kind, next)))
            {
                Problem("retired-ids.json", one.Kind, one.Id, "its replacement does not exist");
            }
        }

        foreach (var (kind, id) in Of(data, content, false))
        {
            if (!locked.Contains((kind, id)) && !gone.ContainsKey((kind, id)))
            {
                Problem(LockKey, kind, id, $"is new and not in {LockKey}; run: {Command}");
            }
        }

        foreach (var (kind, id) in Locked(source))
        {
            if (!exists.Contains((kind, id)) && !gone.ContainsKey((kind, id)))
            {
                Problem(LockKey, kind, id, $"is gone from the data; bring it back or add it to {RetiredKey}");
            }
        }

        return errors;
    }

    /// <summary>The lock with the new ids added. Ids are never taken out of it.</summary>
    public static string Lock(IContentSource source)
    {
        var data = GameData.Load(source);
        var (content, _) = StageContentFiles.Load(source, ContentUnder);
        var all = Sorted(Locked(source).Concat(Of(data, content, false)));
        return string.Concat(all.Select(i => i.Kind + " " + i.Id + "\n"));
    }

    private static List<(string Kind, string Id)> Sorted(IEnumerable<(string Kind, string Id)> ids) =>
        ids.Distinct()
            .OrderBy(i => i.Kind, StringComparer.Ordinal)
            .ThenBy(i => i.Id, StringComparer.Ordinal)
            .ToList();
}
