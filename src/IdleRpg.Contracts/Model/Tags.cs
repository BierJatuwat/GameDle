using System;
using System.Collections.Generic;
using System.Linq;

namespace IdleRpg.Core;

/// <summary>
/// One way of classifying. A filled axis is written in the skill data; the others are read from
/// what happens. A required axis has exactly one tag on every hit of damage.
/// </summary>
public sealed record TagAxisDef(string Id, string Name, bool Filled, bool Required)
{
    /// <summary>"classId" makes one tag for every class, without listing them.</summary>
    public string? Source { get; init; }
}

/// <summary>A tag, and the wider ones of the same axis it is part of.</summary>
public sealed record TagDef(string Id, string Name, string Description, string Axis, IReadOnlyList<string> In)
{
    /// <summary>An element a build may choose.</summary>
    public bool Selectable { get; init; }

    /// <summary>What the element's damage modifier is called after; the id when not set.</summary>
    public string? StatCode { get; init; }
}

/// <summary>
/// A set of tags, each with everything wider than it. Immutable. Equality means the very same set, not
/// merely the same tags.
/// </summary>
public readonly struct TagSet : IEquatable<TagSet>
{
    private readonly ulong[]? _bits;

    private TagSet(ulong[] bits) => _bits = bits;

    public static TagSet Empty => default;

    public bool IsEmpty => _bits is null || _bits.All(b => b == 0);

    public bool Equals(TagSet other) => ReferenceEquals(_bits, other._bits);

    public override bool Equals(object? obj) => obj is TagSet other && Equals(other);

    // Sets come out of caches, so the same set is the same array.
    public override int GetHashCode() => _bits is null ? 0 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(_bits);

    public bool Contains(int index) =>
        _bits is not null && index >= 0 && index / 64 < _bits.Length && (_bits[index / 64] & (1UL << (index % 64))) != 0;

    public TagSet Union(TagSet other)
    {
        if (other._bits is null)
        {
            return this;
        }

        if (_bits is null)
        {
            return other;
        }

        var bits = new ulong[Math.Max(_bits.Length, other._bits.Length)];
        for (var i = 0; i < bits.Length; i++)
        {
            bits[i] = (i < _bits.Length ? _bits[i] : 0) | (i < other._bits.Length ? other._bits[i] : 0);
        }

        return new TagSet(bits);
    }

    // The union of several sets with one allocation.
    internal static TagSet Gather(int size, TagSet[] sets, IReadOnlyList<int> indices)
    {
        var bits = new ulong[(size + 63) / 64];
        for (var i = 0; i < indices.Count; i++)
        {
            var index = indices[i];
            if (index < 0)
            {
                continue;
            }

            var other = sets[index]._bits!;
            for (var word = 0; word < bits.Length; word++)
            {
                bits[word] |= other[word];
            }
        }

        return new TagSet(bits);
    }

    internal static TagSet Of(int size, IEnumerable<int> indices)
    {
        var bits = new ulong[(size + 63) / 64];
        foreach (var index in indices)
        {
            bits[index / 64] |= 1UL << (index % 64);
        }

        return new TagSet(bits);
    }
}

/// <summary>Tags wanted and unwanted, as written in the data. Empty lists ask for nothing.</summary>
public sealed record TagFilterDef(IReadOnlyList<string> All, IReadOnlyList<string> Any, IReadOnlyList<string> None)
{
    public static TagFilterDef Nothing { get; } =
        new TagFilterDef(Array.Empty<string>(), Array.Empty<string>(), Array.Empty<string>());
}

/// <summary>A filter with its tags looked up. The default one matches everything.</summary>
public sealed class TagFilter
{
    private readonly int[] _all;
    private readonly int[] _any;
    private readonly int[] _none;

    internal TagFilter(int[] all, int[] any, int[] none)
    {
        _all = all;
        _any = any;
        _none = none;
    }

    public static TagFilter Everything { get; } = new TagFilter(new int[0], new int[0], new int[0]);

