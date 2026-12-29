using System.Globalization;
using System.Text.Json.Nodes;
using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Web;

/// <summary>One line of an item as the page shows it in words.</summary>
public sealed record WorkshopCheck(
    IReadOnlyList<string> Errors, IReadOnlyList<string> Warnings, IReadOnlyList<string> Changes,
    IReadOnlyList<string> Base, IReadOnlyList<string> Rows);

/// <summary>A line that items in the game already have, to be copied into another with other numbers.</summary>
public sealed record LineTemplate(
    string Key, string Label, string RowId, JsonObject Effect, IReadOnlyList<DraftNumber> Numbers);

public sealed record Named(string Id, string Name);

public sealed record WorkshopCatalogue(
    IReadOnlyList<Named> Slots, IReadOnlyList<Named> Weapons, IReadOnlyList<string> Stats,
    IReadOnlyList<Named> Events, IReadOnlyList<Named> Tags, IReadOnlyList<Named> Skills,
    IReadOnlyList<LineTemplate> Base, IReadOnlyList<LineTemplate> Rows, IReadOnlyList<int> Tiers);

/// <summary>An item as the list shows it: "live", "draft" or "retired".</summary>
public sealed record WorkshopItem(string Id, string Name, string Slot, string Kind, string Status, bool HasDraft);

/// <summary>
/// What the page for making items may do, and what it checks first. The game's own loader judges what would
/// be written; this adds only what the page may not change and what is likely a slip.
/// </summary>
public sealed class ItemWorkshop
{
    private const string Common = "common";
    private const string Builds = "definitions/character/builds";

    private readonly IItemStore _items;
    private readonly GameData _data;

    public ItemWorkshop(IItemStore items, GameData data)
    {
        _items = items;
        _data = data;
    }

    public IReadOnlyList<WorkshopItem> List()
    {
        var drafts = _items.Drafts().ToDictionary(d => TextItemStore.Id(d.Item), d => d.Item, StringComparer.Ordinal);
        var live = _items.Live();
        WorkshopItem Row(ItemDraft item, string status, bool hasDraft) => new(
            TextItemStore.Id(item), Text(item, "name"), Text(item, "slot"), Text(item, "kind"), status, hasDraft);
        return live.Select(i => Row(i, "live", drafts.ContainsKey(TextItemStore.Id(i))))
            .Concat(drafts.Where(d => live.All(i => TextItemStore.Id(i) != d.Key)).Select(d => Row(d.Value, "draft", true)))
            .Concat(_items.Retired().Where(r => r.Kind == "item").Select(r =>
                _items.History(r.Id).LastOrDefault()?.Before is { } last
                    ? Row(last, "retired", false)
                    : new WorkshopItem(r.Id, r.Id, "", "", "retired", false)))
            .ToList();
    }

