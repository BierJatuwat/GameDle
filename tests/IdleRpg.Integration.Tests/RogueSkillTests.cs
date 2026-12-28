using System.Text.Json;
using IdleRpg.Core;
using static IdleRpg.Tests.BattleSetup;
using static IdleRpg.Tests.TierSetup;

namespace IdleRpg.Tests;

/// <summary>Every Rogue skill at levels 1 and 5, and every awake of the level 1 skills.</summary>
public class RogueSkillTests
{
    private static SkillDef Def(string id) => Game.Skills.Single(s => s.Id == id);

    private static EquippedSkill Equip(string id, int level = 1, int delayMs = 0) =>
        new(Def(id), level) { InitialCooldownMs = delayMs };

    private static EquippedSkill Awakened(string id, int level, int choice = 0, int delayMs = 0) =>
        new(Awakening.Apply(Def(id), level, choice, Game.Combat.Progression.AwakeLevels), level)
        {
            InitialCooldownMs = delayMs,
        };

    // A tier I Rogue without Sneak Attack, so that damage is the skill's alone.
    private static UnitSpec Hero(params EquippedSkill[] skills)
    {
        var bare = TierSetup.Hero(ClassId.Rogue, 1);
        return bare with
        {
            Skills = skills,
            Gauges = Array.Empty<EquippedGauge>(),
            Stats = bare.Stats with { StatusPowerBp = 10_000 },
        };
    }

    // Enough MP for exactly one cast.
    private static UnitSpec Once(UnitSpec hero)
    {
        var cost = hero.Skills.Sum(s => s.Def.MpCost);
        return hero with { Stats = hero.Stats with { MaxMp = cost, MpRegenBpPerSec = 0 } };
    }

    private static UnitSpec With(UnitSpec hero, Func<UnitStats, UnitStats> change) =>
        hero with { Stats = change(hero.Stats) };

    private static EquippedSkill Poisoner(int stacks, SkillCategory category = SkillCategory.SingleDamage) =>
        new(
            Stand(
                "envenom", ClassId.Rogue, category: category, cooldownMs: 60_000,
                effects: Enumerable.Range(0, stacks)
                    .Select(_ => (EffectDef)new StatusEffect(StatusId.Poison, 8000, 0, new ScaledValue(10000, 0)))
                    .ToArray()),
            1);

    private static List<DamageEvent> From(IReadOnlyList<BattleEvent> events, string source) =>
        events.OfType<DamageEvent>().Where(d => d.SourceId == source).ToList();

    private static List<StatusApplyEvent> Applied(IReadOnlyList<BattleEvent> events, StatusId status) =>
        events.OfType<StatusApplyEvent>().Where(s => s.Status == status).ToList();

    private static int ModifierValue(IReadOnlyList<BattleEvent> events, string source, string stat) =>
        events.OfType<ModifierApplyEvent>().First(m => m.SourceId == source && m.Stat == stat).ValueBp;

    [Fact]
    public void The_Rogue_has_every_skill_of_the_source_table()
    {
        using var file = JsonDocument.Parse(File.ReadAllText(Path.Combine(TestPaths.Data, "skills-source.json")));
        var source = file.RootElement.EnumerateArray()
            .Where(r => r.GetProperty("class").GetString() == "Rogue")
            .Select(r => r.GetProperty("id").GetString()!)
            .Order();

        var converted = Game.Skills.Where(s => s.Category != SkillCategory.Mobility && !s.Forms.Any(f => f.Group == WeaponGroups.Melee) && s.Classes.Any(c => c.Class == ClassId.Rogue)).Select(s => s.Id);

        Assert.Equal(source, converted.Order());
    }

