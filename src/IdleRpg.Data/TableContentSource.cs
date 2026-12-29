using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace IdleRpg.Data;

/// <summary>
/// The data read back out of tables held in memory, as a database reader would hand it to the game. What a
/// database does to jsonb, the order of an object's fields, has already been done to the bodies.
/// </summary>
public sealed class TableContentSource : IContentSource
{
    private readonly SortedDictionary<string, ContentDocument> _documents =
        new SortedDictionary<string, ContentDocument>(StringComparer.Ordinal);

    public TableContentSource(ContentTables tables)
    {
        var bodies = new Dictionary<string, List<(int Position, string Body)>>(StringComparer.Ordinal);
        foreach (var table in tables.All.Where(t => t.Columns.Any(c => c.Name == "position")))
        {
            foreach (var row in table.Rows)
            {
                var document = (string)table.Value(row, "document")!;
                if (!bodies.TryGetValue(document, out var list))
                {
                    bodies.Add(document, list = new List<(int, string)>());
                }

                var text = table.Name == "balance_numbers"
                    ? string.Join(",", new[] { "id", "param", "base", "per_level", "unit" }.Select(c => table.Value(row, c)))
                    : (string)table.Value(row, "body")!;
                list.Add(((int)table.Value(row, "position")!, text));
            }
        }

        var documents = tables["documents"];
        foreach (var row in documents.Rows)
        {
            var key = (string)documents.Value(row, "document")!;
            var shape = (string)documents.Value(row, "shape")!;
            var parts = bodies.TryGetValue(key, out var found)
                ? found.OrderBy(p => p.Position).Select(p => p.Body).ToList()
                : new List<string>();
            var text = shape switch
            {
                "object" => (string)documents.Value(row, "body")!,
                "entity" => parts.Single(),
                "list" => "[" + string.Join(",", parts) + "]",
                "balance" => string.Join("\n", parts.Prepend("id,param,base,perLevel,unit")) + "\n",
                _ => throw new ContentUnreadableException($"{key} has the unknown shape '{shape}'"),
            };
            _documents.Add(key, new ContentDocument(key, text, Hash(text)));
        }
    }

    public IReadOnlyList<string> Keys(string under) =>
        _documents.Keys.Where(k => under.Length == 0 || k.StartsWith(under + "/", StringComparison.Ordinal)).ToList();

    public bool Has(string key) => _documents.ContainsKey(key);

    public ContentDocument Read(string key) =>
        _documents.TryGetValue(key, out var found)
            ? found
            : throw new ContentUnreadableException($"there is no '{key}'");

    public string Revision(string key) => _documents.TryGetValue(key, out var found) ? found.Revision : "";

    private static string Hash(string text)
    {
        using var sha = SHA256.Create();
        return string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(text)).Select(b => b.ToString("x2")));
    }
}
