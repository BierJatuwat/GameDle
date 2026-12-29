using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace IdleRpg.Data.Parsing;

internal sealed class JsonContext
{
    private readonly List<DataError> _errors;

    public JsonContext(string file, List<DataError> errors)
    {
        File = file;
        _errors = errors;
    }

    public string File { get; }

    /// <summary>Every skill an effect may name; set while item data is read.</summary>
    public Func<string, IdleRpg.Core.SkillDef?> Skills { get; set; } = _ => null;

    /// <summary>The skills only items give.</summary>
    public Func<string, IdleRpg.Core.SkillDef?> ItemSkills { get; set; } = _ => null;

    public IReadOnlyList<IdleRpg.Core.RuleDef> Rules { get; set; } = Array.Empty<IdleRpg.Core.RuleDef>();

    /// <summary>Item skills belong to no class.</summary>
    public bool Classless { get; set; }

    public void Error(string id, string field, string message) =>
        _errors.Add(new DataError(File, id, field, message));
}

/// <summary>
/// Strict reader over one JSON object. Each getter reports its own problem and returns a
/// placeholder so parsing continues; Finish reports fields nothing asked for.
/// </summary>
internal sealed class JsonObject
{
    public const int TimeStepMs = 100;

    private readonly JsonContext _context;
    private readonly Dictionary<string, JsonElement> _fields = new Dictionary<string, JsonElement>();
    private readonly List<string> _order = new List<string>();
    private readonly HashSet<string> _read = new HashSet<string>();
    private readonly string _path;

    private JsonObject(JsonContext context, JsonElement element, string id, string path)
    {
        _context = context;
        Id = id;
        _path = path;
        foreach (var property in element.EnumerateObject())
        {
            if (_fields.ContainsKey(property.Name))
            {
                Error(property.Name, "field appears twice");
            }
            else
            {
                _order.Add(property.Name);
            }

            _fields[property.Name] = property.Value;
        }
    }

    public string Id { get; set; }

    public JsonContext Context => _context;

