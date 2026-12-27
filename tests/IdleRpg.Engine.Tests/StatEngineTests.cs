using IdleRpg.Core;
using static IdleRpg.Tests.BattleSetup;

namespace IdleRpg.Tests;

/// <summary>The unit values stats feed into: cooldown speed, the low damage roll and the evasion cap.</summary>
public class StatEngineTests
{
    private static UnitStats Caster(int cooldownSpeedBp) =>
        Stats(hp: 1000, range: 0) with { CooldownSpeedBp = cooldownSpeedBp, CritChanceBp = 0, MaxMp = 100 };

    private static UnitSpec Dummy(HexCell cell, int evasionBp = 0) =>
        Enemy(cell, Stats(hp: 1_000_000, atk: 1, range: 20, intervalMs: 1_000_000, evasionBp: evasionBp));

    private static EquippedSkill Zap(int cooldownMs) =>
        new(
            new SkillDef(
                "zap", "zap", SkillKind.Active, Array.Empty<SkillClassDef>(), 20, SkillCategory.SingleDamage,
                NoteType.Attack, new[] { SkillTag.Spell }, cooldownMs, 0, 0, false,
                new TargetingDef(4, new ShapeDef(ShapeType.Single), Affects.Enemies, false, null),
                new EffectDef[]
                {
                    new DamageEffect(AtkType.P, new ScaledValue(100, 0), 1, 0, true, null, false),
                }),
            1);

    [Theory]
    [InlineData(0, 6000)]
    [InlineData(2500, 4800)]
    [InlineData(10000, 3000)]
    [InlineData(2400, 4900)]
    public void Cooldown_speed_shortens_the_wait_rounded_up_to_a_tick(int speedBp, int gap)
    {
        var result = Run(
            Player(At(3, 3), Caster(speedBp)) with { Skills = new[] { Zap(6000) } },
            Dummy(At(3, 4)));

        var casts = result.Events.OfType<CastEvent>().Select(c => c.T).Take(3).ToList();

        Assert.Equal(new[] { 0, gap, gap * 2 }, casts);
    }

    private static List<int> Rolls(int bonusBp)
    {
        var config = Config with { HitMaxBp = 10000 };
        var hero = Player(At(3, 3), Stats(hp: 1000, atk: 10000, accuracyBp: 10000) with
        {
            CritChanceBp = 0, VarianceMinBonusBp = bonusBp,
        });
        var result = BattleEngine.Run(Input(new[] { hero, Dummy(At(3, 4)) }) with { Config = config });
        return result.Events.OfType<DamageEvent>().Where(d => d.UnitId == 1).Select(d => d.Amount).ToList();
    }

    [Fact]
    public void A_higher_low_roll_lifts_the_weakest_hits_and_keeps_the_best()
    {
        // A basic attack is 60% of 10000 attack, so a roll of x bp deals x * 0.6.
        Assert.True(Rolls(0).Min() < 5400);
        var lifted = Rolls(960);
        Assert.All(lifted, d => Assert.InRange(d, 5676, 6900));
    }

    [Fact]
    public void A_low_roll_above_the_high_roll_stops_at_it()
    {
        Assert.All(Rolls(20000), d => Assert.Equal(6900, d));
    }

    private static int Misses(int evasionBp)
    {
        var hero = Player(At(3, 3), Stats(hp: 1000, accuracyBp: 9000));
        var result = Run(hero, Dummy(At(3, 4), evasionBp));
        return result.Events.OfType<MissEvent>().Count(m => m.UnitId == 1);
    }

    [Fact]
    public void Evasion_past_the_cap_changes_nothing()
    {
        Assert.True(Misses(6000) > Misses(3000));
        Assert.Equal(Misses(6000), Misses(9000));
        Assert.Equal(Misses(6000), Misses(20000));
    }
}
