using IdleRpg.Core;
using static IdleRpg.Tests.BattleSetup;
using static IdleRpg.Tests.TierSetup;

namespace IdleRpg.Tests;

public class RogueTierTests
{
    private static readonly ClassId Rogue = ClassId.Rogue;

    // Above the dummy, which faces down the board.
    private static readonly HexCell Behind = At(3, 5);

    private static readonly HexCell Foe = At(3, 4);

    // Cannot reach anyone, so it never turns to face its attacker.
    private static UnitSpec Still(HexCell cell) => Enemy(cell, Stats(hp: Huge, atk: 1, range: 0));

    private static List<DamageEvent> Mine(IReadOnlyList<BattleEvent> events, string source = "basic") =>
        events.OfType<DamageEvent>().Where(d => d.UnitId == 1 && d.SourceId == source).ToList();

    private static List<GaugeUseEvent> Uses(IReadOnlyList<BattleEvent> events, string use) =>
        events.OfType<GaugeUseEvent>().Where(g => g.UseId == use).ToList();

    [Theory]
    [InlineData(1, 69)] // 60 x 1.15
    [InlineData(5, 90)] // 60 x 1.5
    public void Sneak_Attack_from_behind(int tier, int amount)
    {
        var events = Fight(Hero(Rogue, tier, at: Behind), Still(Foe));

        Assert.All(Mine(events), d => Assert.Equal(amount, d.Amount));
    }

    [Fact]
    public void No_Sneak_Attack_from_the_front()
    {
        var events = Fight(Hero(Rogue, 1), Dummy(Front()));

        Assert.All(Mine(events), d => Assert.Equal(60, d.Amount));
    }

    [Fact]
    public void Sneak_Attack_on_a_target_with_a_status()
    {
        var trip = Stand(
            "trip", Rogue, cooldownMs: 60_000,
            effects: new StatusEffect(StatusId.Knockdown, 3000, 0, new ScaledValue(10000, 0)));

        var events = Fight(Hero(Rogue, 1, skills: new[] { trip }), Dummy(Front()));

        var hits = Mine(events);
        Assert.Equal(69, hits.First(d => d.T < 3000).Amount);
        Assert.Equal(60, hits.First(d => d.T > 3000).Amount);
    }

    [Fact]
    public void Sneak_Attack_out_of_hiding()
    {
        var hide = Stand(
            "hide", Rogue, cooldownMs: 60_000, affects: Affects.Self,
            effects: new StatusEffect(StatusId.Stealth, 5000, 0, new ScaledValue(10000, 0)));

        var events = Fight(Hero(Rogue, 1, skills: new[] { hide }), Dummy(Front()));

        var hits = Mine(events);
        Assert.Equal(new[] { 69, 60 }, hits.Take(2).Select(d => d.Amount));
    }

    [Theory]
    [InlineData(1, 3)]
    [InlineData(3, 3)]
    [InlineData(4, 2)]
    [InlineData(5, 2)]
    public void Subclass_effect_follows_every_few_sneak_attacks(int tier, int full)
    {
        var events = Fight(Hero(Rogue, tier, tier >= 2 ? new[] { "venom" } : null, at: Behind), Still(Foe));

        Assert.Equal(full, events.OfType<GaugeChangeEvent>().First().Max);
        if (tier >= 2)
        {
            var use = Uses(events, "venom")[0].T;
            Assert.Equal(full + 1, Mine(events).Count(d => d.T <= use));
        }
    }

    [Theory]
    [InlineData(2, 2)]
    [InlineData(5, 5)]
    public void Venom_poisons(int tier, int stacks)
    {
        var events = Fight(Hero(Rogue, tier, tier >= 2 ? new[] { "venom" } : null, at: Behind), Still(Foe));

        var use = Uses(events, "venom")[0].T;
        Assert.Equal(
            stacks,
            events.OfType<StatusApplyEvent>().Count(s => s.T == use && s.Status == StatusId.Poison));
    }

    [Theory]
    [InlineData(2, 2300)]
    [InlineData(5, 5000)]
    public void Cripple_slows_an_enemy_heading_for_a_friend(int tier, int slow)
    {
        // The enemy wants the friend, far below; the rogue keeps hitting it on the way.
        var friend = Player(At(6, 0), Stats(hp: Huge, atk: 1, range: 20));
        var walker = Enemy(At(6, 7), Stats(hp: Huge, atk: 1, range: 1, moveMs: 2000));
        var hero = Hero(Rogue, tier, new[] { "cripple" }, at: At(0, 0));
        var throwing = hero with { Stats = hero.Stats with { AttackRange = 20 } };
        var stun = throwing with
        {
            Skills = new[]
            {
                new EquippedSkill(
                    Stand(
                        "mark", Rogue, cooldownMs: 60_000,
                        effects: new StatusEffect(StatusId.Exposed, 60_000, 0, new ScaledValue(10000, 0))), 1),
            },
        };

        var events = Fight(stun, friend, walker);

        var applied = events.OfType<StatusApplyEvent>().First(s => s.Status == StatusId.Slow);
        Assert.Equal((slow, 3000), (applied.ValueBp, applied.DurationMs));
    }

    [Theory]
    [InlineData(2, 900)]
    [InlineData(5, 2000)]
    public void Phantom_withdraws_and_hides_when_surrounded(int tier, int ms)
    {
        var events = Fight(
            Hero(Rogue, tier, new[] { "phantom" }, at: Behind), Still(Foe), Dummy(At(3, 5).Neighbor(0)));

        var hidden = events.OfType<StatusApplyEvent>().First(s => s.Status == StatusId.Stealth);
        Assert.Equal(ms, hidden.DurationMs);
        Assert.Contains(events.OfType<MoveEvent>(), m => m.UnitId == 1 && m.T == hidden.T);
    }

    [Theory]
    [InlineData(2, 8, false)]
    [InlineData(3, 10, true)]
    public void Contagion_stretches_damage_over_time_and_lets_it_crit(int tier, int beats, bool crits)
    {
        var cut = Stand(
            "cut", Rogue, cooldownMs: 60_000,
            effects: new OverTimeEffect(
                OverTimeKind.Damage, StatusId.Bleed, AtkType.P, new ScaledValue(8000, 0), 8000));
        var hero = Hero(Rogue, tier, skills: new[] { cut });
        hero = hero with { Stats = hero.Stats with { CritChanceBp = 10000, AttackRange = 1 } };

        var ticks = Mine(Fight(hero, Dummy(Front())), "cut").Where(d => d.T <= 20_000).ToList();

        Assert.Equal(beats, ticks.Count);
        Assert.All(ticks, d => Assert.Equal(crits, d.Crit));
    }

    [Theory]
    [InlineData(4, 60)]
    [InlineData(5, 90)]
    public void From_tier_5_the_first_attack_on_each_enemy_is_a_Sneak_Attack(int tier, int first)
    {
        var events = Fight(Hero(Rogue, tier), Dummy(Front()));

        Assert.Equal(new[] { first, 60 }, Mine(events).Take(2).Select(d => d.Amount));
    }
}
