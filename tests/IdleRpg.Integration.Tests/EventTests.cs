using IdleRpg.Core;
using IdleRpg.Data;
using static IdleRpg.Tests.BattleSetup;
using static IdleRpg.Tests.TierSetup;

namespace IdleRpg.Tests;

/// <summary>The event groups and the definitions that must hold (task 30).</summary>
public class EventTests
{
    private static EventRegistry Events => Game.Combat.Events;

    private static UnitSpec Fighter(params SkillDef[] skills) => Hero(new[] { ClassId.Fighter }, skills: skills);

    private static (IReadOnlyList<BattleEvent> Log, List<Occurrence> Heard) Watch(params UnitSpec[] units)
    {
        var heard = new List<Occurrence>();
        var log = BattleEngine.Run(Input(units) with { Config = Exact, Observer = heard.Add }).Events;
        return (log, heard);
    }

    // A skill on the hero that shields the hero each time an event is heard, at most once an occurrence.
    private static SkillDef Listener(
        string on, int cooldownMs = 0, TagFilterDef? filter = null, string id = "ear") =>
        Stand(
            id, ClassId.Fighter, affects: Affects.Self, cooldownMs: 600_000,
            effects: new EffectDef[]
            {
                new TriggerEffect(
                    on, new EffectDef[] { new ShieldEffect(null, new ScaledValue(100, 0), 600_000) }, null,
                    cooldownMs)
                {
                    Filter = filter,
                },
            });

    private static int Answers(IReadOnlyList<BattleEvent> log, string id = "ear") =>
        log.OfType<ShieldGainEvent>().Count(e => e.SourceId == id);

    private static UnitSpec Attacker(int hp = Huge, int atk = 50) =>
        Enemy(Front(), Stats(hp: hp, atk: atk, range: 1, intervalMs: 1000));

    // What happened before the listening skill was cast could not be heard.
    private static IEnumerable<BattleEvent> AfterTheEarIsUp(IReadOnlyList<BattleEvent> log) =>
        log.SkipWhile(e => e is not CastEvent { SkillId: "ear" });

    [Fact]
    public void Every_child_occurrence_is_also_its_parents_and_damage_is_counted_once_each()
    {
        var burn = Stand(
            "burn", ClassId.Fighter,
            effects: new OverTimeEffect(OverTimeKind.Damage, StatusId.Burn, AtkType.P, new ScaledValue(30000, 0), 3000));

        var (log, heard) = Watch(Fighter(burn), Attacker(hp: 900));

        foreach (var occurrence in heard)
        {
            foreach (var name in occurrence.Events)
            {
                Assert.All(Events.Including(name), parent => Assert.Contains(parent, occurrence.Events));
            }
        }

        Assert.Equal(
            log.OfType<DamageEvent>().Count(), heard.Count(o => o.Events.Contains("damageTaken")));
        Assert.Contains(heard, o => o.Events.Contains("statusInflicted"));
        Assert.Contains(heard, o => o.Events.Contains("kill") && o.Events.Contains("fallen"));
        Assert.Contains(heard, o => o.Events.Contains("selfDeath"));
    }

    [Fact]
    public void A_hit_the_shield_takes_whole_is_damage_taken_and_absorbed_but_no_hp_lost()
    {
        var wall = Stand(
            "wall", ClassId.Fighter, affects: Affects.Self,
            effects: new EffectDef[] { new ShieldEffect(null, new ScaledValue(100_000, 0), 600_000) });

        var (_, heard) = Watch(Fighter(wall), Attacker(atk: 10));

        var taken = heard.Where(o => o.ReceiverId == 1 && o.Events.Contains("damageTaken")).ToList();
        Assert.NotEmpty(taken);
        Assert.All(taken.Skip(1), o =>
        {
            Assert.Contains("shieldAbsorb", o.Events);
            Assert.Contains("defended", o.Events);
            Assert.DoesNotContain("hpLost", o.Events);
        });
    }

    [Fact]
    public void A_miss_is_no_damage_taken()
    {
        var nimble = Fighter() with { Stats = Fighter().Stats with { EvasionBp = 10000 } };

        var (_, heard) = Watch(nimble, Attacker());

        var misses = heard.Where(o => o.ReceiverId == 1 && o.Events.Contains("evade")).ToList();
        Assert.NotEmpty(misses);
        Assert.All(misses, o =>
        {
            Assert.DoesNotContain("damageTaken", o.Events);
            Assert.Contains("meleeEvade", o.Events);
            Assert.Contains("defended", o.Events);
        });
    }

    [Fact]
    public void Hp_paid_for_a_cast_is_only_that()
    {
        var blood = Stand("blood", ClassId.Fighter, effects: Damage()) with
        {
            Traits = new[] { new SkillTrait(SkillTrait.HpForDamage, 5000) { CostBp = 1000, FloorBp = 1000 } },
        };

        var (_, heard) = Watch(Fighter(blood), Dummy(Front()));

        var paid = heard.First(o => o.Events.Contains("hpPaid"));
        Assert.Equal(new[] { "hpPaid" }, paid.Events);
        Assert.DoesNotContain(
            heard, o => o.DoerId == 1 && o.ReceiverId == 1 && o.Events.Contains("damageTaken"));
    }

