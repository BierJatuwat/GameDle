using System.Text.Json.Nodes;
using IdleRpg.Data;

namespace IdleRpg.Tests;

public sealed class GameDataValidationTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("idlerpg-data-").FullName;

    public GameDataValidationTests()
    {
        foreach (var file in Directory.GetFiles(TestPaths.Data, "*", SearchOption.AllDirectories))
        {
            var copy = Path.Combine(_dir, Path.GetRelativePath(TestPaths.Data, file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy);
        }
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    // The definition file each name in an error message stands for.
    private string PathOf(string file) => Path.Combine(_dir, "definitions", file switch
    {
        "enemies.json" or "stage-config.json" => "stages",
        "combat.json" => "engine",
        _ => "character",
    }, file);

    private void Edit(string file, Action<JsonNode> edit)
    {
        var path = PathOf(file);
        var node = JsonNode.Parse(File.ReadAllText(path))!;
        edit(node);
        File.WriteAllText(path, node.ToJsonString());
    }

    private static JsonNode ById(JsonNode array, string id) =>
        array.AsArray().Single(n => (string?)n!["id"] == id)!;

    private IEnumerable<string> SkillFiles() =>
        Directory.GetFiles(Path.Combine(_dir, "definitions", "character", "skills"), "*.json");

    private string SkillFile(string id) => SkillFiles().Single(
        f => JsonNode.Parse(File.ReadAllText(f))!.AsArray().Any(n => (string?)n!["id"] == id));

    private void EditSkill(string id, Action<JsonNode> edit)
    {
        var path = SkillFile(id);
        var node = JsonNode.Parse(File.ReadAllText(path))!;
        edit(ById(node, id));
        File.WriteAllText(path, node.ToJsonString());
    }

    private IEnumerable<string> BalanceFiles() =>
        Directory.GetFiles(Path.Combine(_dir, "balance"), "*.csv", SearchOption.AllDirectories);

    // Replaces every row of an id; a null row only removes.
    private void EditBalance(string id, Func<string[], string?> row)
    {
        var changed = 0;
        foreach (var file in BalanceFiles())
        {
            var lines = File.ReadAllLines(file);
            var result = lines
                .Select(line => line.StartsWith(id + ",", StringComparison.Ordinal) ? row(line.Split(',')) : line)
                .ToList();
            if (!result.SequenceEqual(lines))
            {
                changed++;
                File.WriteAllLines(file, result.OfType<string>());
            }
        }

        Assert.True(changed > 0, $"no balance row changed for {id}");
    }

    private void SetBalance(string id, string param, int value) => EditBalance(
        id, cells => string.Join(",", cells[1] == param
            ? new[] { cells[0], cells[1], value.ToString(), cells[3], cells[4] }
            : cells));

    private IReadOnlyList<DataError> Errors() =>
        Assert.Throws<GameDataException>(() => GameData.Load(_dir)).Errors;

    private void AssertError(string id, string field, string messagePart = "")
    {
        var errors = Errors();
        Assert.Contains(errors, e => e.Id == id && e.Field == field && e.Message.Contains(messagePart));
    }

    private void Require(string skill, string required) =>
        EditSkill(skill, s => s["classes"]![0]!["requires"] =
            new JsonArray(new JsonObject { ["skill"] = required, ["level"] = 3 }));

    [Fact]
    public void Duplicate_skill_id()
    {
        var path = SkillFile("cleave");
        var list = JsonNode.Parse(File.ReadAllText(path))!.AsArray();
        list.Add(ById(list, "cleave").DeepClone());
        File.WriteAllText(path, list.ToJsonString());

        AssertError("cleave", "id", "duplicate");
    }

    [Fact]
    public void Duplicate_enemy_and_preset_ids()
    {
        Edit("enemies.json", root => root.AsArray().Add(ById(root, "grunt").DeepClone()));
        Edit("stage-config.json", root =>
            root["presets"]!.AsArray().Add(ById(root["presets"]!, "duo").DeepClone()));

        AssertError("grunt", "id", "duplicate");
        AssertError("duo", "id", "duplicate");
    }

    [Theory]
    [InlineData("no-such-skill")]
    [InlineData("burning-hands")] // exists, but only in another class
    public void Requirement_outside_the_class(string required)
    {
        Require("cleave", required);

        AssertError("cleave", "requires", required);
    }

    [Fact]
    public void Tree_cycle()
    {
        Require("cleave", "power-strike");
        Require("power-strike", "cleave");

        Assert.Contains(Errors(), e => e.Field == "requires" && e.Message.Contains("cycle")
            && e.Message.Contains("cleave") && e.Message.Contains("power-strike"));
    }

    [Fact]
    public void Time_not_divisible_by_100()
    {
        SetBalance("cleave", "cooldown", 4050);
        SetBalance("shield-bash", "stun.duration", 1550);
        SetBalance("slam", "castTime", 1201);
        SetBalance("common", "moveMsPerHex", 510);

        AssertError("cleave", "cooldownMs", "divisible");
        AssertError("shield-bash", "effects[1].durationMs", "divisible");
        AssertError("brute/slam", "skills[0].castTimeMs", "divisible");
        AssertError("", "common.moveMsPerHex", "divisible");
    }

    [Theory]
    [InlineData("noteType")]
    [InlineData("category")]
    public void Active_without_note_type_or_category(string field)
    {
        EditSkill("cleave", s => s.AsObject().Remove(field));

        AssertError("cleave", field, "missing");
    }

    [Fact]
    public void Unknown_fields_at_any_depth()
    {
        EditSkill("cleave", s => s["colour"] = "red");
        EditSkill("power-strike", s => s["effects"]![0]!["crit"] = true);
        EditSkill("weapon-training", s => s["cooldownMs"] = 1000); // not a passive field
        Edit("combat.json", root => root["board"]!["depth"] = 1);
        Edit("class-base-stats.json", root => root["classes"]!["Monk"] = new JsonObject());

        AssertError("cleave", "colour", "unknown field");
        AssertError("power-strike", "effects[0].crit", "unknown field");
        AssertError("weapon-training", "cooldownMs", "unknown field");
        AssertError("", "board.depth", "unknown field");
        AssertError("", "classes.Monk", "unknown field");
    }

    [Fact]
    public void Bad_values_name_the_field()
    {
        EditSkill("cleave", s => s["capacity"] = 1.5);
        EditSkill("sleep", s => s["effects"]![0]!["statusId"] = "snooze");
        EditSkill("shield", s => s["effects"]![0]!["type"] = "barrier");
        Edit("stage-config.json", root =>
            ById(root["presets"]!, "duo")["composition"]![0]!["enemy"] = "dragon");

        AssertError("cleave", "capacity", "integer");
        AssertError("sleep", "effects[0].statusId", "snooze");
        AssertError("shield", "effects[0].type", "barrier");
        AssertError("duo", "composition.enemy", "dragon");
    }

    [Fact]
    public void Reports_every_error_across_files()
    {
        File.WriteAllText(PathOf("enemies.json"), "not json");
        SetBalance("cleave", "cooldown", 1);
        SetBalance("sleep", "cooldown", 1);

        var errors = Errors();

        Assert.Equal(3, errors.Count);
        Assert.Contains(errors, e => e.File == "enemies.json");
    }

    [Fact]
    public void Every_effect_type_in_the_schema_parses()
    {
        var effects = """
            [
              {"type":"damage","atk":"max","base":1,"perLevel":0,"bonusVs":{"tag":"undead","bonusBp":5000},"retarget":true},
              {"type":"heal","atk":"M","base":1,"perLevel":0},
              {"type":"shield","ofMaxHp":true,"base":1,"perLevel":0,"durationMs":100},
              {"type":"overTime","kind":"damage","statusId":"death-mark","atk":"M","totalBase":1,"totalPerLevel":0,"durationMs":100},
              {"type":"status","statusId":"slow","durationMs":100,"valueBp":3000,"chanceBase":1,"chancePerLevel":0},
              {"type":"modifier","stat":"pAtkBp","base":1,"stepEvery":5,"stepValue":100,"durationMs":100,"target":"allies"},
              {"type":"displace","mode":"jumpBehind"},
              {"type":"area","durationMs":100,"intervalMs":100,"effects":[{"type":"displace","mode":"push","distance":1}]},
              {"type":"summon","unitId":"wolf","count":1,"durationMs":100,"statsFrom":"caster"},
              {"type":"trigger","on":"kill","effects":[],"internalCooldownMs":100},
              {"type":"custom","handler":"x","params":{"a":1}}
            ]
            """;
        EditSkill("cleave", s => s["effects"] = JsonNode.Parse(effects));
        // The effects now hold plain numbers, so the rows they used have to go.
        string[] top = { "cooldown", "castTime", "capacity", "capacityPerRank" };
        EditBalance("cleave", cells => top.Contains(cells[1]) || cells[1].StartsWith("awake", StringComparison.Ordinal)
            ? string.Join(",", cells)
            : null);

        var cleave = GameData.Load(_dir).Skills.Single(s => s.Id == "cleave");

        Assert.Equal(11, cleave.Effects.Select(e => e.GetType()).Distinct().Count());
    }

    [Fact]
    public void Balance_problems_are_all_reported_together()
    {
        var path = Path.Combine(_dir, "balance", "character", "fighter.csv");
        var lines = File.ReadAllLines(path).ToList();
        lines.RemoveAll(l => l.StartsWith("cleave,capacity,", StringComparison.Ordinal));
        lines.Add("cleave,unused,1,,flat");
        lines.Add("cleave,cooldown,4000,,ms");
        lines.Add("power-strike,odd,1,,feet");
        File.WriteAllLines(path, lines);

        AssertError("cleave", "capacity", "no base value");
        AssertError("cleave", "unused", "no definition uses");
        AssertError("cleave", "cooldown", "more than once");
        AssertError("power-strike", "odd", "unknown unit");
    }

    [Fact]
    public void A_balance_file_nothing_reads_is_an_error()
    {
        File.WriteAllText(Path.Combine(_dir, "balance", "stages", "bosses.csv"), "id,param,base,perLevel,unit\n");

        Assert.Contains(Errors(), e => e.File.EndsWith("bosses.csv", StringComparison.Ordinal));
    }
}
