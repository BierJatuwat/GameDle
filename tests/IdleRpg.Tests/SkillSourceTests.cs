using System.Text.Json;
using IdleRpg.Data;

namespace IdleRpg.Tests;

/// <summary>skills-source.json is not loaded by the game; these tests check it as data.</summary>
public class SkillSourceTests
{
    private static readonly List<JsonElement> Rows = JsonSerializer.Deserialize<List<JsonElement>>(
        File.ReadAllText(Path.Combine(TestPaths.Data, "skills-source.json")))!;

    private static string Text(JsonElement e, string name) => e.GetProperty(name).GetString()!;

    private static int Number(JsonElement e, string name) => e.GetProperty(name).GetInt32();

    [Fact]
    public void Has_119_rows_split_by_class()
    {
        var counts = Rows.GroupBy(r => Text(r, "class")).ToDictionary(g => g.Key, g => g.Count());

        Assert.Equal(119, Rows.Count);
        Assert.Equal(
            new Dictionary<string, int>
            {
                ["Fighter"] = 23, ["Rogue"] = 23, ["Sorcerer"] = 23, ["Cleric"] = 23, ["Bard"] = 27,
            },
            counts);
    }

    [Fact]
    public void Every_requirement_points_inside_the_same_class()
    {
        var missing = new List<string>();
        foreach (var row in Rows)
        {
            var sameClass = Rows.Where(r => Text(r, "class") == Text(row, "class")).ToList();
            foreach (var requirement in row.GetProperty("requires").EnumerateArray())
            {
                var found = requirement.TryGetProperty("skill", out var skill)
                    ? sameClass.Any(r => Text(r, "id") == skill.GetString())
                    : sameClass.Any(r => Number(r, "unlockLevel") == Number(requirement, "anyOfUnlockLevel"));
                if (!found)
                {
                    missing.Add($"{Text(row, "class")} {Text(row, "id")}: {requirement.GetRawText()}");
                }
            }
        }

        Assert.Empty(missing);
    }

    // Shared skills whose entry needs prerequisites of a class not converted yet (tasks 15 and 16).
    private static readonly (string Skill, string Class)[] EntryPending =
    {
        ("hold-person", "Cleric"), ("greater-invisibility", "Bard"),
    };

    [Fact]
    public void Converted_skills_agree_with_the_source_table()
    {
        foreach (var skill in GameData.Load(TestPaths.Data).Skills)
        {
            var rows = Rows.Where(r => Text(r, "id") == skill.Id
                && !EntryPending.Contains((skill.Id, Text(r, "class")))).ToList();
            Assert.Equal(
                rows.Select(r => Text(r, "class")).Order(),
                skill.Classes.Select(c => c.Class.ToString()).Order());

            foreach (var entry in skill.Classes)
            {
                var row = rows.Single(r => Text(r, "class") == entry.Class.ToString());
                Assert.Equal(Text(row, "name"), skill.Name);
                Assert.Equal(Text(row, "kind"), skill.Kind.ToString().ToLowerInvariant());
                Assert.Equal(Number(row, "unlockLevel"), entry.UnlockLevel);
                Assert.Equal(Number(row, "maxLevel"), skill.MaxLevel);
                Assert.Equal(row.GetProperty("requires").GetArrayLength(), entry.Requires.Count);
                if (row.GetProperty("cooldownMs").ValueKind != JsonValueKind.Null)
                {
                    Assert.Equal(Number(row, "cooldownMs"), skill.CooldownMs);
                    Assert.Equal(Number(row, "mpCost"), skill.MpCost);
                }
            }
        }
    }
}
