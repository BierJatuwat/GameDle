using IdleRpg.Core;
using static IdleRpg.Tests.BattleSetup;
using static IdleRpg.Tests.TierSetup;

namespace IdleRpg.Tests;

public class ClericTierTests
{
    private static readonly ClassId Cleric = ClassId.Cleric;

    private static SkillDef Mend(int bp = 100_000) =>
        Stand(
            "mend", Cleric, NoteType.Heal, SkillCategory.Heal, SkillTag.Spell, cooldownMs: 60_000,
            affects: Affects.Self, effects: new HealEffect(AtkType.M, new ScaledValue(bp, 0)));

    [Theory]
    [InlineData(1, 90)] // 100 over, cut at the cap
    [InlineData(5, 250)] // 150 from the start of the fight plus 100 over
    public void Excess_healing_becomes_a_shield(int tier, int held)
    {
        var hero = Hero(Cleric, tier, skills: new[] { Mend() }) with { StartHp = 100 };

        var shields = Fight(hero, Dummy(Front())).OfType<ShieldGainEvent>().Where(s => s.SourceId == "overheal");

        Assert.Equal(held, shields.Last().Amount);
    }

    [Theory]
    [InlineData(1, 90)]
    [InlineData(5, 300)]
    public void The_shield_stops_at_the_cap(int tier, int cap)
    {
        var hero = Hero(Cleric, tier, skills: new[] { Mend(200_000) }) with { StartHp = 100 };

        var shields = Fight(hero, Dummy(Front())).OfType<ShieldGainEvent>().Where(s => s.SourceId == "overheal");

        Assert.Equal(cap, shields.Last().Amount);
        Assert.Equal(cap, shields.Last().ShieldTotal);
    }

    [Theory]
    [InlineData(2, 90)]
    [InlineData(5, 200)]
    public void Life_heals_when_someone_is_below_half(int tier, int amount)
    {
        var hero = Hero(Cleric, tier, new[] { "life" }) with { StartHp = 10 };

        var events = Fight(hero, Dummy(Front()));

        Assert.Equal(amount, events.OfType<HealEvent>().First(h => h.SourceId == "life").Amount);
        Assert.Equal(1000, events.OfType<GaugeChangeEvent>().First().Max);
    }

    [Theory]
    [InlineData(2, 135)]
    [InlineData(5, 300)]
    public void Light_bursts_on_the_last_enemy(int tier, int amount)
    {
        var events = Fight(Hero(Cleric, tier, new[] { "light" }), Dummy(Front()));

        Assert.Equal(amount, events.OfType<DamageEvent>().First(d => d.SourceId == "light").Amount);
    }

    [Theory]
    [InlineData(2, 110)]
    [InlineData(5, 250)]
    public void Protection_shields_against_a_big_skill(int tier, int amount)
    {
        var events = Fight(Hero(Cleric, tier, new[] { "protection" }), BigCaster(Front(), castMs: 110_000));

        Assert.Equal(amount, events.OfType<ShieldGainEvent>().First(s => s.SourceId == "protection").Amount);
    }

    [Theory]
    [InlineData(2, 60)]
    [InlineData(3, 84)]
    [InlineData(5, 84)]
    public void From_tier_3_companions_are_stronger(int tier, int amount)
    {
        var pet = Player(At(2, 3), Stats(hp: Huge, atk: 100)) with { Tags = new[] { UnitTag.Companion } };

        var events = Fight(Hero(Cleric, tier), pet, Dummy(Front()));

        Assert.Equal(amount, events.OfType<DamageEvent>().First(d => d.UnitId == 2).Amount);
    }

    [Theory]
    [InlineData(3, 0)]
    [InlineData(4, 120)]
    [InlineData(5, 150)]
    public void From_tier_4_the_fight_starts_with_half_the_cap_as_shield(int tier, int amount)
    {
        var events = Fight(Hero(Cleric, tier), Dummy(Front()));

        Assert.Equal(amount, events.OfType<ShieldGainEvent>().Where(s => s.T == 0).Sum(s => s.Amount));
    }

    [Theory]
    [InlineData(4, true)]
    [InlineData(5, false)]
    public void At_tier_5_the_shield_does_not_run_out(int tier, bool expires)
    {
        var hero = Hero(Cleric, tier) with { StartHp = 1000 };
        var idle = Enemy(Front(3), Stats(hp: Huge, atk: 1, range: 0, moveMs: 1_000_000));
        var far = hero with { Stats = hero.Stats with { AttackRange = 0, MoveMsPerHex = 1_000_000 } };

        var events = Fight(far, idle);

        Assert.Equal(expires, events.OfType<ShieldBreakEvent>().Any(s => s.Expired));
    }
}