    [Fact]
    public void Damage_over_time_and_ground_are_damage_taken_but_not_a_hit_taken()
    {
        var burn = Stand(
            "burn", ClassId.Fighter,
            effects: new OverTimeEffect(OverTimeKind.Damage, StatusId.Burn, AtkType.P, new ScaledValue(30000, 0), 3000));
        var pool = Stand("pool", ClassId.Fighter, effects: new EffectDef[]
        {
            new AreaEffect(3000, 1000, new[] { Damage() }),
        });

        var (_, heard) = Watch(Fighter(burn, pool), Dummy(Front()));

        var other = heard
            .Where(o => o.Events.Contains("damageTaken")
                && (Game.Combat.Tags.Has(o.Tags, "source", "overTime") || Game.Combat.Tags.Has(o.Tags, "source", "area")))
            .ToList();
        Assert.NotEmpty(other);
        Assert.All(other, o => Assert.DoesNotContain("hitTaken", o.Events));
    }

    [Fact]
    public void A_trigger_answers_once_even_when_parent_and_child_both_happen()
    {
        var (log, _) = Watch(Fighter(Listener("damageTaken")), Attacker());

        // The blow that fells the hero finds nobody to answer it.
        Assert.Equal(AfterTheEarIsUp(log).OfType<DamageEvent>().Count(e => e.TargetId == 1 && e.HpLeft > 0), Answers(log));

        var nimble = Fighter(Listener("defended")) with { Stats = Fighter().Stats with { EvasionBp = 10000 } };
        var (dodged, _) = Watch(nimble, Attacker());

        // Defended is a miss, or a hit the shield took some of.
        var up = AfterTheEarIsUp(dodged).ToList();
        Assert.Equal(
            up.OfType<MissEvent>().Count(e => e.TargetId == 1)
                + up.OfType<DamageEvent>().Count(e => e.TargetId == 1 && e.Absorbed > 0 && e.HpLeft > 0),
            Answers(dodged));
    }

    [Theory]
    [InlineData("damageDealt")]
    [InlineData("statusInflicted")]
    public void The_doer_hears_its_side(string on)
    {
        var mark = Stand(
            "mark", ClassId.Fighter, effects: new EffectDef[]
            {
                new StatusEffect(StatusId.Curse, 5000, 0, new ScaledValue(10000, 0)), Damage(),
            });

        var (log, _) = Watch(Fighter(Listener(on), mark), Dummy(Front()));

        Assert.True(Answers(log) > 0);
    }

    [Fact]
    public void Killing_outright_is_the_skills_own_damage_and_no_hit()
    {
        var word = Stand("word", ClassId.Fighter, effects: new EffectDef[]
        {
            new CustomEffect("wordKill", new Dictionary<string, string>
            {
                ["thresholdBp"] = "20000", ["bossBp"] = "0", ["bossPerLevelBp"] = "0",
            }),
        });

        var (log, heard) = Watch(Fighter(word), Dummy(Front(), hp: 5000));

        var hit = log.OfType<DamageEvent>().First(e => e.SourceId == "word");
        Assert.True(Game.Combat.Tags.Has(hit.Tags, "source", "skill"));
        var slain = heard.First(o => o.Events.Contains("damageTaken") && o.T == hit.T && o.ReceiverId == hit.TargetId
            && Game.Combat.Tags.Has(o.Tags, "role", "singleDamage"));
        Assert.Contains("hitTaken", slain.Events);
        Assert.DoesNotContain("hit", slain.Events);
    }

    [Fact]
    public void A_summon_running_out_of_time_takes_no_damage_and_is_nobodys_kill()
    {
        var call = Stand(
            "call", ClassId.Fighter, affects: Affects.Self, cooldownMs: 600_000,
            effects: new EffectDef[] { new SummonEffect("helper", 1, 2000, "caster") { HpShareBp = 5000 } });
        var far = Dummy(At(0, 7), atk: 0) with { Stats = Stats(hp: Huge, atk: 1, range: 1, moveMs: 1_000_000) };

        var (log, heard) = Watch(Fighter(call), far);

        var summon = log.OfType<SpawnEvent>().Single(e => e.Name == "helper").UnitId;
        Assert.Contains(log.OfType<DeathEvent>(), e => e.UnitId == summon);
        Assert.Contains(heard, o => o.ReceiverId == summon && o.Events.Contains("selfDeath"));
        Assert.DoesNotContain(heard, o => o.ReceiverId == summon && o.Events.Contains("damageTaken"));
        Assert.DoesNotContain(heard, o => o.Events.Contains("kill"));
    }

    [Fact]
    public void A_filter_lets_through_only_its_tags()
    {
        var fire = new TagFilterDef(new[] { "element:fire" }, Array.Empty<string>(), Array.Empty<string>());

        var (log, _) = Watch(Fighter(Listener("damageDealt", filter: fire)), Dummy(Front()));

        Assert.Equal(0, Answers(log));
    }
}
