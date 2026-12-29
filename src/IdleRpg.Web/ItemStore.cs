using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Web;

/// <summary>A draft as it was last saved. A draft is no part of the game.</summary>
public sealed record StoredDraft(ItemDraft Item, string Revision, string By, string At);

/// <summary>One change that was made to an item: what it was, what it became, who and when.</summary>
public sealed record HistoryEntry(
    string Item, string At, string By, string Action, string Note, ItemDraft? Before, ItemDraft? After);

/// <summary>
/// Where items are written. The page, the API and the checks know items only through this, not as files.
/// A revision is one item's own: saving another item does not change it.
/// </summary>
public interface IItemStore
{
    /// <summary>The data the game is played with, as it is now.</summary>
    IContentSource Published { get; }

    IReadOnlyList<ItemDraft> Live();

    /// <summary>"" when the game has no such item.</summary>
    string Revision(string id);

    IReadOnlyList<StoredDraft> Drafts();

    StoredDraft? Draft(string id);

    SaveResult SaveDraft(ItemDraft item, string revision, string by);

    SaveResult DeleteDraft(string id, string revision);

    /// <summary>
    /// Puts an item into the game, or takes it out when item is null, with its ids and its history, all or
    /// nothing. The draft of it goes too. Revision is the live item's that the change started from.
    /// </summary>
    SaveResult Publish(string id, ItemDraft? item, string revision, string by, string action, string note);

    /// <summary>Oldest first.</summary>
    IReadOnlyList<HistoryEntry> History(string id);

    IReadOnlyList<RetiredId> Retired();

    /// <summary>The data as it would be were this published, to be checked before it is. Nothing is written.</summary>
    IContentSource AsIf(string id, ItemDraft? item);
}

/// <summary>A store that reads through to another and keeps what is written to itself, in memory.</summary>
public sealed class ScratchStore : IContentStore
{
    private readonly IContentSource _under;
    private readonly Dictionary<string, string?> _written = new(StringComparer.Ordinal);

    public ScratchStore(IContentSource under) => _under = under;

    public IReadOnlyList<string> Keys(string under) =>
        _under.Keys(under)
            .Concat(_written.Keys.Where(k => under.Length == 0 || k.StartsWith(under + "/", StringComparison.Ordinal)))
            .Distinct()
            .Where(Has)
            .OrderBy(k => k, StringComparer.Ordinal)
            .ToList();

    public bool Has(string key) => _written.TryGetValue(key, out var text) ? text != null : _under.Has(key);

    public ContentDocument Read(string key) =>
        !_written.TryGetValue(key, out var text) ? _under.Read(key)
            : text != null ? new ContentDocument(key, text, Of(text))
            : throw new ContentUnreadableException($"'{key}' is not there");

    public string Revision(string key) =>
        !_written.TryGetValue(key, out var text) ? _under.Revision(key) : text != null ? Of(text) : "";

    public ContentCommit Apply(IReadOnlyList<ContentChange> changes)
    {
        foreach (var change in changes)
        {
            var now = Revision(change.Key);
            if (now != change.Revision || (change.Text == null && now.Length == 0))
            {
                return ContentCommit.Refused(change.Key, now);
            }
        }

        foreach (var change in changes)
        {
            _written[change.Key] = change.Text;
        }

        return ContentCommit.Made(changes.ToDictionary(c => c.Key, c => Revision(c.Key), StringComparer.Ordinal));
    }

    private static string Of(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
}

/// <summary>
/// Items kept as the text of the data: definitions in items.json, numbers in items.csv, drafts and history
/// beside them. Only this class knows those names. What it does not change it leaves as it was written.
/// </summary>
public sealed class TextItemStore : IItemStore
{
    private const string Definitions = "definitions/items/items.json";
    private const string Numbers = "balance/items/items.csv";

    private static readonly JsonSerializerOptions Written = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly IContentStore _store;
    private readonly Func<DateTime> _now;
    private readonly object _writing = new();
    private bool _checking;

