using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace IdleRpg.Data;

/// <summary>The data as it lies on disk: a key is the path of a file under one directory.</summary>
public class FileContentSource : IContentSource
{
    public FileContentSource(string directory)
    {
        Root = Path.GetFullPath(directory);
    }

    protected string Root { get; }

    public IReadOnlyList<string> Keys(string under)
    {
        var full = under.Length == 0 ? Root : Resolve(under);
        if (!Directory.Exists(full))
        {
            return Array.Empty<string>();
        }

        var prefix = under.Length == 0 ? "" : under + "/";
        return Directory.GetFiles(full, "*", SearchOption.AllDirectories)
            .Select(f => prefix + f.Substring(full.Length).Replace('\\', '/').TrimStart('/'))
            .OrderBy(k => k, StringComparer.Ordinal)
            .ToList();
    }

    public bool Has(string key) => File.Exists(Resolve(key));

    public ContentDocument Read(string key)
    {
        try
        {
            var bytes = File.ReadAllBytes(Resolve(key));
            // The reader drops a byte order mark, as reading the file as text would.
            using var reader = new StreamReader(new MemoryStream(bytes), Encoding.UTF8, true);
            return new ContentDocument(key, reader.ReadToEnd(), Hash(bytes));
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            throw new ContentUnreadableException(e.Message, e);
        }
    }

    public string Revision(string key) => Has(key) ? Hash(File.ReadAllBytes(Resolve(key))) : "";

    // No key leads out of the directory.
    protected string Resolve(string key)
    {
        var parts = key.Split('/');
        if (parts.Any(p => p.Length == 0 || p == "." || p == ".." || p.IndexOfAny(new[] { '\\', ':' }) >= 0))
        {
            throw new ArgumentException($"'{key}' is not a key of the data");
        }

        return Path.Combine(Root, Path.Combine(parts));
    }

    private static string Hash(byte[] bytes)
    {
        using var sha = SHA256.Create();
        return string.Concat(sha.ComputeHash(bytes).Select(b => b.ToString("x2")));
    }
}

/// <summary>
/// Saves to disk. A document is written beside itself and then put in place, so a reader never sees half of
/// one; and when one of several changes fails, those already made are undone.
/// </summary>
public sealed class FileContentStore : FileContentSource, IContentStore
{
    private readonly object _writing = new object();

    public FileContentStore(string directory)
        : base(directory)
    {
    }

    public ContentCommit Apply(IReadOnlyList<ContentChange> changes)
    {
        foreach (var change in changes)
        {
            Check(change.Key);
        }

        if (changes.Select(c => c.Key).Distinct(StringComparer.Ordinal).Count() != changes.Count)
        {
            throw new ArgumentException("one key is changed twice");
        }

        lock (_writing)
        {
            foreach (var change in changes)
            {
                var now = Revision(change.Key);
                if (now != change.Revision || (change.Text == null && now.Length == 0))
                {
                    return ContentCommit.Refused(change.Key, now);
                }
            }

            var before = changes
                .Select(c => (Path: Resolve(c.Key), Old: Has(c.Key) ? File.ReadAllBytes(Resolve(c.Key)) : null))
                .ToList();
            var written = new List<string>();
            var done = 0;
            try
            {
                // Everything is written out before anything is put in place.
                foreach (var change in changes)
                {
                    if (change.Text != null)
                    {
                        var path = Resolve(change.Key);
                        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                        written.Add(path + ".tmp");
                        File.WriteAllText(path + ".tmp", change.Text);
                    }
                }

                foreach (var change in changes)
                {
                    var path = Resolve(change.Key);
                    if (change.Text == null)
                    {
                        File.Delete(path);
                    }
                    else if (File.Exists(path))
                    {
                        File.Replace(path + ".tmp", path, null);
                    }
                    else
                    {
                        File.Move(path + ".tmp", path);
                    }

                    done++;
                }
            }
            catch
            {
                foreach (var (path, old) in before.Take(done))
                {
                    if (old == null)
                    {
                        File.Delete(path);
                    }
                    else
                    {
                        File.WriteAllBytes(path, old);
                    }
                }

                foreach (var temporary in written.Where(File.Exists))
                {
                    File.Delete(temporary);
                }

                throw;
            }

            return ContentCommit.Made(changes.ToDictionary(c => c.Key, c => Revision(c.Key), StringComparer.Ordinal));
        }
    }

    // What is saved is named in small letters, digits, hyphens and dots, so no name means two things.
    private static void Check(string key)
    {
        if (key.Split('/').Any(p => p.Length == 0 || p[0] == '.'
            || p.Any(c => !(c >= 'a' && c <= 'z') && !(c >= '0' && c <= '9') && c != '-' && c != '.')))
        {
            throw new ArgumentException($"'{key}' is not a key that can be saved");
        }
    }
}
