using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace IdleRpg.Data;

/// <summary>
/// The format of a saved build. A build that says no formatVersion is format 1. This is the one place that
/// brings an older build up to date, for builds from files and from a browser alike.
/// </summary>
public static class BuildFormat
{
    public const int Current = 1;

    // Steps[0] turns a format 1 build into format 2, and so on; one for each format before Current.
    private static readonly Action<JsonObject>[] Steps = Array.Empty<Action<JsonObject>>();

    /// <summary>
    /// A build, or a list of builds, in the current format. Text already current is handed back as it is.
    /// A build of a newer format is refused: reading it would lose what this game does not know of.
    /// </summary>
    /// <exception cref="GameDataException">The format is newer than this game, or not a whole number above 0.</exception>
    public static string ToCurrent(string json, string file)
    {
        var errors = new List<DataError>();
        var old = false;
        using (var document = JsonDocument.Parse(json))
        {
            var root = document.RootElement;
            var builds = root.ValueKind == JsonValueKind.Array ? root.EnumerateArray().ToList() : new List<JsonElement> { root };
            foreach (var build in builds)
            {
                if (build.ValueKind != JsonValueKind.Object || !build.TryGetProperty("formatVersion", out var written))
                {
                    old |= Current > 1;
                    continue;
                }

                if (written.ValueKind != JsonValueKind.Number || !written.TryGetInt32(out var version) || version < 1)
                {
                    errors.Add(new DataError(file, "", "formatVersion", "must be a whole number above 0"));
                }
                else if (version > Current)
                {
                    errors.Add(new DataError(file, "", "formatVersion",
                        $"this build is of format {version} and this game reads up to {Current}: it was saved by a newer game. Nothing was changed."));
                }
                else
                {
                    old |= version < Current;
                }
            }
        }

        if (errors.Count > 0)
        {
            throw new GameDataException(errors);
        }

        if (!old)
        {
            return json;
        }

        var node = JsonNode.Parse(json)!;
        foreach (var build in node is JsonArray list ? list.OfType<JsonObject>() : new[] { (JsonObject)node })
        {
            for (var version = build["formatVersion"]?.GetValue<int>() ?? 1; version < Current; version++)
            {
                Steps[version - 1](build);
            }

            build["formatVersion"] = Current;
        }

        return node.ToJsonString();
    }
}
