using System.Text.Json;
using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Tests;

/// <summary>
/// The data the game ships with: it loads, and its numbers are sane. These say nothing about how
/// strong anything is, so tuning does not break them.
/// </summary>
public class ShippedDataTests
{
    private static readonly GameData Data = GameData.Load(TestPaths.GameData);

    public static IEnumerable<object[]> Rows() =>
        from file in Directory.EnumerateFiles(Path.Combine(TestPaths.GameData, "balance"), "*.csv", SearchOption.AllDirectories)
        select new object[] { Path.GetRelativePath(TestPaths.GameData, file) };

    [Fact]
    public void Everything_loads()
    {
        Assert.NotEmpty(Data.Skills);
        Assert.NotEmpty(Data.Enemies);
        Assert.NotEmpty(Data.Stage.Presets);
        Assert.Equal(
            Data.Skills.SelectMany(s => s.Classes).Select(c => c.Class).Distinct().Count(), Data.ClassStats.Classes.Count);
    }

    [Theory]
    [MemberData(nameof(Rows))]
    public void Times_and_chances_are_in_range(string file)
    {
        var wrong = new List<string>();
        foreach (var line in File.ReadLines(Path.Combine(TestPaths.GameData, file)).Skip(1))
        {
            var cells = line.Split(',');
            var (param, unit) = (cells[1], cells[4]);
            var values = new[] { cells[2], cells[3] }.Where(v => v.Length > 0).Select(int.Parse).ToList();
            var chance = param.EndsWith("chance", StringComparison.OrdinalIgnoreCase)
                || param.EndsWith("chanceBp", StringComparison.Ordinal);
            if ((unit == "ms" && values.Any(v => v < 0)) || (chance && values.Any(v => v < 0 || v > 10000)))
            {
                wrong.Add(line);
            }
        }

        Assert.Empty(wrong);
    }

    [Fact]
    public void Active_skills_have_a_cooldown_and_no_negative_cost()
    {
        var wrong = Data.Skills
            // Revivify has no cooldown: it is limited to once per fight instead.
            .Where(s => s.Kind == SkillKind.Active
                && ((s.CooldownMs <= 0 && s.Id != "revivify") || s.CooldownMs < 0 || s.CastTimeMs < 0))
            .Select(s => s.Id);

        Assert.Empty(wrong);
    }

    [Fact]
    public void Classes_and_enemies_are_alive_and_able_to_fight()
    {
        Assert.All(Data.ClassStats.Classes.Values, c => Assert.True(c.Base.MaxHp > 0 && c.Base.PAtk >= 0));
        Assert.All(Data.Stage.Presets, p => Assert.True(p.Count > 0 && p.Hp > 0 && p.Atk >= 0));
        Assert.True(Data.ClassStats.Common.AttackIntervalMs > 0);
        Assert.True(Data.Combat.ArmorConstant > 0);
    }

    // The numbers a definition may hold: the shape of the game, not how strong something is.
    private static readonly string[] StructuralNumbers =
    {
        // skills, classes and companions
        "order", "unlockLevel", "maxLevel", "level", "anyOfUnlockLevel", "tier", "minTier", "tierClassLevels",
        "range", "radius", "length", "width", "depth", "attackRange", "maxSkills",
        // stages
        "maxEnemiesOnBoard", "spawnRows", "startCol", "startRow",
        // the fight
        "tickMs", "maxDurationMs", "cols", "rows", "playerRows", "overTimeIntervalMs", "triggerMaxDepth",
        "chainHopRange", "retargetRangeMultiplier", "flankerSearchRange", "guardBackMaxDistance", "buffEnemyRange",
    };

    [Fact]
    public void Definitions_hold_no_balance_numbers()
    {
        var root = Path.Combine(TestPaths.GameData, "definitions");
        var found = new List<string>();
        foreach (var file in Directory.EnumerateFiles(root, "*.json", SearchOption.AllDirectories))
        {
            var name = Path.GetRelativePath(root, file).Replace('\\', '/');

            // Example builds are a player's choices; progression.json is all structure; looks/ is how things are
            // drawn and no rule reads it (task 48).
            if (name.StartsWith("character/builds/", StringComparison.Ordinal) || name == "character/progression.json"
                || name.StartsWith("looks/", StringComparison.Ordinal))
            {
                continue;
            }

            using var document = JsonDocument.Parse(File.ReadAllText(file));
            Walk(document.RootElement, "", name, found);
        }

        Assert.Empty(found);
    }

    private static void Walk(JsonElement element, string key, string file, List<string> found)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in element.EnumerateObject())
                {
                    Walk(property.Value, property.Name, file, found);
                }

                break;
            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                {
                    Walk(item, key, file, found);
                }

                break;
            case JsonValueKind.Number when !StructuralNumbers.Contains(key):
                found.Add($"{file}: {key} = {element.GetRawText()}");
                break;
        }
    }
}
