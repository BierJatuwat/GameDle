using System.Text.Json;
using System.Text.Json.Serialization;

namespace IdleRpg.Web;

public sealed record SaveRequest(string Revision, JsonElement Data);

public sealed record ArrangeRequest(DraftContent Draft, string Encounter, int Wave);

public static class GmJson
{
    /// <summary>Enums as words, so the page reads "error" and "warning".</summary>
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };
}