    public TextItemStore(IContentStore store, Func<DateTime>? now = null)
    {
        _store = store;
        _now = now ?? (() => DateTime.UtcNow);
    }

    public IContentSource Published => _store;

    public IContentSource AsIf(string id, ItemDraft? item)
    {
        var scratch = new ScratchStore(_store);
        new TextItemStore(scratch, _now) { _checking = true }.Publish(id, item, Revision(id), "check", "check", "");
        return scratch;
    }

    public IReadOnlyList<ItemDraft> Live()
    {
        var numbers = Lines(_store.Read(Numbers).Text);
        return Array(_store.Read(Definitions).Text).OfType<JsonObject>()
            .Select(d => Record(d, numbers))
            .ToList();
    }

    public string Revision(string id) =>
        Live().FirstOrDefault(i => Id(i) == id) is { } item ? Hash(item) : "";

    public IReadOnlyList<StoredDraft> Drafts() =>
        _store.Keys("drafts/items")
            .Where(k => k.EndsWith(".json", StringComparison.Ordinal))
            .Select(k => Draft(k["drafts/items/".Length..^".json".Length])!)
            .ToList();

    public StoredDraft? Draft(string id)
    {
        if (!ContentValidator.IsId(id) || !_store.Has(DraftKey(id)))
        {
            return null;
        }

        var document = _store.Read(DraftKey(id));
        var saved = JsonSerializer.Deserialize<Saved>(document.Text, Written)!;
        return new StoredDraft(saved.Item, document.Revision, saved.By, saved.At);
    }

    public SaveResult SaveDraft(ItemDraft item, string revision, string by)
    {
        var id = Id(item);
        if (!ContentValidator.IsId(id))
        {
            return BadId();
        }

        var text = JsonSerializer.Serialize(new Saved(item, by, Now()), Written) + "\n";
        return Commit(new[] { new ContentChange(DraftKey(id), text, revision) }, DraftKey(id));
    }

    public SaveResult DeleteDraft(string id, string revision) =>
        !ContentValidator.IsId(id) ? BadId()
            : Commit(new[] { new ContentChange(DraftKey(id), null, revision) }, DraftKey(id));

    public SaveResult Publish(string id, ItemDraft? item, string revision, string by, string action, string note)
    {
        if (!ContentValidator.IsId(id) || (item != null && Id(item) != id))
        {
            return BadId();
        }

        lock (_writing)
        {
            // The files are read before the item is compared, so a change in between is caught on writing.
            var definitions = _store.Read(Definitions);
            var numbers = _store.Read(Numbers);
            var before = Live().FirstOrDefault(i => Id(i) == id);
            var now = before is null ? "" : Hash(before);
            if (now != revision)
            {
                return new SaveResult(SaveStatus.Conflict, now, Changed(id));
            }

            if (Retired().Any(r => r.Kind == "item" && r.Id == id))
            {
                return new SaveResult(SaveStatus.Invalid, Message: "id นี้ปลดระวางแล้ว ใช้ซ้ำไม่ได้ ให้ตั้ง id ใหม่");
            }

            var changes = new List<ContentChange>
            {
                new(Definitions, Splice(definitions.Text, id, item?.Definition), definitions.Revision),
                new(Numbers, Replace(numbers.Text, id, item?.Numbers), numbers.Revision),
                Recorded(new HistoryEntry(id, Now(), by, action, note, before, item)),
            };
            if (item is null && before is not null)
            {
                var gone = StableIds.Retired(_store).ToList();
                gone.Add(new RetiredId("item", id, Reason(note)));
                gone.AddRange((before.Definition["rows"] as JsonArray ?? new JsonArray())
                    .Select(r => new RetiredId("item-row", id + "/" + r!["id"], Reason(note))));
                changes.Add(new ContentChange(
                    StableIds.RetiredKey, StableIds.WriteRetired(gone), _store.Revision(StableIds.RetiredKey)));
            }

            if (item is not null && _store.Has(StableIds.LockKey))
            {
                // An id that breaks the data is not locked: the check of what would be written says why.
                var scratch = new ScratchStore(_store);
                scratch.Apply(changes.Select(c => new ContentChange(c.Key, c.Text, scratch.Revision(c.Key))).ToList());
                try
                {
                    changes.Add(new ContentChange(
                        StableIds.LockKey, StableIds.Lock(scratch), _store.Revision(StableIds.LockKey)));
                }
                catch (GameDataException e)
                {
                    if (!_checking)
                    {
                        return new SaveResult(SaveStatus.Invalid, Message: string.Join("; ", e.Errors));
                    }
                }
            }

            if (_store.Has(DraftKey(id)))
            {
                changes.Add(new ContentChange(DraftKey(id), null, _store.Revision(DraftKey(id))));
            }

            var commit = _store.Apply(changes);
            return commit.Saved
                ? new SaveResult(SaveStatus.Saved, Revision(id))
                : new SaveResult(SaveStatus.Conflict, Revision(id), Changed(commit.Conflict!));
        }
    }

