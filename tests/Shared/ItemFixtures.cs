using System.Text.Json.Nodes;
using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Tests;

/// <summary>The test data with the test items of tests/fixtures/items laid over it.</summary>
internal static class ItemFixtures
{
    private static readonly Lazy<GameData> Loaded = new(() => Load());

    public static GameData Game => Loaded.Value;

    /// <summary>Loads a fresh copy, after letting the caller change the files.</summary>
    public static GameData Load(Action<string>? change = null, IReadOnlyList<RuleDef>? rules = null)
    {
        var extra = Path.Combine(TestPaths.Root, "tests", "fixtures", "items");
        var root = Directory.CreateTempSubdirectory("idlerpg-items").FullName;
        try
        {
            foreach (var source in new[] { TestPaths.Data, extra })
            {
                foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
                {
                    var target = Path.Combine(root, Path.GetRelativePath(source, file));
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.Copy(file, target, true);
                }
            }

            var added = Path.Combine(root, "definitions", "character", "weapons.add.json");
            Edit(root, "character/weapons.json", weapons =>
            {
                foreach (var weapon in JsonNode.Parse(File.ReadAllText(added))!.AsArray())
                {
                    weapons.AsArray().Add(weapon!.DeepClone());
                }
            });
            File.Delete(added);
            change?.Invoke(root);
            return GameData.Load(root, rules);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    /// <summary>Changes one definition file of a copy of the data.</summary>
    public static void Edit(string root, string file, Action<JsonNode> change)
    {
        var path = Path.Combine(root, "definitions", file);
        var node = JsonNode.Parse(File.ReadAllText(path))!;
        change(node);
        File.WriteAllText(path, node.ToJsonString());
    }
}