    [Theory]
    [InlineData("backstab", 1, 130)]
    [InlineData("backstab", 5, 194)]
    [InlineData("cut-throat", 1, 60)]
    [InlineData("cut-throat", 5, 60)]
    [InlineData("throwing-knives", 1, 30)]
    [InlineData("throwing-knives", 5, 46)]
    [InlineData("shadow-step", 1, 200)]
    [InlineData("shadow-step", 5, 288)]
    [InlineData("rampage", 1, 350)]
    [InlineData("rampage", 5, 490)]
    [InlineData("death-strike", 1, 900)]
    [InlineData("death-strike", 5, 1260)]
    public void Damage_skills_hit_for_their_share_of_attack(string id, int level, int amount)
    {
        var events = Fight(Hero(Equip(id, level)), Dummy(Front()));

        Assert.Equal(amount, From(events, id)[0].Amount);
    }

    [Theory]
    [InlineData("sneak-training", "sneakBonusBp", 1, 500)]
    [InlineData("sneak-training", "sneakBonusBp", 5, 2500)]
    [InlineData("light-feet", "evasionBp", 1, 100)]
    [InlineData("light-feet", "evasionBp", 5, 500)]
    [InlineData("uncanny-dodge", "firstHitTakenBp", 1, -1000)]
    [InlineData("uncanny-dodge", "firstHitTakenBp", 5, -5000)]
    [InlineData("evasion", "areaTakenBp", 1, -600)]
    [InlineData("evasion", "areaTakenBp", 5, -3000)]
    [InlineData("reliable-talent", "hitFloorBp", 1, 800)]
    [InlineData("reliable-talent", "hitFloorBp", 5, 4000)]
    [InlineData("death-mark", "damageTakenBp", 1, 2500)]
    [InlineData("death-mark", "damageTakenBp", 5, 2900)]
    [InlineData("stroke-of-luck", "critDamageBp", 1, 0)]
    [InlineData("stroke-of-luck", "critDamageBp", 5, 1600)]
    [InlineData("shadow-clone", "cloneBp", 1, 4000)]
    [InlineData("shadow-clone", "cloneBp", 5, 4800)]
    public void Skills_that_change_a_stat(string id, string stat, int level, int value)
    {
        var events = Fight(Hero(Equip(id, level)), Dummy(Front()));

        Assert.Equal(value, ModifierValue(events, id, stat));
    }

    [Theory]
    [InlineData(1, 60)]
    [InlineData(5, 69)]
    public void Vanish_hides_and_strengthens_the_next_hit(int level, int amount)
    {
        var events = Fight(Once(Hero(Equip("vanish", level))), Dummy(Front()));

        Assert.Equal(2000, Applied(events, StatusId.Stealth)[0].DurationMs);
        Assert.Equal(new[] { amount, 60 }, From(events, "basic").Where(d => d.UnitId == 1).Take(2).Select(d => d.Amount));
    }

    [Theory]
    [InlineData(1, 7)]
    [InlineData(5, 9)]
    public void Poison_Blade_poisons_on_every_hit(int level, int beat)
    {
        var events = Fight(Once(Hero(Equip("poison-blade", level))), Dummy(Front()));

        Assert.Equal(beat, From(events, "poison-blade")[0].Amount);
        var hits = From(events, "basic").Count(d => d.UnitId == 1 && d.T <= 6000);
        Assert.Equal(hits, Applied(events, StatusId.Poison).Count);
    }

    [Theory]
    [InlineData(1, 2000)]
    [InlineData(5, 2400)]
    public void Blinding_Powder_blinds(int level, int value)
    {
        var events = Fight(Hero(Equip("blinding-powder", level)), Dummy(Front()), Dummy(Front(2)));

        var blind = Applied(events, StatusId.Blind).Where(s => s.T == 0).ToList();
        Assert.Equal(2, blind.Count);
        Assert.All(blind, s => Assert.Equal((value, 3000), (s.ValueBp, s.DurationMs)));
    }

