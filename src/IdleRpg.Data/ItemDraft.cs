using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace IdleRpg.Data;

/// <summary>One balance line of an item: Id is the item's, or "item/row" for a row's.</summary>
public sealed record DraftNumber(string Id, string Param, int Base, int? PerLevel = null, string Unit = "flat");

/// <summary>An item that is not in the game: written as items.json writes one, with its numbers beside it.</summary>
public sealed record ItemDraft(JsonObject Definition, IReadOnlyList<DraftNumber> Numbers);

/// <summary>
/// The game's data with items put in or replaced. It only reads: the game's own loader checks a draft
/// as it would check it written down.
/// </summary>
public sealed class ItemDraftContent : IContentSource
{
    private const string Items = "definitions/items/items.json";
    private const string Numbers = "balance/items/items.csv";

    private readonly IContentSource _under;
    private readonly Dictionary<string, ContentDocument> _changed = new(StringComparer.Ordinal);

    public ItemDraftContent(IContentSource under, ItemDraft draft)
        : this(under, new[] { draft })
    {
    }

    /// <summary>One after another, so of two drafts of the same item the later stands.</summary>
    public ItemDraftContent(IContentSource under, IReadOnlyList<ItemDraft> drafts)
    {
        _under = under;
        foreach (var draft in drafts)
        {
            Put(draft);
        }
    }

    private void Put(ItemDraft draft)
    {
        var id = draft.Definition["id"]?.ToString() ?? "";
        if (id.Length == 0 || id.IndexOfAny(new[] { ',', '/', '\n', '\r', '"' }) >= 0)
        {
            throw new GameDataException(new[] { new DataError("draft", "", "id", "the item needs a plain id") });
        }

        var items = JsonNode.Parse(Read(Items).Text) as JsonArray ?? new JsonArray();
        var at = 0;
        while (at < items.Count && items[at]?["id"]?.ToString() != id)
        {
            at++;
        }

        var written = JsonNode.Parse(draft.Definition.ToJsonString());
        if (at < items.Count)
        {
            items[at] = written;
        }
        else
        {
            items.Add(written);
        }

        Change(Items, items.ToJsonString());

        var table = new StringBuilder();
        foreach (var line in Read(Numbers).Text.Split('\n'))
        {
            var owner = line.Split(',')[0];
            if (line.Trim().Length > 0 && owner != id && !owner.StartsWith(id + "/", StringComparison.Ordinal))
            {
                table.Append(line.TrimEnd('\r')).Append('\n');
            }
        }

        foreach (var number in draft.Numbers)
        {
            if (new[] { number.Id, number.Param, number.Unit }.Any(t => t.IndexOfAny(new[] { ',', '\n', '\r', '"' }) >= 0)
                || (number.Id != id && !number.Id.StartsWith(id + "/", StringComparison.Ordinal)))
            {
                throw new GameDataException(
                    new[] { new DataError("draft", id, number.Param, "a number of another item, or not plain text") });
            }

            table.Append(string.Join(
                ',', number.Id, number.Param, number.Base.ToString(CultureInfo.InvariantCulture),
                number.PerLevel?.ToString(CultureInfo.InvariantCulture) ?? "", number.Unit)).Append('\n');
        }

        Change(Numbers, table.ToString());
    }

    public IReadOnlyList<string> Keys(string under) => _under.Keys(under);

    public bool Has(string key) => _under.Has(key);

    public ContentDocument Read(string key) => _changed.TryGetValue(key, out var own) ? own : _under.Read(key);

    public string Revision(string key) => _changed.TryGetValue(key, out var own) ? own.Revision : _under.Revision(key);

    private void Change(string key, string text) => _changed[key] = new ContentDocument(key, text, "draft");
}
