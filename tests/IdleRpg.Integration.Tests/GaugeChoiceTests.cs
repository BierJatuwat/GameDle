using IdleRpg.Core;
using IdleRpg.Data;
using static IdleRpg.Tests.BattleSetup;
using static IdleRpg.Tests.TierSetup;

namespace IdleRpg.Tests;

/// <summary>Which uses are open, and which of them goes first.</summary>
public class GaugeChoiceTests
{
    private static readonly ClassId Sorcerer = ClassId.Sorcerer;

    [Theory]
    [InlineData("twinned", "heightened")]
    [InlineData("heightened", "twinned")]
    public void The_players_order_decides_between_uses_that_both_apply(string first, string second)
    {
        var hex = Stand(
            "hex", Sorcerer, NoteType.Control, SkillCategory.Control, SkillTag.Spell, cooldownMs: 100,
            effects: new StatusEffect(StatusId.Slow, 100, 100, new ScaledValue(10000, 0)));
        var history = Enumerable.Repeat(Sorcerer, 7).ToArray();
        var hero = Hero(history, new[] { "twinned", "heightened" }, new[] { hex }, uses: new[] { first, second });

        var events = Fight(hero, Dummy(Front()), Dummy(Front(2)));

        Assert.Equal(first, events.OfType<GaugeUseEvent>().First().UseId);
    }

    [Fact]
    public void No_more_than_three_uses_can_be_open()
    {
        var history = Enumerable.Repeat(Sorcerer, 7).ToArray();

        var error = Assert.Throws<ArgumentException>(() => Hero(
            history, new[] { "twinned", "quickened" },
            uses: new[] { "empowered", "twinned", "quickened", "heightened" }));

        Assert.Contains(BuildErrorCodes.TooManyGaugeUses, error.Message);
    }

    [Fact]
    public void Song_conditions_are_part_of_the_build_json()
    {
        var json = BuildJson.Write(BuildJson.Read(
            """{ "classHistory": ["Bard"], "loadout": [], "conditions": { "songCharm": { "bossOnly": true } } }"""));

        Assert.True(BuildJson.Read(json).SongConditions["songCharm"].BossOnly);
    }

    [Fact]
    public void The_engine_handles_every_gauge_effect_data_may_name()
    {
        var registry = GaugeRegistry.CreateDefault();

        Assert.All(GaugeEffects.Names, name => Assert.NotNull(registry.Find(name)));
    }
}