    public bool Matches(TagSet tags)
    {
        foreach (var index in _all)
        {
            if (!tags.Contains(index))
            {
                return false;
            }
        }

        foreach (var index in _none)
        {
            if (tags.Contains(index))
            {
                return false;
            }
        }

        if (_any.Length == 0)
        {
            return true;
        }

        foreach (var index in _any)
        {
            if (tags.Contains(index))
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>
/// Every tag of the game. An id is unique within its axis; a reference is the bare id, or
/// "axis:id" where two axes use the same word. Immutable.
/// </summary>
public sealed class TagRegistry
{
    private readonly Dictionary<string, int> _byKey = new Dictionary<string, int>(StringComparer.Ordinal);
    private readonly Dictionary<string, List<int>> _byId = new Dictionary<string, List<int>>(StringComparer.Ordinal);
    private readonly TagSet[] _closures;

    /// <summary>The data must already be valid: known axes and parents, and no cycle.</summary>
    public TagRegistry(
        IReadOnlyList<TagAxisDef> axes, IReadOnlyList<TagDef> tags, IReadOnlyList<ClassId>? classes = null)
    {
        Axes = axes;
        var all = tags.ToList();
        foreach (var axis in axes.Where(a => a.Source == "classId"))
        {
            all.AddRange((classes ?? Array.Empty<ClassId>()).Select(c => new TagDef(
                ClassTag(c), c.ToString(), c.ToString(), axis.Id, Array.Empty<string>())));
        }

        Tags = all;
        for (var i = 0; i < all.Count; i++)
        {
            _byKey[Key(all[i].Axis, all[i].Id)] = i;
            if (!_byId.TryGetValue(all[i].Id, out var list))
            {
                _byId[all[i].Id] = list = new List<int>();
            }

            list.Add(i);
        }

        _closures = new TagSet[all.Count];
        for (var i = 0; i < all.Count; i++)
        {
            var found = new SortedSet<int>();
            var open = new Stack<int>();
            open.Push(i);
            while (open.Count > 0)
            {
                var index = open.Pop();
                if (!found.Add(index))
                {
                    continue;
                }

                foreach (var parent in all[index].In)
                {
                    open.Push(_byKey[Key(all[index].Axis, parent)]);
                }
            }

            _closures[i] = TagSet.Of(all.Count, found);
        }
    }

    public static TagRegistry None { get; } = new TagRegistry(new TagAxisDef[0], new TagDef[0]);

    public IReadOnlyList<TagAxisDef> Axes { get; }

    public IReadOnlyList<TagDef> Tags { get; }

    public static string ClassTag(ClassId id) => id.ToString().ToLowerInvariant();

    /// <summary>-1 when the axis has no such tag.</summary>
    public int IndexOf(string axis, string id) => _byKey.TryGetValue(Key(axis, id), out var index) ? index : -1;

    /// <summary>The tag a reference names; -1 when unknown, -2 when two axes have it.</summary>
    public int Resolve(string reference)
    {
        var colon = reference.IndexOf(':');
        if (colon >= 0)
        {
            return IndexOf(reference.Substring(0, colon), reference.Substring(colon + 1));
        }

        return !_byId.TryGetValue(reference, out var list) ? -1 : list.Count > 1 ? -2 : list[0];
    }

    /// <summary>The tag a skill writes down: looked up among the filled axes only.</summary>
    public int Written(string reference)
    {
        if (reference.IndexOf(':') >= 0)
        {
            var named = Resolve(reference);
            return named >= 0 && IsFilled(named) ? named : -1;
        }

        if (!_byId.TryGetValue(reference, out var list))
        {
            return -1;
        }

        var filled = list.Where(IsFilled).ToList();
        return filled.Count == 0 ? -1 : filled.Count > 1 ? -2 : filled[0];
    }

    /// <summary>The tag and every wider one.</summary>
    public TagSet With(int index) => index < 0 ? TagSet.Empty : _closures[index];

    public TagSet With(string axis, string id) => With(IndexOf(axis, id));

    /// <summary>The tags at the given places, each with its wider ones, as one set.</summary>
    public TagSet Combine(IReadOnlyList<int> indices) => TagSet.Gather(Tags.Count, _closures, indices);

    public bool Has(TagSet set, string axis, string id) => set.Contains(IndexOf(axis, id));

    /// <summary>The tags of a set, in registry order.</summary>
    public IEnumerable<TagDef> In(TagSet set)
    {
        for (var i = 0; i < Tags.Count; i++)
        {
            if (set.Contains(i))
            {
                yield return Tags[i];
            }
        }
    }

    public TagFilter Compile(TagFilterDef filter)
    {
        int[] Indices(IReadOnlyList<string> references) => references.Select(r =>
        {
            var index = Resolve(r);
            return index >= 0 ? index : throw new ArgumentException($"'{r}' is not one tag of the registry.");
        }).ToArray();

        return new TagFilter(Indices(filter.All), Indices(filter.Any), Indices(filter.None));
    }

    private bool IsFilled(int index) => Axes.Any(a => a.Id == Tags[index].Axis && a.Filled);

    private static string Key(string axis, string id) => axis + ":" + id;
}

/// <summary>Something that happens in a fight, and the wider events it is part of.</summary>
public sealed record EventDef(string Id, string Name, string Description, IReadOnlyList<string> In)
{
    public const string Doer = "doer";
    public const string Receiver = "receiver";
    public const string Any = "any";

    /// <summary>Who hears it: the one who does it, the one it is done to, or either.</summary>
    public string View { get; init; } = Any;
}

/// <summary>Every event a trigger can listen for. Immutable.</summary>
public sealed class EventRegistry
{
    private readonly Dictionary<string, EventDef> _byId;
    private readonly Dictionary<string, IReadOnlyList<string>> _closures =
        new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);

    /// <summary>The data must already be valid: known parents and no cycle.</summary>
    public EventRegistry(IReadOnlyList<EventDef> events)
    {
        Events = events;
        _byId = events.ToDictionary(e => e.Id, StringComparer.Ordinal);
        foreach (var e in events)
        {
            var found = new List<string>();
            var open = new Queue<string>();
            open.Enqueue(e.Id);
            while (open.Count > 0)
            {
                var id = open.Dequeue();
                if (found.Contains(id))
                {
                    continue;
                }

                found.Add(id);
                foreach (var parent in _byId[id].In)
                {
                    open.Enqueue(parent);
                }
            }

            _closures[e.Id] = found;
        }
    }

    public static EventRegistry None { get; } = new EventRegistry(new EventDef[0]);

    public IReadOnlyList<EventDef> Events { get; }

    public bool Has(string id) => _byId.ContainsKey(id);

    public string View(string id) => _byId.TryGetValue(id, out var found) ? found.View : EventDef.Any;

    /// <summary>The event itself first, then every wider one.</summary>
    public IReadOnlyList<string> Including(string id) =>
        _closures.TryGetValue(id, out var found) ? found : new[] { id };
}