    [Theory]
    [InlineData(1, 135)]
    [InlineData(5, 195)]
    public void Rupture_uses_up_all_poison(int level, int amount)
    {
        var events = Fight(Hero(Poisoner(3), Equip("rupture", level)), Dummy(Front()));

        var burst = Assert.Single(From(events, "rupture"), d => d.T < 8000);
        Assert.Equal(amount, burst.Amount);
        Assert.Contains(events.OfType<StatusExpireEvent>(), e => e.T == burst.T && e is { Status: StatusId.Poison, Stacks: 0 });
        Assert.DoesNotContain(From(events, "envenom"), d => d.T > burst.T && d.T < 8000);
    }

    [Fact]
    public void Shadow_Step_goes_behind_the_farthest_enemy()
    {
        var far = At(3, 6);

        var events = Fight(Hero(Equip("shadow-step")), Dummy(Front(), hp: Huge * 2), Dummy(far));

        Assert.Equal(far.Offset(1), events.OfType<JumpEvent>().First().To);
        Assert.Equal(3, From(events, "shadow-step")[0].TargetId);
    }

    [Theory]
    [InlineData(1, 495, 330)]
    [InlineData(5, 693, 462)]
    public void Assassinate_always_crits_in_the_first_5_seconds(int level, int opening, int later)
    {
        var early = From(Fight(Hero(Equip("assassinate", level)), Dummy(Front())), "assassinate")[0];
        var late = From(Fight(Hero(Equip("assassinate", level, 6000)), Dummy(Front())), "assassinate")[0];

        Assert.Equal((true, opening), (early.Crit, early.Amount));
        Assert.Equal((false, later), (late.Crit, late.Amount));
    }

    [Theory]
    [InlineData(1, 7)]
    [InlineData(5, 9)]
    public void Toxic_Cloud_adds_a_stack_each_second(int level, int beat)
    {
        var events = Fight(Once(Hero(Equip("toxic-cloud", level))), Dummy(Front()));

        Assert.Equal(new[] { 1000, 2000, 3000, 4000, 5000, 6000 }, Applied(events, StatusId.Poison).Select(s => s.T));
        Assert.Equal(beat, From(events, "toxic-cloud")[0].Amount);
    }

    [Theory]
    [InlineData(1, 90)]
    [InlineData(5, 108)]
    public void Knock_Out_stuns_and_makes_the_next_hit_critical(int level, int amount)
    {
        var events = Fight(Once(Hero(Equip("knock-out", level))), Dummy(Front()));

        Assert.Equal(2000, Applied(events, StatusId.Stun)[0].DurationMs);
        var hit = From(events, "basic")[0];
        Assert.Equal((true, amount), (hit.Crit, hit.Amount));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(5, 5)]
    public void Plague_spreads_a_share_of_the_poison_on_death(int level, int stacks)
    {
        var victim = Dummy(Front(), hp: 100) with { Tags = new[] { UnitTag.Boss } };

        var events = Fight(Hero(Poisoner(5, SkillCategory.Finisher), Equip("plague", level)), victim, Dummy(Front(2)));

        Assert.Equal(stacks, Applied(events, StatusId.Poison).Count(s => s.SourceId == "plague" && s.TargetId == 3));
    }

    [Fact]
    public void Death_Strike_hides_after_a_kill()
    {
        var events = Fight(Hero(Equip("death-strike")), Dummy(Front(), hp: 100), Dummy(Front(3)));

        Assert.Equal(1, Applied(events, StatusId.Stealth)[0].TargetId);
    }

    [Theory]
    [InlineData(1, 40)]
    [InlineData(5, 48)]
    public void Shadow_Clone_repeats_skills_without_counting(int level, int echo)
    {
        var stab = new EquippedSkill(Stand("stab", ClassId.Fighter, cooldownMs: 60_000, effects: Damage()), 1);
        var hero = TierSetup.Hero(ClassId.Fighter, 1) with { Skills = new[] { Equip("shadow-clone", level), stab } };

        var events = Fight(Once(hero), Dummy(Front()));

        var hits = From(events, "stab");
        Assert.Equal(new[] { 100, echo }, hits.Where(d => d.T == hits[0].T).Select(d => d.Amount));
        Assert.Single(events.OfType<GaugeChangeEvent>(), g => g.T == hits[0].T);
        Assert.Single(events.OfType<ModifierApplyEvent>(), m => m.Stat == "cloneBp");
    }