    public IReadOnlyList<HistoryEntry> History(string id) =>
        ContentValidator.IsId(id) && _store.Has(HistoryKey(id))
            ? JsonSerializer.Deserialize<List<HistoryEntry>>(_store.Read(HistoryKey(id)).Text, Written)!
            : new List<HistoryEntry>();

    public IReadOnlyList<RetiredId> Retired() => StableIds.Retired(_store);

    /// <summary>One name for what an item is now: its definition and its numbers.</summary>
    public static string Hash(ItemDraft item)
    {
        var numbers = item.Numbers
            .Select(n => $"{n.Id},{n.Param},{n.Base},{n.PerLevel},{n.Unit}")
            .OrderBy(l => l, StringComparer.Ordinal);
        var text = item.Definition.ToJsonString() + "\n" + string.Join("\n", numbers);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
    }

    public static string Id(ItemDraft item) => item.Definition["id"]?.ToString() ?? "";

    private static string DraftKey(string id) => $"drafts/items/{id}.json";

    private static string HistoryKey(string id) => $"history/items/{id}.json";

    private static string Changed(string what) => $"'{what}' ถูกแก้จากที่อื่นหลังเปิดหน้านี้ ให้เปิดใหม่แล้วแก้อีกครั้ง";

    private static string Reason(string note) => note.Length > 0 ? note : "ปลดระวางจากหน้าสร้างไอเทม";

    private static SaveResult BadId() => new(SaveStatus.Invalid, Message: "id ใช้ได้แค่ a-z, 0-9 และ -");

    private string Now() => _now().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);

    private SaveResult Commit(IReadOnlyList<ContentChange> changes, string key)
    {
        lock (_writing)
        {
            var commit = _store.Apply(changes);
            var now = commit.Revisions[key];
            return commit.Saved
                ? new SaveResult(SaveStatus.Saved, now)
                : new SaveResult(SaveStatus.Conflict, now, "ร่างนี้ถูกบันทึกจากที่อื่นหลังเปิดหน้านี้" + By(key));
        }
    }

    private string By(string key) =>
        key.StartsWith("drafts/", StringComparison.Ordinal) && _store.Has(key)
            && JsonSerializer.Deserialize<Saved>(_store.Read(key).Text, Written) is { } saved
            ? $" (โดย {saved.By} เมื่อ {saved.At})"
            : "";

    private ContentChange Recorded(HistoryEntry entry)
    {
        var all = History(entry.Item).Append(entry).ToList();
        var key = HistoryKey(entry.Item);
        return new ContentChange(key, JsonSerializer.Serialize(all, Written) + "\n", _store.Revision(key));
    }

    private static JsonArray Array(string text) => JsonNode.Parse(text) as JsonArray ?? new JsonArray();