    public WorkshopCatalogue Catalogue()
    {
        var text = new ItemText(_data);
        var live = _items.Live();
        var bases = new Dictionary<string, LineTemplate>(StringComparer.Ordinal);
        var rows = new Dictionary<string, LineTemplate>(StringComparer.Ordinal);
        foreach (var item in live)
        {
            var id = TextItemStore.Id(item);
            if (_data.Items.Find(id) is not { } def)
            {
                continue;
            }

            var weapon = def.Weapon != null;
            var baseLines = item.Definition["base"] as JsonArray ?? new JsonArray();
            for (var i = 0; i < baseLines.Count && i < def.Base.Count; i++)
            {
                var effect = (JsonObject)baseLines[i]!;
                var param = effect["value"]?["$bal"]?.ToString();
                if (param is null)
                {
                    continue;
                }

                var numbers = item.Numbers.Where(n => n.Id == id && n.Param == param).ToList();
                bases.TryAdd($"{effect["type"]}:{effect["stat"]}", new LineTemplate(
                    $"{effect["type"]}:{effect["stat"]}", text.Describe(def.Base[i], weapon), "",
                    (JsonObject)effect.DeepClone(), numbers));
            }

            var rowLines = item.Definition["rows"] as JsonArray ?? new JsonArray();
            for (var i = 0; i < rowLines.Count && i < def.Rows.Count; i++)
            {
                var row = (JsonObject)rowLines[i]!;
                var effect = (JsonObject)row["effect"]!;
                var type = effect["type"]!.ToString();
                // Which skill and when are chosen on the page, so one line of each of these is enough.
                var cast = type == "trigger" && effect["effects"] is JsonArray done
                    && done.Count == 1 && done[0]!["type"]!.ToString() == "castSkill";
                var key = cast ? "cast-on-event"
                    : type == "skillLevel" && effect["skill"] != null ? "skill-level"
                    : effect.ToJsonString();
                var rowId = row["id"]!.ToString();
                var label = key == "cast-on-event" ? "ปล่อยสกิลเมื่อเกิดเหตุการณ์"
                    : key == "skill-level" ? "+เลเวลสกิล"
                    : text.Describe(def.Rows[i].Effect with { Value = def.Rows[i].Max }, weapon);
                rows.TryAdd(key, new LineTemplate(
                    key, label, rowId, (JsonObject)row.DeepClone(),
                    item.Numbers.Where(n => n.Id == id + "/" + rowId).ToList()));
            }
        }

        return new WorkshopCatalogue(
            _data.Items.Slots.Select(s => new Named(s.Id, s.Name)).ToList(),
            _data.Weapons.Select(w => new Named(w.Id, w.Name)).ToList(),
            Enum.GetNames<StatId>().Select(n => n.ToLowerInvariant()).ToList(),
            _data.Combat.Events.Events.Select(e => new Named(e.Id, e.Name)).ToList(),
            Conditions(live, text),
            _data.Skills.Concat(_data.ItemSkills).Select(s => new Named(s.Id, s.Name)).ToList(),
            bases.Values.ToList(), rows.Values.ToList(), _data.Items.Tiers.Select(t => t.Rows).ToList());
    }

    // A condition is written as a tag. Those items already use come first, spelled as they spell them.
    private IReadOnlyList<Named> Conditions(IReadOnlyList<ItemDraft> live, ItemText text) =>
        live.SelectMany(i => i.Definition["rows"] as JsonArray ?? new JsonArray())
            .SelectMany(r => r?["effect"]?["filter"]?["all"] as JsonArray ?? new JsonArray())
            .Select(t => t!.ToString())
            .Concat(_data.Combat.Tags.Tags.Select(t => t.Id))
            .GroupBy(text.TagName, StringComparer.Ordinal)
            .Select(g => new Named(g.First(), g.Key))
            .ToList();

    public WorkshopCheck Check(ItemDraft item)
    {
        var errors = new List<string>();
        var id = TextItemStore.Id(item);
        var before = _items.Live().FirstOrDefault(i => TextItemStore.Id(i) == id);
        if (!ContentValidator.IsId(id))
        {
            errors.Add("id: ใช้ได้แค่ a-z, 0-9 และ -");
        }

        if (Text(item, "name").Trim().Length == 0)
        {
            errors.Add("name: ต้องมีชื่อ");
        }

        if (_items.Retired().Any(r => r.Kind == "item" && r.Id == id))
        {
            errors.Add("id: ปลดระวางแล้ว ใช้ซ้ำไม่ได้");
        }

        errors.AddRange(NotAllowed(before, item));
        GameData? after = null;
        if (errors.Count == 0)
        {
            (after, var broken) = Load(_items.AsIf(id, item));
            errors.AddRange(broken);
        }

        var baseText = new List<string>();
        var rowText = new List<string>();
        if (after?.Items.Find(id) is { } def)
        {
            var text = new ItemText(after);
            baseText.AddRange(def.Base.Select(e => text.Describe(e, def.Weapon != null)));
            rowText.AddRange(def.Rows.Select(r => text.Range(r, def.Weapon != null)));
        }

        return new WorkshopCheck(errors, Warnings(item), Changes(before, item), baseText, rowText);
    }

    public SaveResult SaveDraft(ItemDraft item, string revision, string by) => _items.SaveDraft(item, revision, by);

