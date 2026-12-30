using IdleRpg.Core;
using static IdleRpg.Tests.BattleSetup;
using static IdleRpg.Tests.TierSetup;

namespace IdleRpg.Tests;

public class SorcererTierTests
{
    private static readonly ClassId Sorcerer = ClassId.Sorcerer;

    private static SkillDef Bolt(int cooldownMs = 100) =>
        Stand(
            "bolt", Sorcerer, kind: SkillTag.Spell, cooldownMs: cooldownMs, effects: Damage(10000, AtkType.M));

    private static List<DamageEvent> Bolts(IReadOnlyList<BattleEvent> events) =>
        events.OfType<DamageEvent>().Where(d => d.SourceId == "bolt").ToList();

    private static List<GaugeUseEvent> Uses(IReadOnlyList<BattleEvent> events, string use) =>
        events.OfType<GaugeUseEvent>().Where(g => g.UseId == use).ToList();

    [Theory]
    [InlineData(1, 4, 112)]
    [InlineData(4, 3, 132)]
    [InlineData(5, 3, 140)]
    public void Empowered_strengthens_the_spell_after_a_full_gauge(int tier, int full, int amount)
    {
        var events = Fight(Hero(Sorcerer, tier, skills: new[] { Bolt() }), Dummy(Front()));

        Assert.Equal(full, events.OfType<GaugeChangeEvent>().First().Max);
        Assert.Equal(amount, Bolts(events)[full].Amount);
    }

    [Theory]
    [InlineData(2, 45)]
    [InlineData(5, 140)] // twinned at full strength, and empowered too
    public void Twinned_reaches_a_second_target(int tier, int second)
    {
        var events = Fight(
            Hero(Sorcerer, tier, new[] { "twinned" }, new[] { Bolt() }), Dummy(Front()), Dummy(Front(2)));

        var use = Uses(events, "twinned")[0].T;
        var hits = Bolts(events).Where(d => d.T == use).ToList();
        Assert.Equal(2, hits.Count);
        Assert.Equal(second, hits[1].Amount);
    }

    [Theory]
    [InlineData(2, 6600)] // 12 s cut by 45%
    [InlineData(5, 500)] // no cooldown left, only the action lock
    public void Quickened_shortens_a_long_cooldown(int tier, int wait)
    {
        var events = Fight(Hero(Sorcerer, tier, new[] { "quickened" }, new[] { Bolt(12_000) }), Dummy(Front()));

        var use = Uses(events, "quickened")[0].T;
        var next = events.OfType<CastEvent>().First(c => c.T > use).T;
        Assert.Equal(wait, next - use);
    }

    [Theory]
    [InlineData(2, 1400)]
    [InlineData(5, 3000)]
    public void Heightened_raises_the_chance_of_a_control_spell(int tier, int bonus)
    {
        var sleep = Stand(
            "lull", Sorcerer, NoteType.Control, SkillCategory.Control, SkillTag.Spell, cooldownMs: 100,
            effects: new StatusEffect(StatusId.Slow, 100, 100, new ScaledValue(0, 0)));
        var hero = Hero(Sorcerer, tier, new[] { "heightened" }, new[] { sleep });
        // Certain only with the bonus on top.
        hero = hero with { Stats = hero.Stats with { StatusPowerBp = 10000 - bonus } };

        var events = Fight(hero, Dummy(Front()));

        var heightened = Uses(events, "heightened").Select(g => g.T).ToHashSet();
        Assert.True(heightened.Count > 20);
        Assert.DoesNotContain(events.OfType<StatusResistEvent>(), s => heightened.Contains(s.T));
        Assert.Contains(events.OfType<StatusResistEvent>(), s => !heightened.Contains(s.T));
    }

    [Theory]
    [InlineData(2, false)]
    [InlineData(3, true)]
    [InlineData(5, true)]
    public void Twin_Soul_shares_a_self_buff_at_half_strength(int tier, bool shared)
    {
        var ward = Stand(
            "ward", Sorcerer, NoteType.Buff, SkillCategory.Buff, SkillTag.Spell, cooldownMs: 60_000,
            affects: Affects.Self, effects: new ShieldEffect(AtkType.M, new ScaledValue(10000, 0), 5000));
        var friend = Player(At(2, 3), Stats(hp: Huge, atk: 1));

        var events = Fight(Hero(Sorcerer, tier, skills: new[] { ward }), friend, Dummy(Front()));

        var shields = events.OfType<ShieldGainEvent>().Where(s => s.T == 0).Select(s => (s.TargetId, s.Amount));
        Assert.Equal(shared ? new[] { (1, 100), (2, 50) } : new[] { (1, 100) }, shields);
    }
}
