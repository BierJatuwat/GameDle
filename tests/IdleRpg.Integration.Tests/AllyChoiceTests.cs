using IdleRpg.Core;
using static IdleRpg.Tests.BattleSetup;
using static IdleRpg.Tests.TierSetup;

namespace IdleRpg.Tests;

/// <summary>Who the player side gives a buff, a shield or a heal to.</summary>
public class AllyChoiceTests
{
    private static readonly ClassId Bard = ClassId.Bard;
    private static readonly ClassId Fighter = ClassId.Fighter;

    private static SkillDef Big(string id, ClassId classId, params EffectDef[] effects) =>
        Stand(id, classId, cooldownMs: 30_000, effects: effects.Length > 0 ? effects : new[] { Damage() });

    private static SkillDef Nothing(string id, ClassId? classId = null) => Stand(
        id, classId ?? Fighter, NoteType.Buff, SkillCategory.Buff, cooldownMs: 30_000, affects: Affects.Self,
        effects: new ModifierEffect("evasionBp", new ScaledValue(1, 0), 1000, Affects.Self, null));

    private static SkillDef Heal(SkillCategory category = SkillCategory.Heal) => Stand(
        "mend", Fighter, NoteType.Heal, category, cooldownMs: 60_000, affects: Affects.Allies,
        effects: new HealEffect(AtkType.M, new ScaledValue(10_000, 0)));

    private static SkillDef Sharpen() => Stand(
        "sharpen", Fighter, NoteType.Buff, SkillCategory.Buff, cooldownMs: 60_000, affects: Affects.Allies,
        effects: new ModifierEffect("damageDealtBp", new ScaledValue(1000, 0), 4000, Affects.Allies, null));

    private static UnitSpec Friend(HexCell cell, int hp = 1000, int? startHp = null, int atk = 60, bool pet = true)
    {
        var tags = pet ? new[] { UnitTag.Companion } : Array.Empty<UnitTag>();
        return Player(cell, Stats(hp: hp, atk: atk, range: 1), tags: tags) with { StartHp = startHp };
    }

    // In front of the hero, out of the way of the friends beside it.
    private static UnitSpec Foe() => Dummy(Front(2));

    private static int FirstTarget<T>(IReadOnlyList<BattleEvent> events, Func<T, string> source, string id,
        Func<T, int> target) where T : BattleEvent =>
        target(events.OfType<T>().First(e => source(e) == id));

    private static int Healed(IReadOnlyList<BattleEvent> events) =>
        FirstTarget<HealEvent>(events, h => h.SourceId, "mend", h => h.TargetId);

    private static int Inspired(IReadOnlyList<BattleEvent> events) =>
        FirstTarget<ModifierApplyEvent>(events, m => m.SourceId, "inspire", m => m.TargetId);

    [Fact]
    public void Inspire_passes_over_a_companion_whose_skills_do_no_damage()
    {
        var pet = Friend(At(2, 3), atk: 500) with
        {
            Skills = new[] { new EquippedSkill(Nothing("cheer"), 1) },
        };

        // The hero's own big skill is not ready until 8 seconds; the charge waits for it.
        var hero = Hero(Bard, 1, skills: new[] { Big("big", Bard) });
        hero = hero with { Skills = hero.Skills.Select(s => s with { InitialCooldownMs = 8000 }).ToArray() };

        var events = Fight(hero, pet, Foe());

        Assert.All(
            events.OfType<ModifierApplyEvent>().Where(m => m.SourceId == "inspire"),
            m => Assert.Equal(1, m.TargetId));
        Assert.Equal(1, Inspired(events));
    }

    [Fact]
    public void A_skill_without_damage_is_no_big_skill_once_there_is_someone_to_choose()
    {
        var hero = Hero(Bard, 1, skills: new[] { Nothing("hush", Bard) });

        var alone = Fight(hero, Foe());
        var accompanied = Fight(hero, Friend(At(2, 3)), Foe());

        // A character on its own is served as before.
        Assert.Contains(alone.OfType<GaugeUseEvent>(), g => g.UseId == "inspire");
        Assert.DoesNotContain(accompanied.OfType<GaugeUseEvent>(), g => g.UseId == "inspire");
    }