    public static JsonObject? From(JsonContext context, JsonElement element, string id, string path)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            context.Error(id, path, "expected an object");
            return null;
        }

        return new JsonObject(context, element, id, path);
    }

    /// <summary>Parses a root array whose items are identified by their "id".</summary>
    public static List<T> RootList<T>(JsonContext context, JsonElement root, Func<JsonObject, T> parse)
    {
        var result = new List<T>();
        if (root.ValueKind != JsonValueKind.Array)
        {
            context.Error("", "", "expected an array");
            return result;
        }

        var index = 0;
        foreach (var item in root.EnumerateArray())
        {
            var obj = From(context, item, "#" + index, "");
            if (obj != null)
            {
                obj.UseOwnId();
                result.Add(parse(obj));
                obj.Finish();
            }

            index++;
        }

        return result;
    }

    /// <summary>Errors from here on name this object's "id" field, when it has one.</summary>
    public void UseOwnId()
    {
        if (_fields.TryGetValue("id", out var id) && id.ValueKind == JsonValueKind.String)
        {
            Id = id.GetString()!;
        }
    }

    public void Error(string field, string message) => _context.Error(Id, FieldPath(field), message);

    public bool Has(string field) => _fields.ContainsKey(field);

    public string String(string field) =>
        TryGet(field, JsonValueKind.String, "a string", out var value) ? value.GetString()! : "";

    public string? OptionalString(string field) => Has(field) ? String(field) : null;

    public int Int(string field)
    {
        if (!TryGet(field, JsonValueKind.Number, "an integer", out var value))
        {
            return 0;
        }

        if (value.TryGetInt32(out var number))
        {
            return number;
        }

        Error(field, "expected an integer, got " + value.GetRawText());
        return 0;
    }

    public int OptionalInt(string field, int fallback = 0) => Has(field) ? Int(field) : fallback;

    public int? NullableInt(string field) => IsNull(field) ? (int?)null : Int(field);

    /// <summary>A duration in milliseconds, which must fall on a tick.</summary>
    public int Ms(string field)
    {
        var value = Int(field);
        if (value % TimeStepMs != 0)
        {
            Error(field, $"time {value} is not divisible by {TimeStepMs}");
        }

        return value;
    }

    public int OptionalMs(string field) => Has(field) ? Ms(field) : 0;

    /// <summary>The field must be present; JSON null means no duration.</summary>
    public int? NullableMs(string field) => IsNull(field) ? (int?)null : Ms(field);

    public bool Bool(string field)
    {
        if (!Require(field, out var value))
        {
            return false;
        }

        if (value.ValueKind != JsonValueKind.True && value.ValueKind != JsonValueKind.False)
        {
            Error(field, "expected true or false");
            return false;
        }

        return value.GetBoolean();
    }

    public bool OptionalBool(string field) => Has(field) && Bool(field);

    /// <summary>A camelCase (or given) spelling of an enum member.</summary>
    public T Enum<T>(string field) where T : struct, Enum
    {
        if (!TryGet(field, JsonValueKind.String, "a string", out var value))
        {
            return default;
        }

        return ParseEnum<T>(field, value.GetString()!);
    }

    public IReadOnlyList<T> EnumList<T>(string field) where T : struct, Enum =>
        List(field, (item, path) =>
        {
            if (item.ValueKind == JsonValueKind.String)
            {
                return ParseEnum<T>(path, item.GetString()!);
            }

            _context.Error(Id, FieldPath(path), "expected a string");
            return default;
        });

    public IReadOnlyList<string> StringList(string field) =>
        List(field, (item, path) =>
        {
            if (item.ValueKind == JsonValueKind.String)
            {
                return item.GetString()!;
            }

            _context.Error(Id, FieldPath(path), "expected a string");
            return "";
        });

    public IReadOnlyList<int> IntList(string field) =>
        List(field, (item, path) =>
        {
            if (item.ValueKind == JsonValueKind.Number && item.TryGetInt32(out var number))
            {
                return number;
            }

            _context.Error(Id, FieldPath(path), "expected an integer");
            return 0;
        });

    public IReadOnlyList<T> Objects<T>(string field, Func<JsonObject, T> parse) where T : class =>
        System.Array.AsReadOnly(List(field, (item, path) =>
            {
                var obj = From(_context, item, Id, FieldPath(path));
                if (obj == null)
                {
                    return null;
                }

                var result = parse(obj);
                obj.Finish();
                return result;
            })
            .Where(x => x != null)
            .Select(x => x!)
            .ToArray());

    public JsonObject? Object(string field) =>
        Require(field, out var value) ? From(_context, value, Id, FieldPath(field)) : null;

    /// <summary>Property names in file order, each counted as read.</summary>
    public IReadOnlyList<string> FieldNames()
    {
        _read.UnionWith(_order);
        return _order;
    }

    public string RawText(string field) => Require(field, out var value) ? value.GetRawText() : "";

    public void Finish()
    {
        foreach (var name in _order)
        {
            if (!_read.Contains(name))
            {
                Error(name, "unknown field");
            }
        }
    }

    private T ParseEnum<T>(string field, string text) where T : struct, Enum
    {
        foreach (T value in System.Enum.GetValues(typeof(T)))
        {
            if (Spelling(value.ToString()) == text)
            {
                return value;
            }
        }

        var allowed = System.Enum.GetNames(typeof(T)).Select(Spelling);
        Error(field, $"unknown value '{text}', expected one of: {string.Join(", ", allowed)}");
        return default;

        static string Spelling(string name)
        {
            // Class and attack names are written as in the enum; status ids use a dash.
            if (typeof(T) == typeof(Core.ClassId) || typeof(T) == typeof(Core.AtkType))
            {
                return name == "Max" ? "max" : name;
            }

            return name == nameof(Core.StatusId.DeathMark)
                ? "death-mark"
                : char.ToLowerInvariant(name[0]) + name.Substring(1);
        }
    }

    private IReadOnlyList<T> List<T>(string field, Func<JsonElement, string, T> parse)
    {
        var result = new List<T>();
        if (TryGet(field, JsonValueKind.Array, "an array", out var value))
        {
            var index = 0;
            foreach (var item in value.EnumerateArray())
            {
                result.Add(parse(item, $"{field}[{index++}]"));
            }
        }

        return result.AsReadOnly();
    }

    private bool IsNull(string field)
    {
        if (_fields.TryGetValue(field, out var value) && value.ValueKind == JsonValueKind.Null)
        {
            _read.Add(field);
            return true;
        }

        return false;
    }

    private bool Require(string field, out JsonElement value)
    {
        _read.Add(field);
        if (_fields.TryGetValue(field, out value))
        {
            return true;
        }

        Error(field, "required field is missing");
        return false;
    }

    private bool TryGet(string field, JsonValueKind kind, string expected, out JsonElement value)
    {
        if (!Require(field, out value))
        {
            return false;
        }

        if (value.ValueKind == kind)
        {
            return true;
        }

        Error(field, "expected " + expected);
        return false;
    }

    private string FieldPath(string field) =>
        _path.Length == 0 ? field : field.Length == 0 ? _path : _path + "." + field;
}