    [Theory]
    [InlineData(1, 90)]
    [InlineData(5, 99)]
    public void Stroke_of_Luck_makes_every_attack_hit_and_crit(int level, int amount)
    {
        var hero = With(Hero(Equip("stroke-of-luck", level)), s => s with { AccuracyBp = 0 });

        var events = Fight(Once(hero), Dummy(Front()));

        Assert.DoesNotContain(events.OfType<MissEvent>(), m => m.UnitId == 1 && m.T < 5000);
        Assert.All(From(events, "basic").Where(d => d.UnitId == 1 && d.T < 5000), d => Assert.Equal((true, amount), (d.Crit, d.Amount)));
    }

    [Fact]
    public void Reliable_Talent_raises_the_lowest_chance_to_hit()
    {
        var blind = With(Hero(), s => s with { AccuracyBp = 0 });
        var reliable = With(Hero(Equip("reliable-talent", 5)), s => s with { AccuracyBp = 0 });

        var without = From(Fight(blind, Dummy(Front())), "basic").Count;
        var with = From(Fight(reliable, Dummy(Front())), "basic").Count;

        Assert.True(with > without * 3, $"{with} hits against {without}");
    }

    // ---- Awakes ----

    [Fact]
    public void Backstab_1_comes_back_half_a_second_sooner_after_a_Sneak_Attack()
    {
        var skill = Awakened("backstab", 6);
        var hero = TierSetup.Hero(ClassId.Rogue, 1) with { Skills = new[] { skill } };

        var casts = Fight(hero, Dummy(Front())).OfType<CastEvent>().Where(c => c.SkillId == "backstab").ToList();

        Assert.Equal(skill.Def.CooldownAt(6) - 500, casts[1].T - casts[0].T);
    }

    [Fact]
    public void Backstab_2_stabs_twice()
    {
        var events = Fight(Hero(Awakened("backstab", 11)), Dummy(Front()));

        Assert.Equal(new[] { 145, 145 }, From(events, "backstab").Where(d => d.T == 0).Select(d => d.Amount));
    }

    [Fact]
    public void Backstab_2_pierces_half_the_armor()
    {
        var armored = Dummy(Front());
        armored = armored with { Stats = armored.Stats with { Armor = 100 } };

        var events = Fight(Hero(Awakened("backstab", 11, choice: 1)), armored);

        Assert.Equal(193, From(events, "backstab")[0].Amount);
    }

    [Fact]
    public void Backstab_3_stabs_the_next_target_after_a_kill()
    {
        var events = Fight(Hero(Awakened("backstab", 16)), Dummy(Front(), hp: 100), Dummy(At(3, 3).Offset(0), hp: 50));

        var stabs = From(events, "backstab").Where(d => d.T == 0).ToList();
        Assert.Equal(2, stabs.Select(d => d.TargetId).Distinct().Count());
    }

    [Fact]
    public void Cut_Throat_1_halves_healing()
    {
        var mend = new EquippedSkill(
            Stand(
                "mend", ClassId.Fighter, category: SkillCategory.Buff, affects: Affects.Self,
                effects: new HealEffect(null, new ScaledValue(1000, 0))),
            1) { InitialCooldownMs = 1000 };
        var patient = Dummy(Front(), hp: 2000) with { StartHp = 1000, Skills = new[] { mend } };

        var events = Fight(Hero(Awakened("cut-throat", 6)), patient);

        Assert.Equal(-5000, ModifierValue(events, "cut-throat", "healTakenBp"));
        Assert.Equal(100, events.OfType<HealEvent>().First(h => h.SourceId == "mend").Amount);
    }