    private static List<DraftNumber> Lines(string csv) =>
        csv.Split('\n').Skip(1)
            .Select(l => l.Trim().Split(','))
            .Where(c => c.Length == 5)
            .Select(c => new DraftNumber(
                c[0], c[1], int.Parse(c[2], CultureInfo.InvariantCulture),
                c[3].Length > 0 ? int.Parse(c[3], CultureInfo.InvariantCulture) : null, c[4]))
            .ToList();

    private static ItemDraft Record(JsonObject definition, IReadOnlyList<DraftNumber> numbers)
    {
        var id = definition["id"]?.ToString() ?? "";
        return new ItemDraft(
            (JsonObject)definition.DeepClone(), numbers.Where(n => Owns(id, n.Id)).ToList());
    }

    private static bool Owns(string id, string owner) =>
        owner == id || owner.StartsWith(id + "/", StringComparison.Ordinal);

    private static string Line(DraftNumber n) => string.Join(
        ',', n.Id, n.Param, n.Base.ToString(CultureInfo.InvariantCulture),
        n.PerLevel?.ToString(CultureInfo.InvariantCulture) ?? "", n.Unit);

    // The item's lines are changed where they are; the others are not touched.
    private static string Replace(string csv, string id, IReadOnlyList<DraftNumber>? numbers)
    {
        var newline = csv.Contains("\r\n") ? "\r\n" : "\n";
        var lines = csv.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0).ToList();
        var left = (numbers ?? System.Array.Empty<DraftNumber>()).ToList();
        var result = new List<string>();
        var after = -1;
        foreach (var line in lines)
        {
            var cells = line.Split(',');
            if (!Owns(id, cells[0]))
            {
                result.Add(line);
                continue;
            }

            var at = left.FindIndex(n => n.Id == cells[0] && cells.Length > 1 && n.Param == cells[1]);
            if (at >= 0)
            {
                result.Add(Line(left[at]));
                left.RemoveAt(at);
                after = result.Count;
            }
        }

        result.InsertRange(after < 0 ? result.Count : after, left.Select(Line));
        return string.Join(newline, result) + newline;
    }

    // Only the one element of the list is written anew; the rest of the text stays byte for byte.
    private static string Splice(string json, string id, JsonObject? item)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        var spans = new List<(int Start, int End, string Id)>();
        var reader = new Utf8JsonReader(bytes);
        reader.Read();
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            var start = (int)reader.TokenStartIndex;
            reader.Skip();
            var end = (int)reader.BytesConsumed;
            var element = JsonNode.Parse(bytes.AsSpan(start, end - start))!;
            spans.Add((start, end, element["id"]?.ToString() ?? ""));
        }

        var close = (int)reader.TokenStartIndex;
        var newline = json.Contains("\r\n") ? "\r\n" : "\n";
        var block = item?.ToJsonString(Written).Replace("\r\n", "\n").Replace("\n", newline + "  ");
        string Text(int from, int to) => Encoding.UTF8.GetString(bytes, from, to - from);

        var index = spans.FindIndex(s => s.Id == id);
        if (index >= 0)
        {
            var (start, end, _) = spans[index];
            if (block != null)
            {
                // An item whose definition says the same is not rewritten.
                return JsonNode.DeepEquals(JsonNode.Parse(Text(start, end)), item)
                    ? json
                    : Text(0, start) + block + Text(end, bytes.Length);
            }

            // Its comma goes with it: the one before, or for the first the one after.
            return index > 0 ? Text(0, spans[index - 1].End) + Text(end, bytes.Length)
                : spans.Count > 1 ? Text(0, start) + Text(spans[1].Start, bytes.Length)
                : "[]" + newline;
        }

        if (block == null)
        {
            return json;
        }

        return spans.Count > 0
            ? Text(0, spans[^1].End) + "," + newline + "  " + block + Text(spans[^1].End, bytes.Length)
            : "[" + newline + "  " + block + newline + Text(close, bytes.Length);
    }

    private sealed record Saved(ItemDraft Item, string By, string At);
}