    public SaveResult DeleteDraft(string id, string revision) => _items.DeleteDraft(id, revision);

    public SaveResult Publish(ItemDraft item, string revision, string by, string note)
    {
        var errors = Check(item).Errors;
        var id = TextItemStore.Id(item);
        return errors.Count > 0 ? Refused(errors)
            : _items.Publish(id, item, revision, by, revision.Length == 0 ? "publish" : "edit", note);
    }

    public SaveResult Retire(string id, string revision, string by, string note)
    {
        if (revision.Length == 0 || _items.Revision(id).Length == 0)
        {
            return new SaveResult(SaveStatus.Invalid, Message: "ไม่มีไอเทมนี้ในเกม");
        }

        var source = _items.AsIf(id, null);
        var errors = Load(source).Errors.ToList();
        errors.AddRange(source.Keys(Builds)
            .Where(k => source.Read(k).Text.Contains($"\"{id}\"", StringComparison.Ordinal))
            .Select(k => $"{k}: ยังมี build ที่ใส่ไอเทมนี้"));
        return errors.Count > 0 ? Refused(errors) : _items.Publish(id, null, revision, by, "retire", note);
    }

    /// <summary>Puts back what an item was before one of the changes in its history.</summary>
    public SaveResult Revert(string id, int entry, string revision, string by)
    {
        var history = _items.History(id);
        if (entry < 0 || entry >= history.Count || history[entry].Before is not { } old)
        {
            return new SaveResult(SaveStatus.Invalid, Message: "รายการนี้ย้อนไม่ได้");
        }

        var errors = Check(old).Errors;
        return errors.Count > 0 ? Refused(errors)
            : _items.Publish(id, old, revision, by, "revert", "ย้อนการแก้เมื่อ " + history[entry].At);
    }

    /// <summary>The data with this item in it, for a fight that saves nothing. Null when it would not load.</summary>
    public (GameData? Data, IReadOnlyList<string> Errors) With(ItemDraft item)
    {
        var check = Check(item);
        return check.Errors.Count > 0 ? (null, check.Errors) : Load(_items.AsIf(TextItemStore.Id(item), item));
    }

    private static SaveResult Refused(IEnumerable<string> errors) =>
        new(SaveStatus.Refused, Message: string.Join("\n", errors));

    // Everything that reads the data must still be able to.
    private static (GameData? Data, IReadOnlyList<string> Errors) Load(IContentSource source)
    {
        try
        {
            var data = GameData.Load(source);
            var errors = source.Has(StableIds.LockKey)
                ? StableIds.Check(source).Select(e => e.ToString()).ToList()
                : new List<string>();
            return (errors.Count == 0 ? data : null, errors);
        }
        catch (GameDataException e)
        {
            return (null, e.Errors.Select(x => x.ToString()).ToList());
        }
    }

    // Sets and unique items are made in the data itself: here only their numbers and words change.
    private static IEnumerable<string> NotAllowed(ItemDraft? before, ItemDraft item)
    {
        if (before is null)
        {
            if (Text(item, "kind") != Common)
            {
                yield return "kind: สร้างใหม่ได้เฉพาะชนิดทั่วไป";
            }

            yield break;
        }

        if (Text(item, "kind") != Text(before, "kind"))
        {
            yield return "kind: เปลี่ยนชนิดของไอเทมที่ใช้จริงไม่ได้";
        }
        else if (Text(item, "kind") != Common && !JsonNode.DeepEquals(Bare(before.Definition), Bare(item.Definition)))
        {
            yield return "ไอเทมชุดและเอกลักษณ์แก้ได้เฉพาะตัวเลขกับข้อความ";
        }
    }

    private static JsonObject Bare(JsonObject definition)
    {
        var copy = (JsonObject)definition.DeepClone();
        copy.Remove("name");
        copy.Remove("description");
        return copy;
    }

