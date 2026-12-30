using System.Text.Json.Nodes;

namespace IdleRpg.Tests;

/// <summary>
/// The game's data with one more class (task 49): a copy of data/ with the files of fixtures/sixth-class laid
/// over it. A new file is copied; a .csv gains the rows below its heading; a .json is merged, objects key by
/// key and arrays by adding to them. That is what a person adding a class writes, and no code.
/// </summary>
internal static class SixthClass
{
    public const string Name = "Warden";

    public static void Make(string data, string overlay, string into)
    {
        foreach (var file in Directory.EnumerateFiles(data, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(into, Path.GetRelativePath(data, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }

        foreach (var file in Directory.EnumerateFiles(overlay, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(into, Path.GetRelativePath(overlay, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            if (!File.Exists(target))
            {
                File.Copy(file, target);
            }
            else if (file.EndsWith(".csv", StringComparison.Ordinal))
            {
                var had = File.ReadAllText(target).TrimEnd('\r', '\n');
                File.WriteAllText(target, had + "\n" + string.Join('\n', File.ReadAllLines(file).Skip(1)) + "\n");
            }
            else
            {
                var whole = JsonNode.Parse(File.ReadAllText(target))!;
                Merge(whole, JsonNode.Parse(File.ReadAllText(file))!);
                File.WriteAllText(target, whole.ToJsonString());
            }
        }
    }

    private static void Merge(JsonNode into, JsonNode from)
    {
        if (into is JsonArray list)
        {
            foreach (var item in (JsonArray)from)
            {
                list.Add(item!.DeepClone());
            }

            return;
        }

        var target = (JsonObject)into;
        foreach (var (key, value) in (JsonObject)from)
        {
            if (target[key] is JsonObject or JsonArray)
            {
                Merge(target[key]!, value!);
            }
            else
            {
                target[key] = value?.DeepClone();
            }
        }
    }
}