    [Fact]
    public void At_the_start_Inspire_goes_to_the_hardest_hitter_of_the_party()
    {
        var strong = Friend(At(2, 3), atk: 300, pet: false) with
        {
            Skills = new[] { new EquippedSkill(Big("smash", Fighter), 1) },
        };
        var weak = Friend(At(4, 3), atk: 40, pet: false) with
        {
            Skills = new[] { new EquippedSkill(Big("jab", Fighter), 1) },
        };

        var events = Fight(Hero(Bard, 1, skills: new[] { Big("big", Bard) }), weak, strong, Foe());

        Assert.Equal(3, Inspired(events));
    }

    [Fact]
    public void A_damage_buff_goes_to_whoever_has_done_the_damage()
    {
        // It casts at 6 seconds, when only the friend beside the enemy has hurt anyone.
        var buffer = Hero(new[] { Fighter }, skills: new[] { Sharpen() });
        buffer = buffer with
        {
            Skills = buffer.Skills.Select(s => s with { InitialCooldownMs = 6000 }).ToArray(),
            Stats = buffer.Stats with { AttackRange = 0, MoveMsPerHex = 1_000_000 },
        };
        var idle = Friend(At(0, 0), atk: 500, pet: false);
        idle = idle with { Stats = idle.Stats with { MoveMsPerHex = 1_000_000 } };
        var fighting = Friend(Front().Offset(3, 1), atk: 40, pet: false);
        fighting = fighting with { Stats = fighting.Stats with { AttackRange = 20 } };
        var quiet = Friend(At(6, 0), atk: 900, pet: false);
        quiet = quiet with { Stats = quiet.Stats with { AttackRange = 0, MoveMsPerHex = 1_000_000 } };

        var events = Fight(buffer, idle, fighting, quiet, Foe());

        var given = events.OfType<ModifierApplyEvent>().First(m => m.SourceId == "sharpen");
        Assert.Equal((6000, 3), (given.T, given.TargetId));
    }

    [Fact]
    public void A_heal_does_not_go_to_a_companion_while_its_owner_is_in_trouble()
    {
        var hero = Hero(new[] { Fighter }, skills: new[] { Heal() }) with { StartHp = 500 };

        var events = Fight(hero, Friend(At(2, 3), startHp: 100), Foe());

        Assert.Equal(1, Healed(events));
    }

    [Fact]
    public void A_hurt_companion_is_no_reason_to_heal_while_the_owner_is_safe()
    {
        var hero = Hero(new[] { Fighter }, skills: new[] { Heal() });

        var events = Fight(hero, Friend(At(2, 3), startHp: 100), Foe());

        // The turn goes to attacking instead.
        Assert.DoesNotContain(events.OfType<CastEvent>(), c => c.SkillId == "mend");
        Assert.Contains(events.OfType<BasicAttackEvent>(), a => a.UnitId == 1);
    }

    [Fact]
    public void The_players_condition_can_still_heal_the_companion_while_the_owner_is_safe()
    {
        var hero = Hero(new[] { Fighter }, skills: new[] { Heal() });
        hero = hero with
        {
            Skills = hero.Skills
                .Select(s => s with { Conditions = new SkillConditions { AllyHpBelowBp = 2000 } }).ToArray(),
        };

        var events = Fight(hero, Friend(At(2, 3), startHp: 100), Foe());

        Assert.Equal(2, Healed(events));
    }

    [Fact]
    public void A_damage_buff_goes_to_the_companion_that_has_done_the_most_damage()
    {
        var buffer = Hero(new[] { Fighter }, skills: new[] { Sharpen() });
        buffer = buffer with
        {
            Skills = buffer.Skills.Select(s => s with { InitialCooldownMs = 6000 }).ToArray(),
            Stats = buffer.Stats with { AttackRange = 0, MoveMsPerHex = 1_000_000 },
        };
        // A stand-in for the attacking companions to come.
        var pet = Friend(Front().Offset(3, 1), atk: 40);
        pet = pet with { Stats = pet.Stats with { AttackRange = 20 } };

        var events = Fight(buffer, pet, Foe());

        Assert.Equal(2, events.OfType<ModifierApplyEvent>().First(m => m.SourceId == "sharpen").TargetId);
    }

    [Fact]
    public void A_heal_over_an_area_still_reaches_the_companion()
    {
        var song = Heal() with
        {
            Targeting = new TargetingDef(0, new ShapeDef(ShapeType.Circle) { Radius = 3 }, Affects.Allies, false),
        };
        var hero = Hero(new[] { Fighter }, skills: new[] { song }) with { StartHp = 500 };

        var events = Fight(hero, Friend(At(2, 3), startHp: 100), Foe());

        Assert.Contains(events.OfType<HealEvent>(), h => h.SourceId == "mend" && h.TargetId == 2);
    }

