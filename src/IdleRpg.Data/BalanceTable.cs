using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;

namespace IdleRpg.Data;

/// <summary>
/// The balance numbers of one kind of definition, read from CSV files with the columns
/// id,param,base,perLevel,unit. A definition names a number with {"$bal": "param"} (the base
/// column) or {"$perLevel": "param"}; the id is that of the nearest object holding the reference.
/// </summary>
internal sealed class BalanceTable
{
    private const string Header = "id,param,base,perLevel,unit";

    private static readonly string[] Units = { "bp", "ms", "flat" };

    private sealed class Cell
    {
        public string File = "";
        public int? Value;
        public bool Used;
    }

    private readonly Dictionary<(string Id, string Param, bool PerLevel), Cell> _cells =
        new Dictionary<(string, string, bool), Cell>();

    private readonly List<(string Id, string Param, bool PerLevel)> _order =
        new List<(string, string, bool)>();

    private readonly List<DataError> _errors;

    /// <param name="files">The keys of the CSV documents.</param>
    public BalanceTable(IContentSource source, IEnumerable<string> files, List<DataError> errors)
    {
        _errors = errors;
        var seen = new HashSet<(string, string)>();
        foreach (var file in files)
        {
            string[] lines;
            try
            {
                lines = Lines(source.Read(file).Text);
            }
            catch (ContentUnreadableException e)
            {
                errors.Add(new DataError(file, "", "", e.Message));
                continue;
            }

            if (lines.Length == 0 || lines[0].Trim() != Header)
            {
                errors.Add(new DataError(file, "", "", $"the first line must be {Header}"));
                continue;
            }

            for (var i = 1; i < lines.Length; i++)
            {
                if (lines[i].Trim().Length == 0)
                {
                    continue;
                }

                var parts = lines[i].Split(',').Select(p => p.Trim()).ToArray();
                if (parts.Length != 5 || parts[0].Length == 0 || parts[1].Length == 0)
                {
                    errors.Add(new DataError(file, "", "", $"line {i + 1} needs {Header}"));
                    continue;
                }

                var (id, param) = (parts[0], parts[1]);
                if (!seen.Add((id, param)))
                {
                    errors.Add(new DataError(file, id, param, "listed more than once"));
                    continue;
                }

                if (!Units.Contains(parts[4]))
                {
                    errors.Add(new DataError(file, id, param, $"unknown unit '{parts[4]}'"));
                }

                if (parts[2].Length == 0 && parts[3].Length == 0)
                {
                    errors.Add(new DataError(file, id, param, "has no value"));
                }

                Add(file, (id, param, false), parts[2]);
                Add(file, (id, param, true), parts[3]);
            }
        }
    }

    private static string[] Lines(string text)
    {
        var lines = new List<string>();
        using var reader = new StringReader(text);
        while (reader.ReadLine() is { } line)
        {
            lines.Add(line);
        }

        return lines.ToArray();
    }

    /// <summary>A copy of the definition with every reference replaced by its number.</summary>
    public JsonNode? Resolve(JsonNode? node, string file, string id = "")
    {
        switch (node)
        {
            case JsonArray array:
                return new JsonArray(array.Select(item => Resolve(item, file, id)).ToArray());
            case JsonObject o:
                if (o.Count == 1 && (o.ContainsKey("$bal") || o.ContainsKey("$perLevel")))
                {
                    return Lookup(o, file, id);
                }

                var own = Text(o["id"]) ?? Text(o["$id"]) ?? id;
                var copy = new JsonObject();
                foreach (var property in o)
                {
                    if (property.Key != "$id")
                    {
                        copy[property.Key] = Resolve(property.Value, file, own);
                    }
                }

                return copy;
            default:
                return node == null ? null : JsonNode.Parse(node.ToJsonString());
        }
    }

    /// <summary>Call once every definition of this kind has been resolved.</summary>
    public void ReportUnused()
    {
        foreach (var key in _order)
        {
            var cell = _cells[key];
            if (!cell.Used)
            {
                var column = key.PerLevel ? "perLevel" : "base";
                _errors.Add(new DataError(cell.File, key.Id, key.Param, $"no definition uses the {column} value"));
            }
        }
    }

    private void Add(string file, (string Id, string Param, bool PerLevel) key, string text)
    {
        if (text.Length == 0)
        {
            return;
        }

        var cell = new Cell { File = file };
        if (int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value))
        {
            cell.Value = value;
        }
        else
        {
            _errors.Add(new DataError(file, key.Id, key.Param, $"'{text}' is not a whole number"));
        }

        _cells[key] = cell;
        _order.Add(key);
    }

    private JsonNode? Lookup(JsonObject reference, string file, string id)
    {
        var perLevel = reference.ContainsKey("$perLevel");
        var param = Text(reference[perLevel ? "$perLevel" : "$bal"]) ?? "";
        if (_cells.TryGetValue((id, param, perLevel), out var cell))
        {
            cell.Used = true;
            return cell.Value is int value ? JsonValue.Create(value) : null;
        }

        var column = perLevel ? "perLevel" : "base";
        _errors.Add(new DataError(file, id, param, $"no {column} value in the balance files"));
        return null;
    }

    private static string? Text(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
}
