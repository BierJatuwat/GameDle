using IdleRpg.Core;
using static IdleRpg.Tests.BattleSetup;
using static IdleRpg.Tests.TierSetup;

namespace IdleRpg.Tests;

public class FighterTierTests
{
    private static readonly ClassId Fighter = ClassId.Fighter;

    [Theory]
    [InlineData(1, 30)]
    [InlineData(5, 100)]
    public void Free_attack(int tier, int amount)
    {
        var free = Fight(Hero(Fighter, tier), Dummy(Front())).OfType<DamageEvent>().First(d => d.SourceId == "freeAttack");

        Assert.Equal(amount, free.Amount);
    }

    [Theory]
    [InlineData(1, 4)]
    [InlineData(5, 3)]
    public void Momentum_fills_at(int tier, int full)
    {
        var events = Fight(Hero(Fighter, tier), Dummy(Front()));

        Assert.Equal(full, events.OfType<GaugeChangeEvent>().First().Max);
    }

    [Theory]
    [InlineData(2, 2300)]
    [InlineData(5, 5000)]
    public void Champion_raises_the_next_skills_crit_chance(int tier, int bonus)
    {
        Assert.Equal(bonus, Value("champion", tier));
        var strike = Stand("strike", Fighter, cooldownMs: 1500, effects: Damage());
        var hero = Hero(Fighter, tier, new[] { "champion" }, new[] { strike });

        var events = Fight(hero, Dummy(Front()));

        Assert.Contains(events.OfType<GaugeUseEvent>(), g => g.UseId == "champion");
        var spent = events.OfType<GaugeUseEvent>().First(g => g.UseId == "champion").T;
        var after = events.OfType<DamageEvent>().Where(d => d.SourceId == "strike" && d.T > spent).ToList();
        Assert.Contains(after, d => d.Crit);
        Assert.Contains(after, d => !d.Crit);
    }

    [Theory]
    [InlineData(2, 700)]
    [InlineData(5, 1500)]
    public void Breaker_knocks_down_an_enemy_casting_a_big_skill(int tier, int ms)
    {
        var events = Fight(Hero(Fighter, tier, new[] { "breaker" }), BigCaster(Front()));

        var down = events.OfType<StatusApplyEvent>().First(s => s.Status == StatusId.Knockdown);
        Assert.Equal(ms, down.DurationMs);
        Assert.Contains(events.OfType<CastInterruptedEvent>(), c => c.T == down.T);
    }

    [Theory]
    [InlineData(2, -1800)]
    [InlineData(5, -4000)]
    public void Guardian_cuts_damage_taken_below_half_hp(int tier, int value)
    {
        var hurt = Hero(Fighter, tier, new[] { "guardian" }) with { StartHp = 100 };

        var modifier = Fight(hurt, Dummy(Front())).OfType<ModifierApplyEvent>().First(m => m.SourceId == "guardian");

        Assert.Equal((value, 3000), (modifier.ValueBp, modifier.DurationMs));
        Assert.DoesNotContain(
            Fight(Hero(Fighter, tier, new[] { "guardian" }), Dummy(Front())).OfType<GaugeUseEvent>(),
            g => g.UseId == "guardian");
    }

    [Theory]
    [InlineData(2, SkillTag.Spell, 0)]
    [InlineData(3, SkillTag.Physical, 1)]
    [InlineData(5, SkillTag.Spell, 2)]
    public void Spellblade_adds_hits_to_the_attack_after_a_skill(int tier, string kind, int extra)
    {
        var skill = Stand("cast", Fighter, kind: kind, cooldownMs: 60_000, effects: Damage());

        var events = Fight(Hero(Fighter, tier, skills: new[] { skill }), Dummy(Front()));

        var first = events.OfType<BasicAttackEvent>().First(a => a.UnitId == 1).T;
        var hits = events.OfType<DamageEvent>().Where(d => d.SourceId == "spellblade" && d.T == first).ToList();
        Assert.Equal(Enumerable.Repeat(60, extra), hits.Select(h => h.Amount));
    }

    [Theory]
    [InlineData(3, false)]
    [InlineData(4, true)]
    public void Momentum_starts_full_from_tier_4(int tier, bool full)
    {
        var events = Fight(Hero(Fighter, tier), Dummy(Front()));

        Assert.Equal(full, events.OfType<GaugeUseEvent>().Any(g => g.T == 0));
    }

    [Fact]
    public void A_subclass_use_needs_its_subclass_chosen()
    {
        var error = Assert.Throws<ArgumentException>(
            () => Hero(new[] { Fighter, Fighter, Fighter }, uses: new[] { "champion" }));

        Assert.Contains(BuildErrorCodes.GaugeUseNotAvailable, error.Message);
    }

    private static int Value(string use, int tier) =>
        Game.ClassTiers.Gauges.SelectMany(g => g.Uses).Single(u => u.Id == use).ValueAt(tier);
}
