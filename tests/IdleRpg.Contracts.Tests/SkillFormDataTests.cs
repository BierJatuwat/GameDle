using System.Text.Json.Nodes;
using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Tests;

/// <summary>Task 27: a skill's forms and what an awake does to their aim.</summary>
public sealed class SkillFormDataTests : IDisposable
{
    private const string Aim = """{"range":3,"shape":{"type":"cone","depth":3},"affects":"enemies"}""";

    private readonly string _dir = Directory.CreateTempSubdirectory("idlerpg-forms-").FullName;

    public SkillFormDataTests()
    {
        foreach (var file in Directory.GetFiles(TestPaths.Data, "*", SearchOption.AllDirectories))
        {
            var copy = Path.Combine(_dir, Path.GetRelativePath(TestPaths.Data, file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy);
        }
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void A_form_and_its_awake_aim_are_read()
    {
        AddForm("ranged", awakeForm: true);

        var cleave = GameData.Load(_dir).Skills.Single(s => s.Id == "cleave");

        var form = Assert.Single(cleave.Forms);
        Assert.Equal(("ranged", "Fan Shot", 7500), (form.Group, form.Name, form.DamageScaleBp!.Value));
        Assert.Equal(3, form.Targeting!.Shape.Depth);
        var choice = cleave.Awakes.Single(a => a.Tier == 2).Choices[0];
        Assert.Equal("ranged", Assert.Single(choice.FormTargeting).Group);
    }

    [Theory]
    [InlineData("thrown", true, "no weapon is in the group")]
    [InlineData("ranged", false, "a change of aim needs one")]
    public void A_form_that_cannot_work_is_refused(string group, bool awakeForm, string message)
    {
        AddForm(group, awakeForm);

        var error = Assert.Throws<GameDataException>(() => GameData.Load(_dir));

        Assert.Contains(error.Errors, e => e.Message.Contains(message));
    }

    private void AddForm(string group, bool awakeForm)
    {
        var path = Path.Combine(_dir, "definitions", "character", "skills", "fighter.json");
        var skills = JsonNode.Parse(File.ReadAllText(path))!;
        var cleave = skills.AsArray().Single(n => (string?)n!["id"] == "cleave")!;
        cleave["awakes"]![1]!["choices"]![0]!.AsObject().Remove("forms");
        cleave["forms"] = JsonNode.Parse(
            $$"""[{"group":"{{group}}","name":"Fan Shot","damageScaleBp":7500,"targeting":{{Aim}}}]""");
        if (awakeForm)
        {
            cleave["awakes"]![1]!["choices"]![0]!["forms"] =
                JsonNode.Parse($$"""[{"group":"{{group}}","targeting":{{Aim}}}]""");
        }

        File.WriteAllText(path, skills.ToJsonString());
    }
}