    [Fact]
    public void Characters_of_a_party_still_heal_each_other()
    {
        var hero = Hero(new[] { Fighter }, skills: new[] { Heal() });
        var other = Friend(At(2, 3), startHp: 100, pet: false);

        var events = Fight(hero, other, Friend(At(4, 3), startHp: 50), Foe());

        Assert.Equal(2, Healed(events));
    }

    // One charge is all this bard can hold, so it starts full.
    private static UnitSpec FullBard(params EquippedSkill[] more)
    {
        var hero = Hero(Bard, 1);
        return hero with
        {
            Gauges = hero.Gauges
                .Select(g => g with { Def = g.Def with { MaxCharges = new[] { 1, 1, 1, 1, 1 } } }).ToArray(),
            Skills = more,
        };
    }

    [Fact]
    public void Inspire_is_used_on_a_full_gauge_once_someone_has_done_damage()
    {
        var events = Fight(FullBard(), Friend(At(2, 3), atk: 10), Foe());

        var used = events.OfType<GaugeUseEvent>().First(g => g.UseId == "inspire");
        var hit = events.OfType<DamageEvent>().First(d => d.UnitId != 3);
        Assert.True(used.T >= hit.T);
        // The bard has done far more than the companion.
        Assert.Equal(1, Inspired(events));
    }

    [Fact]
    public void A_bard_alone_keeps_a_full_gauge_as_before()
    {
        var events = Fight(FullBard(), Foe());

        Assert.DoesNotContain(events.OfType<GaugeUseEvent>(), g => g.UseId == "inspire");
    }

    [Fact]
    public void Grand_Finale_keeps_a_full_gauge()
    {
        var finale = new EquippedSkill(Game.Skills.Single(s => s.Id == "grand-finale"), 1)
        {
            InitialCooldownMs = 1_000_000_000,
        };

        var events = Fight(FullBard(finale), Friend(At(2, 3), atk: 10), Foe());

        Assert.DoesNotContain(events.OfType<GaugeUseEvent>(), g => g.UseId == "inspire");
    }

    [Fact]
    public void A_players_condition_still_comes_first()
    {
        var hero = Hero(new[] { Fighter }, skills: new[] { Heal() }) with { StartHp = 500 };
        hero = hero with
        {
            Skills = hero.Skills
                .Select(s => s with { Conditions = new SkillConditions { AllyHpBelowBp = 2000 } }).ToArray(),
        };

        var events = Fight(hero, Friend(At(2, 3), startHp: 100), Foe());

        Assert.Equal(2, Healed(events));
    }

    [Fact]
    public void A_shield_goes_first_to_whoever_a_big_skill_is_aimed_at()
    {
        var ward = Stand(
            "ward", Fighter, NoteType.Buff, SkillCategory.Defense, cooldownMs: 60_000, affects: Affects.Allies,
            effects: new ShieldEffect(AtkType.M, new ScaledValue(10_000, 0), 4000));
        var hero = Hero(new[] { Fighter }, skills: new[] { ward }) with { StartHp = 300 };
        hero = hero with { Skills = hero.Skills.Select(s => s with { InitialCooldownMs = 1000 }).ToArray() };
        // The big cast picks the nearest, which is the friend.
        var caster = BigCaster(At(0, 6));

        var events = Fight(hero, Friend(At(0, 3), pet: false), caster);

        var aimed = events.OfType<CastStartEvent>().First(c => c.SkillId == "big").TargetId;
        Assert.Equal(2, aimed);
        Assert.Equal(2, events.OfType<ShieldGainEvent>().First(s => s.SourceId == "ward").TargetId);
    }

    [Fact]
    public void An_enemy_chooses_as_it_always_has()
    {
        var buffer = Dummy(At(3, 6)) with
        {
            Skills = new[] { new EquippedSkill(Sharpen(), 1) },
        };
        var strong = Dummy(At(2, 6), hp: 1000, atk: 900);
        var hurt = Dummy(At(4, 6), hp: 1000, atk: 1) with { StartHp = 100 };

        var events = Fight(Hero(new[] { Fighter }, at: At(3, 4)), buffer, strong, hurt);

        // The lowest HP, not the biggest hitter.
        Assert.Equal(4, events.OfType<ModifierApplyEvent>().First(m => m.SourceId == "sharpen").TargetId);
    }
}
