using System.Text.Json.Nodes;
using IdleRpg.Data;

namespace IdleRpg.Tests;

public sealed class GameDataValidationTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("idlerpg-data-").FullName;

    public GameDataValidationTests()
    {
        foreach (var file in Directory.GetFiles(TestPaths.Data))
        {
            File.Copy(file, Path.Combine(_dir, Path.GetFileName(file)));
        }
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private void Edit(string file, Action<JsonNode> edit)
    {
        var path = Path.Combine(_dir, file);
        var node = JsonNode.Parse(File.ReadAllText(path))!;
        edit(node);
        File.WriteAllText(path, node.ToJsonString());
    }

    private static JsonNode ById(JsonNode array, string id) =>
        array.AsArray().Single(n => (string?)n!["id"] == id)!;

    private void EditSkill(string id, Action<JsonNode> edit) =>
        Edit("skills.json", root => edit(ById(root, id)));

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
        Edit("skills.json", root => root.AsArray().Add(ById(root, "cleave").DeepClone()));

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
        EditSkill("cleave", s => s["cooldownMs"] = 4050);
        EditSkill("shield-bash", s => s["effects"]![1]!["durationMs"] = 1550);
        Edit("enemies.json", root => ById(root, "brute")["skills"]![0]!["castTimeMs"] = 1201);
        Edit("class-base-stats.json", root => root["common"]!["moveMsPerHex"] = 510);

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
        Edit("combat-config.json", root => root["board"]!["depth"] = 1);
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
        EditSkill("cleave", s => s["mpCost"] = 1.5);
        EditSkill("sleep", s => s["effects"]![0]!["statusId"] = "snooze");
        EditSkill("shield", s => s["effects"]![0]!["type"] = "barrier");
        Edit("stage-config.json", root =>
            ById(root["presets"]!, "duo")["composition"]![0]!["enemy"] = "dragon");

        AssertError("cleave", "mpCost", "integer");
        AssertError("sleep", "effects[0].statusId", "snooze");
        AssertError("shield", "effects[0].type", "barrier");
        AssertError("duo", "composition.enemy", "dragon");
    }

    [Fact]
    public void Reports_every_error_across_files()
    {
        File.WriteAllText(Path.Combine(_dir, "enemies.json"), "not json");
        EditSkill("cleave", s => s["cooldownMs"] = 1);
        EditSkill("sleep", s => s["cooldownMs"] = 1);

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

        var cleave = GameData.Load(_dir).Skills.Single(s => s.Id == "cleave");

        Assert.Equal(11, cleave.Effects.Select(e => e.GetType()).Distinct().Count());
    }
}
