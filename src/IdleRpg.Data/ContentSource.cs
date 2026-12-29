using System;
using System.Collections.Generic;

namespace IdleRpg.Data;

/// <summary>
/// One document of the game's data. A key is its name inside the data, parts joined by "/", such as
/// "definitions/items/items.json". Revision changes whenever the document does.
/// </summary>
public sealed class ContentDocument
{
    public ContentDocument(string key, string text, string revision)
    {
        Key = key;
        Text = text;
        Revision = revision;
    }

    public string Key { get; }

    public string Text { get; }

    public string Revision { get; }
}

/// <summary>A document that is there but cannot be had, or one asked for that is not there.</summary>
public sealed class ContentUnreadableException : Exception
{
    public ContentUnreadableException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}

/// <summary>Where the game's data is read from. Nothing else reads it.</summary>
public interface IContentSource
{
    /// <summary>Every key that begins with "under/", at any depth, in ordinal order; all of them for "".</summary>
    IReadOnlyList<string> Keys(string under);

    bool Has(string key);

    /// <summary>Throws ContentUnreadableException when it cannot be had.</summary>
    ContentDocument Read(string key);

    /// <summary>The revision of a document as it is now; "" for one that is not there.</summary>
    string Revision(string key);
}

/// <summary>
/// One change to make. A null text takes the document away. Revision is the one the change started from,
/// "" for a document that should not be there yet.
/// </summary>
public sealed class ContentChange
{
    public ContentChange(string key, string? text, string revision)
    {
        Key = key;
        Text = text;
        Revision = revision;
    }

    public string Key { get; }

    public string? Text { get; }

    public string Revision { get; }
}

/// <summary>What came of a set of changes: either all were made, or none.</summary>
public sealed class ContentCommit
{
    private ContentCommit(string? conflict, IReadOnlyDictionary<string, string> revisions)
    {
        Conflict = conflict;
        Revisions = revisions;
    }

    /// <summary>The first key that had changed since it was read; null when the changes were made.</summary>
    public string? Conflict { get; }

    public bool Saved => Conflict == null;

    /// <summary>The revision of each key changed, as it is now; on a conflict, that of the key in the way.</summary>
    public IReadOnlyDictionary<string, string> Revisions { get; }

    public static ContentCommit Made(IReadOnlyDictionary<string, string> revisions) =>
        new ContentCommit(null, revisions);

    public static ContentCommit Refused(string key, string now) =>
        new ContentCommit(key, new Dictionary<string, string> { [key] = now });
}

public interface IContentStore : IContentSource
{
    /// <summary>Throws ArgumentException for a key the store will not take.</summary>
    ContentCommit Apply(IReadOnlyList<ContentChange> changes);
}
