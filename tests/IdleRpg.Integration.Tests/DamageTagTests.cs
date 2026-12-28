using IdleRpg.Core;
using static IdleRpg.Tests.BattleSetup;
using static IdleRpg.Tests.TierSetup;

namespace IdleRpg.Tests;

/// <summary>One test for each way damage is dealt (task 30).</summary>
public class DamageTagTests
{
    private static TagRegistry Tags => Game.Combat.Tags;

    private static bool Has(DamageEvent hit, string axis, string id) => Tags.Has(hit.Tags, axis, id);

    private static UnitSpec Fighter(params SkillDef[] skills) => Hero(new[] { ClassId.Fighter }, skills: skills);

    private static List<DamageEvent> Hits(params UnitSpec[] units) => Fight(units).OfType<DamageEvent>().ToList();

    private static void AssertTags(DamageEvent hit, params string[] wanted)
    {
        foreach (var reference in wanted)
        {
            var parts = reference.Split(':');
            Assert.True(
                Has(hit, parts[0], parts[1]),
                $"{hit.SourceId} lacks {reference}: {string.Join(", ", Tags.In(hit.Tags).Select(t => t.Axis + ":" + t.Id))}");
        }
    }

    [Fact]
    public void A_basic_attack_is_untyped_single_and_takes_its_kind_from_the_power()
    {
        var hit = Hits(Fighter(), Dummy(Front())).First(h => h.UnitId == 1);

        AssertTags(
            hit, "actor:self", "source:basic", "source:direct", "kind:physical", "power:pAtk",
            "element:untyped", "spread:single", "reach:melee");
        Assert.False(Has(hit, "element", "elemental"));
    }

    [Fact]
    public void A_skill_brings_its_own_tags()
    {
        var bolt = Stand("bolt", ClassId.Fighter, kind: SkillTag.Spell, effects: Damage(10000, AtkType.M))
            with { Tags = new[] { "spell", "fire" } };

        var hit = Hits(Fighter(bolt), Dummy(Front())).First(h => h.SourceId == "bolt");

        AssertTags(
            hit, "source:skill", "source:direct", "kind:spell", "power:mAtk", "element:fire",
            "element:elemental", "role:singleDamage", "role:attack", "class:fighter", "spread:single",
            "reach:ranged");
    }

    [Fact]
    public void A_part_with_its_own_element_takes_it_in_place_of_the_skills()
    {
        var smite = Stand("smite", ClassId.Fighter, effects: new[]
        {
            Damage(), (EffectDef)(new DamageEffect(AtkType.M, new ScaledValue(10000, 0), 1, 0, false, null, false)
                { Element = "radiant" }),
        });

        var hits = Hits(Fighter(smite), Dummy(Front())).Where(h => h.SourceId == "smite").Take(2).ToList();

        AssertTags(hits[0], "element:untyped", "power:pAtk");
        AssertTags(hits[1], "element:radiant", "element:elemental", "power:mAtk", "kind:physical");
    }

    [Fact]
    public void What_a_trigger_does_is_a_proc_of_the_owning_skill()
    {
        var thorn = Stand(
            "thorn", ClassId.Fighter, affects: Affects.Self,
            effects: new EffectDef[] { new TriggerEffect("hit", new[] { Damage() }, null, 100_000) });

        var hit = Hits(Fighter(thorn), Dummy(Front())).First(h => h.SourceId == "thorn");

        AssertTags(hit, "source:proc", "class:fighter");
        Assert.False(Has(hit, "source", "direct"));
    }

    [Fact]
    public void Ground_left_behind_is_an_area()
    {
        var pool = Stand("pool", ClassId.Fighter, effects: new EffectDef[]
        {
            new AreaEffect(3000, 1000, new[] { Damage() }),
        });

        var hit = Hits(Fighter(pool), Dummy(Front())).First(h => h.SourceId == "pool");

        AssertTags(hit, "source:area", "spread:multi");
    }

    [Theory]
    [InlineData(StatusId.Burn, "element:fire")]
    [InlineData(StatusId.Bleed, "element:untyped")]
    [InlineData(StatusId.Phantasm, "element:psychic")]
    [InlineData(StatusId.Poison, "element:poison")]
    public void Damage_over_time_takes_the_element_of_its_status(StatusId status, string element)
    {
        var effect = status == StatusId.Poison
            ? (EffectDef)new StatusEffect(StatusId.Poison, 5000, 0, new ScaledValue(10000, 0))
            : new OverTimeEffect(OverTimeKind.Damage, status, AtkType.P, new ScaledValue(10000, 0), 3000);
        var mark = Stand("mark", ClassId.Fighter, effects: effect);

        var hit = Hits(Fighter(mark), Dummy(Front())).First(h => h.SourceId == "mark");

        AssertTags(hit, "source:overTime", element);
    }

    [Fact]
    public void A_sleep_that_drains_is_damage_over_time()
    {
        var lull = Stand("lull", ClassId.Fighter, effects: new EffectDef[]
        {
            new StatusEffect(StatusId.Sleep, 5000, 0, new ScaledValue(10000, 0)),
        }) with { Traits = new[] { new SkillTrait(SkillTrait.SleepDrain, 500) } };

        var hit = Hits(Fighter(lull), Dummy(Front())).First(h => h.SourceId == "lull");

        AssertTags(hit, "source:overTime", "power:mAtk");
    }

    [Fact]
    public void A_reflection_keeps_the_hits_tags_but_the_reflector_does_it()
    {
        var guard = Stand(
            "guard", ClassId.Fighter, affects: Affects.Self,
            effects: new EffectDef[] { new ModifierEffect("reflectBp", new ScaledValue(5000, 0), 60_000, Affects.Self, null) });
        var attacker = Enemy(Front(), Stats(hp: Huge, atk: 50, range: 1, intervalMs: 1000));

        var back = Hits(Fighter(guard), attacker).First(h => h.SourceId == "reflect");

        AssertTags(back, "actor:self", "source:reflect", "kind:physical", "element:untyped", "spread:single");
        Assert.False(Has(back, "actor", "enemy"));
        Assert.False(Has(back, "source", "basic"));
    }

    [Fact]
    public void A_hit_taken_for_a_friend_keeps_its_tags_and_is_marked_redirected()
    {
        var ward = Stand(
            "ward", ClassId.Fighter, affects: Affects.Allies, effects: new EffectDef[]
            {
                new CustomEffect(
                    "takeHit",
                    new Dictionary<string, string> { ["shareBp"] = "5000", ["durationMs"] = "60000" }),
            });
        var guard = Fighter(ward) with { StartCell = At(2, 2) };
        var friend = Fighter() with { Name = "friend", StartCell = At(3, 3) };
        var attacker = Enemy(Front(), Stats(hp: Huge, atk: 50, range: 20, intervalMs: 1000));

        var hits = Hits(guard, friend, attacker);

        var taken = hits.First(h => Has(h, "flag", "redirected"));
        Assert.Equal(1, taken.TargetId);
        AssertTags(taken, "actor:enemy", "source:basic", "element:untyped", "flag:redirected");
    }
}
