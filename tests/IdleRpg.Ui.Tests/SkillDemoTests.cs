using IdleRpg.Core;
using IdleRpg.Data;
using IdleRpg.Web;
using Xunit.Abstractions;

namespace IdleRpg.Tests;

/// <summary>The fights made up for looking at effects, and what the looks say of them (task 36).</summary>
public sealed class SkillDemoTests
{
    private static readonly GameData Game = GameData.Load(TestPaths.GameData);

    private static readonly SkillDemo Demo = new(Game, new BattleService(Game, Array.Empty<NamedBuild>()));

    private readonly ITestOutputHelper _output;

    public SkillDemoTests(ITestOutputHelper output) => _output = output;

    private static SkillDemoResponse Run(string skill, string weapon = "melee")
    {
        var shown = Demo.Run(skill, weapon, out var problem);
        Assert.True(shown is not null, $"{skill}: {problem}");
        return shown!;
    }

    [Fact]
    public void Every_class_skill_goes_off_or_is_named_with_the_reason()
    {
        var failed = new List<string>();
        var all = 0;
        foreach (var skill in Demo.Skills)
        {
            foreach (var weapon in new[] { "melee", "ranged" })
            {
                all++;
                var shown = Demo.Run(skill.Id, weapon, out var problem);
                if (shown is null)
                {
                    failed.Add($"{skill.Id} {weapon}: {problem}");
                    continue;
                }

                Assert.Contains(
                    shown.Replay.Events,
                    e => (string?)e["skillId"] == skill.Id && (int?)e["unitId"] == shown.CasterId);
                Assert.Equal(weapon, shown.Replay.Looks[skill.Id].Poses[shown.CasterId]);
            }
        }

        _output.WriteLine($"{all - failed.Count} of {all}");
        foreach (var line in failed)
        {
            _output.WriteLine(line);
        }

        // A skill that stops working here has to be looked at, not passed over.
        Assert.Equal(CannotBeShown, failed.Select(f => f[..f.IndexOf(':')]).OrderBy(f => f, StringComparer.Ordinal));
    }

    // Divine Intervention waits for another skill of its owner to be cooling down.
    private static readonly string[] CannotBeShown = { "divine-intervention melee", "divine-intervention ranged" };

    [Fact]
    public void One_skill_takes_the_pose_of_the_weapon()
    {
        var near = Run("earthshaker");
        var far = Run("earthshaker", "ranged");
        Assert.Equal("melee", near.Replay.Looks["earthshaker"].Poses[near.CasterId]);
        Assert.Equal("ranged", far.Replay.Looks["earthshaker"].Poses[far.CasterId]);
        Assert.Equal(new[] { "Fighter" }, near.Replay.Looks["earthshaker"].Classes);
        Assert.Equal("line", near.Replay.Looks["earthshaker"].Shape);
        Assert.Equal("enemies", near.Replay.Looks["earthshaker"].Targets);
        Assert.Contains("damage", near.Replay.Looks["earthshaker"].Effects);
    }

    [Fact]
    public void What_is_summoned_mid_fight_has_a_look_of_its_own()
    {
        var summons = Demo.Skills.Where(s => s.Effects.Any(e => e is SummonEffect effect && effect.HpShareBp > 0));
        var shown = Run(summons.First().Id);
        Assert.Contains(shown.Replay.Units.Values, u => u.Kind == "summon");
    }

    [Theory]
    [InlineData("heroism", "allies", "shield")]
    [InlineData("battle-cry", "allies", "buff")]
    [InlineData("mass-cure-wounds", "allies", "heal")]
    public void Helping_skills_say_what_they_do(string skill, string targets, string effect)
    {
        var look = Run(skill).Replay.Looks[skill];
        Assert.Equal(targets, look.Targets);
        Assert.Contains(effect, look.Effects);
        Assert.DoesNotContain("damage", look.Effects);
    }

    [Fact]
    public void A_weapon_that_is_only_an_item_is_worn_and_its_reach_is_seen()
    {
        var shown = Run("power-strike", "greatsword");

        Assert.Equal("greatsword", shown.Replay.Units.Values.First().Weapon);
        Assert.Contains(shown.Replay.Events, e => (string?)e["type"] == "weaponReach");
    }

    [Fact]
    public void The_preview_lists_no_skill_that_can_not_be_played_alone()
    {
        var shown = Demo.Shown.ToList();

        Assert.Contains("power-strike", shown);
        Assert.All(shown, id => Assert.Null(Record.Exception(() => Demo.Skills.Single(s => s.Id == id))));
        Assert.All(Demo.Skills.Where(s => s.Effects.Any(e => e is CustomEffect { Handler: "resetCooldowns" })),
            s => Assert.DoesNotContain(s.Id, shown));
    }
}

