using System.Text.Json;
using IdleRpg.Core;
using IdleRpg.Data;
using IdleRpg.Web;
using static IdleRpg.Tests.TierSetup;

namespace IdleRpg.Tests;

/// <summary>Task 25: the weapon in the build editor and in a fight from the page.</summary>
public class WeaponEditorTests
{
    private static CharacterBuild Fighter(string? weapon, params string[] equipped) =>
        new("mine", Enumerable.Repeat(ClassId.Fighter, 4).ToList(), Array.Empty<SkillLevel>(),
            equipped.Select(id => new LoadoutEntry(id)).ToList())
        {
            SpentPoints = new[]
            {
                new SpentPoint("power-strike", ClassId.Fighter, 3), new SpentPoint("cleave", ClassId.Fighter, 1),
            },
            Weapon = weapon,
        };

    [Theory]
    [InlineData(null, "piercing-shot", "cleave")]
    [InlineData("bow", "cleave", "piercing-shot")]
    public void The_editor_says_which_skills_the_weapon_cannot_use(string? weapon, string unusable, string usable)
    {
        var report = new BuildAdvisor(Game).Check(Fighter(weapon));

        Assert.NotNull(report.Skills.Single(s => s.Id == unusable).Unusable);
        Assert.Null(report.Skills.Single(s => s.Id == usable).Unusable);
        Assert.Equal(weapon is null ? 1 : 4, report.Stats.Final!.AttackRange);
    }

    [Fact]
    public void An_archer_from_the_page_shoots_from_range()
    {
        var build = Fighter("bow", "power-strike");
        var response = new BattleService(Game, Array.Empty<NamedBuild>()).Run(
            new BattleRequest(null, 1, "squad", 1, JsonDocument.Parse(BuildJson.Write(build)).RootElement.Clone()),
            out var problem);

        Assert.Null(problem);
        Assert.Equal("bow", response!.Weapon);
        var cells = new Dictionary<int, HexCell>();
        var longest = 0;
        foreach (var e in response.Events)
        {
            var type = e["type"]!.GetValue<string>();
            if (type is "spawn" or "move" or "jump" or "mobility")
            {
                var cell = type == "spawn" ? e["cell"]! : e["to"]!;
                cells[e["unitId"]!.GetValue<int>()] =
                    HexCell.FromOffset(cell["col"]!.GetValue<int>(), cell["row"]!.GetValue<int>());
            }
            else if (type == "cast" && e["skillId"]!.GetValue<string>() == "power-strike")
            {
                var from = cells[e["unitId"]!.GetValue<int>()];
                var to = e["cells"]![0]!;
                longest = Math.Max(longest, from.DistanceTo(
                    HexCell.FromOffset(to["col"]!.GetValue<int>(), to["row"]!.GetValue<int>())));
            }
        }

        Assert.Equal(4, longest);
    }
}