    // Slips, not rules: none of these stops an item being published.
    private IReadOnlyList<string> Warnings(ItemDraft item)
    {
        var id = TextItemStore.Id(item);
        var warnings = new List<string>();
        if (item.Definition["requires"] is not JsonObject { Count: > 0 })
        {
            warnings.Add("ไม่มีข้อกำหนด stat ใครก็ใส่ได้");
        }

        var others = _items.Live()
            .Where(i => TextItemStore.Id(i) != id && Text(i, "slot") == Text(item, "slot"))
            .SelectMany(Comparable)
            .ToLookup(n => n.Key, n => n.Value);
        foreach (var (key, value, label) in Comparable(item).Select(n => (n.Key, n.Value, n.Label)))
        {
            var like = others[key].ToList();
            if (like.Count > 1 && (value > like.Max() || value < like.Min()))
            {
                warnings.Add(
                    $"{label} = {value} {(value > like.Max() ? "สูง" : "ต่ำ")}กว่าทุกชิ้นในช่องเดียวกัน "
                    + $"({like.Min()} ถึง {like.Max()})");
            }
        }

        foreach (var row in item.Definition["rows"] as JsonArray ?? new JsonArray())
        {
            if (row?["effect"] is JsonObject effect && effect["type"]?.ToString() == "trigger"
                && effect["internalCooldownMs"] is null
                && (effect["effects"] as JsonArray ?? new JsonArray()).Any(e => e?["type"]?.ToString() == "castSkill"))
            {
                warnings.Add($"แถว {row["id"]}: ปล่อยสกิลได้โดยไม่มีเวลาพัก");
            }
        }

        return warnings;
    }

    // Numbers that mean the same on two items: a base value, or one end of a line with the same effect.
    private static IEnumerable<(string Key, int Value, string Label)> Comparable(ItemDraft item)
    {
        var id = TextItemStore.Id(item);
        var lines = item.Definition["rows"] as JsonArray ?? new JsonArray();
        foreach (var number in item.Numbers)
        {
            if (number.Id == id)
            {
                yield return (number.Param, number.Base, number.Param);
                continue;
            }

            var rowId = number.Id[(id.Length + 1)..];
            var effect = lines.FirstOrDefault(r => r?["id"]?.ToString() == rowId)?["effect"];
            if (effect != null && number.Param is "min" or "max")
            {
                var what = $"{effect["type"]}:{effect["stat"]}:{effect["filter"]?.ToJsonString()}";
                yield return (what + ":" + number.Param, number.Base, $"แถว {rowId} {number.Param}");
            }
        }
    }

    private static IReadOnlyList<string> Changes(ItemDraft? before, ItemDraft item)
    {
        if (before is null)
        {
            return new[] { "ไอเทมใหม่" };
        }

        var changes = new List<string>();
        foreach (var field in new[] { "name", "description", "slot", "weapon" })
        {
            if (Text(before, field) != Text(item, field))
            {
                changes.Add($"{field}: {Text(before, field)} → {Text(item, field)}");
            }
        }

        string Key(DraftNumber n) => n.Id + " " + n.Param;
        var old = before.Numbers.ToDictionary(Key, n => n.Base, StringComparer.Ordinal);
        var now = item.Numbers.GroupBy(Key).ToDictionary(g => g.Key, g => g.Last().Base, StringComparer.Ordinal);
        foreach (var key in old.Keys.Union(now.Keys).OrderBy(k => k, StringComparer.Ordinal))
        {
            var was = old.TryGetValue(key, out var a) ? a.ToString(CultureInfo.InvariantCulture) : "ไม่มี";
            var becomes = now.TryGetValue(key, out var b) ? b.ToString(CultureInfo.InvariantCulture) : "ไม่มี";
            if (was != becomes)
            {
                changes.Add($"{key}: {was} → {becomes}");
            }
        }

        var shape = Bare(before.Definition);
        var next = Bare(item.Definition);
        foreach (var field in new[] { "slot", "weapon" })
        {
            shape.Remove(field);
            next.Remove(field);
        }

        if (!JsonNode.DeepEquals(shape, next))
        {
            changes.Add("แถว ข้อกำหนด หรือเอฟเฟกต์เปลี่ยน");
        }

        return changes;
    }

    private static string Text(ItemDraft item, string field) => item.Definition[field]?.ToString() ?? "";
}