    [Fact]
    public void Cut_Throat_2_cuts_all_three_front_cells()
    {
        var events = Fight(
            Hero(Awakened("cut-throat", 11)),
            Dummy(At(3, 3).Offset(0)), Dummy(Front()), Dummy(At(3, 3).Offset(2)));

        Assert.Equal(3, From(events, "cut-throat").Count(d => d.T == 0));
    }

    [Fact]
    public void Cut_Throat_2_doubles_the_bleeding()
    {
        var events = Fight(Once(Hero(Awakened("cut-throat", 11, choice: 1))), Dummy(Front()));

        Assert.Equal(75, From(events, "cut-throat").First(d => d.T > 0).Amount);
    }

    [Theory]
    [InlineData(15, false)]
    [InlineData(16, true)]
    public void Cut_Throat_3_lets_the_bleeding_crit(int level, bool crits)
    {
        var hero = With(Hero(Awakened("cut-throat", level)), s => s with { CritChanceBp = 10_000 });

        var events = Fight(Once(hero), Dummy(Front()));

        Assert.Equal(crits, From(events, "cut-throat").First(d => d.T > 0).Crit);
    }

    [Fact]
    public void Poison_Blade_1_adds_two_stacks_a_hit()
    {
        var events = Fight(Once(Hero(Awakened("poison-blade", 6))), Dummy(Front()));

        var first = Applied(events, StatusId.Poison);
        Assert.Equal(2, first.Count(s => s.T == first[0].T));
    }

    [Theory]
    [InlineData(6, 10)]
    [InlineData(11, 20)]
    public void Poison_Blade_2_stacks_up_to_20(int level, int most)
    {
        var hero = With(Hero(Awakened("poison-blade", level)), s => s with { AttackIntervalMs = 200 });

        var events = Fight(Once(hero), Dummy(Front()));

        Assert.Equal(most, Applied(events, StatusId.Poison).Max(s => s.Stacks));
    }

    [Fact]
    public void Poison_Blade_2_weakens_the_poisoned()
    {
        var events = Fight(Hero(Awakened("poison-blade", 11, choice: 1)), Dummy(Front()));

        Assert.Equal(-1500, ModifierValue(events, "poison-blade", "damageDealtBp"));
    }

    [Theory]
    [InlineData(15, false)]
    [InlineData(16, true)]
    public void Poison_Blade_3_never_wears_off(int level, bool lasts)
    {
        var events = Fight(Once(Hero(Awakened("poison-blade", level))), Dummy(Front()));

        Assert.Equal(lasts, From(events, "poison-blade").Any(d => d.T > 30_000));
    }

    [Fact]
    public void Vanish_1_heals_on_hiding()
    {
        var events = Fight(Hero(Awakened("vanish", 6)) with { StartHp = 500 }, Dummy(Front()));

        Assert.Equal(50, events.OfType<HealEvent>().First(h => h.SourceId == "vanish").Amount);
    }

    [Fact]
    public void Vanish_2_hides_longer()
    {
        var events = Fight(Hero(Awakened("vanish", 11)), Dummy(Front()));

        Assert.Equal(3000, Applied(events, StatusId.Stealth)[0].DurationMs);
    }

    [Fact]
    public void Vanish_2_leaves_poison_around()
    {
        var events = Fight(Hero(Awakened("vanish", 11, choice: 1)), Dummy(Front()), Dummy(Front(3)));

        Assert.Equal(new[] { 2, 2, 2 }, Applied(events, StatusId.Poison).Where(s => s.T == 0).Select(s => s.TargetId));
    }

    [Fact]
    public void Vanish_3_starts_the_fight_hidden()
    {
        var events = Fight(Hero(Awakened("vanish", 16, delayMs: 30_000)), Dummy(Front()));

        var hidden = Applied(events, StatusId.Stealth)[0];
        Assert.Equal((0, 1), (hidden.T, hidden.TargetId));
    }
}
