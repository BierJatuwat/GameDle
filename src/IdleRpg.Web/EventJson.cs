using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using IdleRpg.Core;

namespace IdleRpg.Web;

/// <summary>Events as JSON objects with a "type" field, e.g. BasicAttackEvent is "basicAttack".</summary>
public static class EventJson
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new CellConverter(), new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static JsonObject Write(BattleEvent e)
    {
        var node = JsonSerializer.SerializeToNode(e, e.GetType(), Options)!.AsObject();
        var name = e.GetType().Name;
        node["type"] = char.ToLowerInvariant(name[0]) + name[1..^"Event".Length];
        return node;
    }

    // The page draws in offset coordinates.
    private sealed class CellConverter : JsonConverter<HexCell>
    {
        public override HexCell Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            throw new NotSupportedException();

        public override void Write(Utf8JsonWriter writer, HexCell value, JsonSerializerOptions options)
        {
            writer.WriteStartObject();
            writer.WriteNumber("col", value.Col);
            writer.WriteNumber("row", value.Row);
            writer.WriteEndObject();
        }
    }
}
