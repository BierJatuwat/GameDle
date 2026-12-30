using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using IdleRpg.Core;

namespace IdleRpg.Data.Parsing;

/// <summary>definitions/shared/tags.json and events.json.</summary>
internal static class TagParser
{
    public static TagRegistry? ParseTags(
        JsonContext context, JsonElement root, IReadOnlyList<ClassId>? classes = null)
    {
        var o = JsonObject.From(context, root, "", "");
        if (o == null)
        {
            return null;
        }

        var axes = o.Objects("axes", a =>
        {
            a.UseOwnId();
            var axis = new TagAxisDef(a.String("id"), a.String("name"), a.OptionalBool("filled"), a.OptionalBool("required"))
            {
                Source = a.OptionalString("source"),
            };
            a.Finish();
            return axis;
        });
        var tags = o.Objects("tags", t =>
        {
            t.UseOwnId();
            var tag = new TagDef(
                t.String("id"), t.String("name"), t.String("description"), t.String("axis"),
                t.Has("in") ? t.StringList("in") : Array.Empty<string>())
            {
                Selectable = t.OptionalBool("selectable"),
                StatCode = t.OptionalString("statCode"),
            };
            t.Finish();
            return tag;
        });
        o.Finish();

        var sound = true;
        void Fail(string id, string field, string message)
        {
            context.Error(id, field, message);
            sound = false;
        }

        foreach (var repeated in axes.GroupBy(a => a.Id).Where(g => g.Count() > 1))
        {
            Fail(repeated.Key, "id", "two axes have this id");
        }

        foreach (var repeated in tags.GroupBy(t => t.Axis + ":" + t.Id).Where(g => g.Count() > 1))
        {
            Fail(repeated.Key, "id", "two tags of the axis have this id");
        }

        foreach (var tag in tags)
        {
            if (axes.All(a => a.Id != tag.Axis))
            {
                Fail(tag.Id, "axis", $"unknown axis '{tag.Axis}'");
            }

            foreach (var parent in tag.In)
            {
                if (tags.All(t => t.Axis != tag.Axis || t.Id != parent))
                {
                    Fail(tag.Id, "in", tags.Any(t => t.Id == parent)
                        ? $"'{parent}' belongs to another axis"
                        : $"unknown tag '{parent}'");
                }
            }
        }

        if (sound)
        {
            var byKey = tags.ToDictionary(t => t.Axis + ":" + t.Id, StringComparer.Ordinal);
            foreach (var tag in tags)
            {
                if (Circles(tag.Axis + ":" + tag.Id, k => byKey[k].In.Select(p => byKey[k].Axis + ":" + p)))
                {
                    Fail(tag.Id, "in", "the parents go round in a circle");
                }
            }
        }

        return sound ? new TagRegistry(axes, tags, classes) : null;
    }

    public static EventRegistry? ParseEvents(JsonContext context, JsonElement root)
    {
        var events = JsonObject.RootList(context, root, e =>
        {
            var found = new EventDef(
                e.String("id"), e.String("name"), e.String("description"),
                e.Has("in") ? e.StringList("in") : Array.Empty<string>())
            {
                View = e.Has("view") ? e.String("view") : EventDef.Any,
            };
            if (found.View is not (EventDef.Doer or EventDef.Receiver or EventDef.Any))
            {
                e.Error("view", "must be doer, receiver or any");
            }

            e.Finish();
            return found;
        });

        var sound = true;
        foreach (var repeated in events.GroupBy(e => e.Id).Where(g => g.Count() > 1))
        {
            context.Error(repeated.Key, "id", "two events have this id");
            sound = false;
        }

        foreach (var e in events)
        {
            foreach (var parent in e.In.Where(p => events.All(x => x.Id != p)))
            {
                context.Error(e.Id, "in", $"unknown event '{parent}'");
                sound = false;
            }
        }

        if (sound)
        {
            var byId = events.ToDictionary(e => e.Id, StringComparer.Ordinal);
            foreach (var e in events.Where(e => Circles(e.Id, k => byId[k].In)))
            {
                context.Error(e.Id, "in", "the parents go round in a circle");
                sound = false;
            }
        }

        return sound ? new EventRegistry(events) : null;
    }

    // Whether going up from start comes back to it.
    private static bool Circles(string start, Func<string, IEnumerable<string>> parents)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var open = new Stack<string>(parents(start));
        while (open.Count > 0)
        {
            var next = open.Pop();
            if (next == start)
            {
                return true;
            }

            if (seen.Add(next))
            {
                foreach (var parent in parents(next))
                {
                    open.Push(parent);
                }
            }
        }

        return false;
    }
}
