using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace IdleRpg.Data;

/// <summary>
/// One short name for a whole set of game data: the same data gives the same version wherever it is kept.
/// The order documents are listed in, spacing, line endings, the order of an object's fields and the order of
/// a balance table's lines make no difference; any number or definition does.
/// </summary>
public static class ContentVersion
{
    private static readonly string[] Folders = { "balance", "content", "definitions" };

    // How things are drawn is beside the rules: changing it leaves results as they are.
    private const string Looks = "definitions/looks/";

    public static string Of(IContentSource source)
    {
        var all = new StringBuilder();
        foreach (var key in Folders.SelectMany(source.Keys).Where(k => !k.StartsWith(Looks, StringComparison.Ordinal))
            .OrderBy(k => k, StringComparer.Ordinal))
        {
            var text = key.EndsWith(".json", StringComparison.Ordinal) ? Json(source.Read(key).Text)
                : key.EndsWith(".csv", StringComparison.Ordinal) ? Csv(source.Read(key).Text)
                : null;
            if (text != null)
            {
                all.Append(key).Append('\n').Append(text).Append('\n');
            }
        }

        using var sha = SHA256.Create();
        return string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(all.ToString())).Select(b => b.ToString("x2")));
    }

    /// <summary>JSON with no spacing and every object's fields in order. Text that is not JSON stays as it is.</summary>
    private static string Json(string text)
    {
        try
        {
            using var document = JsonDocument.Parse(text);
            return Canonical(document.RootElement);
        }
        catch (JsonException)
        {
            return text.Replace("\r\n", "\n");
        }
    }

    internal static string Canonical(JsonElement value)
    {
        var written = new StringBuilder();
        Write(written, value);
        return written.ToString();
    }

    private static void Write(StringBuilder to, JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                to.Append('{');
                var first = true;
                foreach (var property in value.EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal))
                {
                    to.Append(first ? "" : ",");
                    first = false;
                    to.Append(JsonSerializer.Serialize(property.Name)).Append(':');
                    Write(to, property.Value);
                }

                to.Append('}');
                break;
            case JsonValueKind.Array:
                to.Append('[');
                var started = false;
                foreach (var item in value.EnumerateArray())
                {
                    to.Append(started ? "," : "");
                    started = true;
                    Write(to, item);
                }

                to.Append(']');
                break;
            case JsonValueKind.String:
                to.Append(JsonSerializer.Serialize(value.GetString()));
                break;
            default:
                to.Append(value.GetRawText());
                break;
        }
    }

    private static string Csv(string text)
    {
        var lines = text.Split('\n')
            .Select(l => string.Join(",", l.Split(',').Select(c => c.Trim())))
            .Where(l => l.Length > 0)
            .ToList();
        // The first line names the columns; the rest are found by name, not by place.
        return string.Join("\n", lines.Take(1).Concat(lines.Skip(1).OrderBy(l => l, StringComparer.Ordinal)));
    }
}
