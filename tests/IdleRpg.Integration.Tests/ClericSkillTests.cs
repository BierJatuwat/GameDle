using System.Text.Json;
using IdleRpg.Core;
using static IdleRpg.Tests.BattleSetup;
using static IdleRpg.Tests.TierSetup;

namespace IdleRpg.Tests;

/// <summary>Every Cleric skill at levels 1 and 5.</summary>
public class ClericSkillTests
{
    private static SkillDef Def(string id) => Game.Skills.Single(s => s.Id == id);

    private static EquippedSkill Equip(string id, int level = 1, int delayMs = 0) =>
        new(Def(id), level) { InitialCooldownMs = delayMs };

    // A tier I Cleric without Channel Divinity, so that numbers are the skill's alone.
    private static UnitSpec Hero(params EquippedSkill[] skills)
    {
        var bare = TierSetup.Hero(ClassId.Cleric, 1);
        return bare with
        {
            Skills = skills,
            Gauges = Array.Empty<EquippedGauge>(),
            Stats = bare.Stats with { StatusPowerBp = 10_000, MaxMp = 200 },
        };
    }

    // The same, keeping the class mechanic for Overheal.
    private static UnitSpec Overhealer(int startHp, params EquippedSkill[] skills) =>
        TierSetup.Hero(ClassId.Cleric, 1) with { Skills = skills, StartHp = startHp };

    private static UnitSpec Once(UnitSpec hero)
    {
        var cost = hero.Skills.Sum(s => s.Def.MpCost);
        return hero with { Stats = hero.Stats with { MaxMp = cost, MpRegenBpPerSec = 0 } };
    }

    private static UnitSpec Friend(int col, int startHp = 1000, int maxHp = 1000) =>
        TierSetup.Hero(ClassId.Fighter, 1) with
        {
            Gauges = Array.Empty<EquippedGauge>(),
            Stats = TierSetup.Hero(ClassId.Fighter, 1).Stats with { MaxHp = maxHp, PAtk = 1 },
            StartCell = At(col, 3),
            StartHp = startHp,
        };

    private static List<DamageEvent> From(IReadOnlyList<BattleEvent> events, string source) =>
        events.OfType<DamageEvent>().Where(d => d.SourceId == source).ToList();

    private static List<HealEvent> Heals(IReadOnlyList<BattleEvent> events, string source) =>
        events.OfType<HealEvent>().Where(h => h.SourceId == source).ToList();

    private static List<ModifierApplyEvent> Modifiers(IReadOnlyList<BattleEvent> events, string source, string stat) =>
        events.OfType<ModifierApplyEvent>().Where(m => m.SourceId == source && m.Stat == stat).ToList();

    [Fact]
    public void The_Cleric_has_every_skill_of_the_source_table()
    {
        using var file = JsonDocument.Parse(File.ReadAllText(Path.Combine(TestPaths.Data, "skills-source.json")));
        var source = file.RootElement.EnumerateArray()
            .Where(r => r.GetProperty("class").GetString() == "Cleric")
            .Select(r => r.GetProperty("id").GetString()!)
            .Order();

        var converted = Game.Skills.Where(s => s.Category != SkillCategory.Mobility && s.Classes.Any(c => c.Class == ClassId.Cleric)).Select(s => s.Id);

        Assert.Equal(source, converted.Order());
    }

    [Theory]
    [InlineData("guiding-bolt", 1, 140)]
    [InlineData("guiding-bolt", 5, 280)]
    [InlineData("inflict-wounds", 1, 110)]
    [InlineData("inflict-wounds", 5, 230)]
    [InlineData("flame-strike", 1, 350)]
    [InlineData("flame-strike", 5, 502)]
    [InlineData("harm", 1, 490)]
    [InlineData("harm", 5, 686)]
    [InlineData("fire-storm", 1, 385)]
    [InlineData("fire-storm", 5, 545)]
    [InlineData("earthquake", 1, 450)]
    [InlineData("earthquake", 5, 630)]
    [InlineData("spirit-guardians", 1, 50)]
    [InlineData("spirit-guardians", 5, 72)]
    [InlineData("spiritual-weapon", 1, 37)]
    [InlineData("spiritual-weapon", 5, 53)]
    [InlineData("guardian-of-faith", 1, 200)]
    [InlineData("guardian-of-faith", 5, 280)]
    [InlineData("gate", 1, 200)]
    [InlineData("gate", 5, 280)]
    public void Damage_skills_hit_for_their_share_of_attack(string id, int level, int amount)
    {
        var events = Fight(Hero(Equip(id, level)), Dummy(Front()), Dummy(At(3, 3).Offset(0)));

        Assert.Equal(amount, From(events, id)[0].Amount);
    }

    [Theory]
    [InlineData("cure-wounds", 1, 120)]
    [InlineData("cure-wounds", 5, 240)]
    [InlineData("mass-cure-wounds", 1, 250)]
    [InlineData("mass-cure-wounds", 5, 362)]
    [InlineData("heal", 1, 700)]
    [InlineData("heal", 5, 980)]
    [InlineData("regenerate", 1, 50)]
    [InlineData("regenerate", 5, 70)]
    public void Healing_skills_restore_their_share_of_attack(string id, int level, int amount)
    {
        var events = Fight(Once(Hero(Equip(id, level))) with { StartHp = 5 }, Dummy(Front()));

        Assert.Equal(amount, Heals(events, id)[0].Amount);
    }

    [Theory]
    [InlineData("bless", "accuracyBp", 1, 1000)]
    [InlineData("bless", "accuracyBp", 5, 1400)]
    [InlineData("bless", "statusResistBp", 1, 1000)]
    [InlineData("bless", "statusResistBp", 5, 1400)]
    [InlineData("disciple-of-life", "healPowerBp", 1, 300)]
    [InlineData("disciple-of-life", "healPowerBp", 5, 1500)]
    [InlineData("sacred-armor", "overhealCapBp", 1, 400)]
    [InlineData("sacred-armor", "overhealCapBp", 5, 2000)]
    [InlineData("holy-aura", "hitTakenBp", 1, -2000)]
    [InlineData("holy-aura", "hitTakenBp", 5, -2400)]
    [InlineData("inflict-wounds", "damageDealtBp", 1, -1000)]
    [InlineData("inflict-wounds", "damageDealtBp", 5, -1000)]
    [InlineData("death-ward", "deathWardBp", 1, 10000)]
    [InlineData("death-ward", "deathWardBp", 5, 10000)]
    public void Skills_that_change_a_stat(string id, string stat, int level, int value)
    {
        var events = Fight(Hero(Equip(id, level)), Dummy(Front()));

        Assert.Equal(value, Modifiers(events, id, stat)[0].ValueBp);
    }

    [Theory]
    [InlineData("hold-person", StatusId.Hold, 2000)]
    [InlineData("earthquake", StatusId.Knockdown, 1500)]
    public void Skills_that_leave_a_status(string id, StatusId status, int duration)
    {
        var dummy = Dummy(Front()) with { Tags = new[] { UnitTag.Humanoid } };

        var events = Fight(Once(Hero(Equip(id))), dummy);

        Assert.Equal(duration, events.OfType<StatusApplyEvent>().First(s => s.Status == status).DurationMs);
    }

    [Theory]
    [InlineData(1, 120)]
    [InlineData(5, 160)]
    public void Fire_Storm_also_burns(int level, int total)
    {
        var events = Fight(Once(Hero(Equip("fire-storm", level))), Dummy(Front()));

        var burnt = From(events, "fire-storm").Skip(1).Sum(d => d.Amount);
        // The burn is a fixed 120%; only the blast grows.
        Assert.Equal(120, burnt);
        Assert.True(From(events, "fire-storm")[0].Amount > total);
    }

    [Fact]
    public void Guiding_Bolt_makes_the_next_attack_likelier_to_hit()
    {
        var hero = Once(Hero(Equip("guiding-bolt")));
        // Half a chance to hit on its own.
        var target = Dummy(Front()) with { Stats = Dummy(Front()).Stats with { EvasionBp = 5000 } };
        var hits = 0;
        var plain = 0;
        for (ulong seed = 1; seed <= 200; seed++)
        {
            var events = BattleEngine.Run(Input(new[] { hero, target }, seed) with { Config = Exact with { HitMaxBp = 9500 } }).Events;
            if (From(events, "guiding-bolt").Count == 0)
            {
                continue;
            }

            var next = events.First(e => e is DamageEvent { UnitId: 1, SourceId: "basic" } or MissEvent { UnitId: 1, SourceId: "basic" });
            plain++;
            hits += next is DamageEvent ? 1 : 0;
        }

        Assert.InRange(hits * 100 / plain, 60, 80);
    }

    [Theory]
    [InlineData(1, 1600)]
    [InlineData(5, 2240)]
    public void Gate_and_its_angel_deal_their_total_over_8_seconds(int level, int total)
    {
        var events = Fight(Once(Hero(Equip("gate", level))), Dummy(Front()));

        var angel = events.OfType<SpawnEvent>().Single(s => s.UnitId == 3);
        Assert.Equal((1000, Side.Player), (angel.MaxHp, angel.Side));
        Assert.Equal(total, From(events, "gate").Sum(d => d.Amount));
        Assert.Equal(8000, events.OfType<DeathEvent>().Single(d => d.UnitId == 3).T);
    }

    [Theory]
    [InlineData(1, 296)]
    [InlineData(5, 424)]
    public void Spiritual_Weapon_takes_no_cell_and_strikes_8_times(int level, int total)
    {
        var events = Fight(Once(Hero(Equip("spiritual-weapon", level))), Dummy(Front()));

        Assert.Equal(2, events.OfType<SpawnEvent>().Count());
        Assert.Equal(8, From(events, "spiritual-weapon").Count);
        Assert.Equal(total, From(events, "spiritual-weapon").Sum(d => d.Amount));
    }

    [Fact]
    public void Guardian_of_Faith_stands_with_half_the_HP_and_strikes_each_enemy_once()
    {
        var events = Fight(Once(Hero(Equip("guardian-of-faith"))), Dummy(Front()), Dummy(At(3, 3).Offset(0)));

        var guardian = events.OfType<SpawnEvent>().Single(s => s.UnitId == 4);
        Assert.Equal(500, guardian.MaxHp);
        var struck = From(events, "guardian-of-faith").Select(d => d.TargetId).ToList();
        Assert.Equal(struck.Distinct(), struck);
        Assert.DoesNotContain(events.OfType<MoveEvent>(), m => m.UnitId == 4);
        Assert.Equal(6000, events.OfType<DeathEvent>().Single(d => d.UnitId == 4).T);
    }

    [Theory]
    [InlineData(1, 200)]
    [InlineData(5, 320)]
    public void Revivify_works_once_and_before_the_fight_is_lost(int level, int hp)
    {
        var events = Fight(
            Hero(Equip("revivify", level)) with { StartHp = 50 },
            Enemy(Front(), Stats(hp: Huge, atk: 400, range: 1, intervalMs: 1000)));

        var revive = Assert.Single(Heals(events, "revivify"));
        Assert.Equal(hp, revive.Hp);
        Assert.Single(events.OfType<DeathEvent>(), d => d.UnitId == 1);
        Assert.True(events.OfType<DeathEvent>().Single(d => d.UnitId == 1).T > revive.T);
    }

    [Fact]
    public void Death_Ward_acts_before_Revivify()
    {
        var events = Fight(
            Hero(Equip("death-ward"), Equip("revivify")) with { StartHp = 50 },
            Enemy(Front(), Stats(hp: Huge, atk: 400, range: 1, intervalMs: 1000)));

        var hits = events.OfType<DamageEvent>().Where(d => d.TargetId == 1).ToList();
        var warded = hits.First(d => d.HpLeft == 1);
        Assert.True(warded.T < Heals(events, "revivify").Single().T);
    }

    [Theory]
    [InlineData(1, 20_000)]
    [InlineData(5, 19_000)]
    public void Death_Ward_comes_back_sooner(int level, int cooldown) =>
        Assert.Equal(cooldown, Def("death-ward").CooldownAt(level));

    [Theory]
    [InlineData(null, 1, 90)]
    [InlineData("sacred-armor", 1, 130)]
    [InlineData("sacred-armor", 5, 290)]
    public void Excess_healing_becomes_a_shield_up_to_the_cap(string? passive, int level, int shield)
    {
        var skills = passive is null
            ? new[] { Equip("heal") }
            : new[] { Equip("heal"), Equip(passive, level) };

        var events = Fight(Once(Overhealer(600, skills)), Dummy(Front()));

        var gained = events.OfType<ShieldGainEvent>().First(s => s.SourceId == "overheal");
        Assert.Equal(shield, gained.Amount);
    }

    [Theory]
    [InlineData(1, 24_000)]
    [InlineData(5, 23_000)]
    public void Mass_Heal_fills_HP_and_the_shield(int level, int cooldown)
    {
        Assert.Equal(cooldown, Def("mass-heal").CooldownAt(level));

        var events = Fight(Once(Overhealer(100, Equip("mass-heal", level))), Friend(5, startHp: 300), Dummy(Front()));

        Assert.Equal(new[] { 900, 700 }, Heals(events, "mass-heal").Select(h => h.Amount));
        Assert.Equal(
            new[] { 90, 90 },
            events.OfType<ShieldGainEvent>().Where(s => s.SourceId == "overheal").Select(s => s.Amount));
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(5, 1600)]
    public void Divine_Intervention_resets_the_others_but_not_itself(int level, int bonus)
    {
        var bolt = Equip("guiding-bolt");
        var slow = bolt with { Def = bolt.Def with { CooldownMs = 60_000 } };

        var events = Fight(Hero(Equip("divine-intervention", level), slow), Dummy(Front()));

        var casts = events.OfType<CastEvent>().Where(c => c.T < 30_000).ToList();
        Assert.Single(casts, c => c.SkillId == "divine-intervention");
        Assert.Equal(2, casts.Count(c => c.SkillId == "guiding-bolt"));
        Assert.Equal(bonus, Modifiers(events, "divine-intervention", "mAtkBp")[0].ValueBp);
    }

    [Fact]
    public void Holy_Aura_blinds_whoever_attacks()
    {
        var events = Fight(Hero(Equip("holy-aura")), Dummy(Front(), atk: 1, intervalMs: 500));

        Assert.Contains(events.OfType<StatusApplyEvent>(), s => s.Status == StatusId.Blind && s.TargetId == 2);
    }

    [Fact]
    public void Harm_lowers_max_HP_once()
    {
        var events = Fight(Hero(Equip("harm")), Dummy(Front(), hp: 100_000));

        Assert.Single(Modifiers(events, "harm", "maxHpBp"), m => m.ValueBp == -1000);
        Assert.True(events.OfType<DamageEvent>().Where(d => d.TargetId == 2).ElementAt(1).HpLeft <= 90_000);
    }

    private static EquippedSkill Awake(string id, int level, int choice = 0) =>
        new(Awakening.Apply(Def(id), level, choice, Game.Combat.Progression.AwakeLevels), level);

    private static UnitSpec[] TwoEnemies => new[] { Dummy(Front()), Dummy(At(3, 3).Offset(0)) };

    private static IReadOnlyList<BattleEvent> Against(UnitSpec hero) => Fight(TwoEnemies.Prepend(hero).ToArray());

    [Fact]
    public void Guiding_Bolt_awakes()
    {
        Assert.Contains(Awake("guiding-bolt", 6).Def.Traits, t => t is { Name: "guideHits", Value: 3 });

        var chain = Against(Once(Hero(Awake("guiding-bolt", 11, 0))));
        Assert.Equal(2, From(chain, "guiding-bolt").Count);

        var harder = Fight(Once(Hero(Awake("guiding-bolt", 11, 1))), Dummy(Front()));
        // 140% + 35% x 10, then half as much again.
        Assert.Equal(735, From(harder, "guiding-bolt")[0].Amount);

        var bolt = Awake("guiding-bolt", 16, 1);
        var twice = bolt with { Def = bolt.Def with { CooldownMs = 500 } };
        var events = Fight(Hero(twice) with { Stats = Hero(twice).Stats with { AttackRange = 0 } }, Dummy(Front()));
        var bolts = From(events, "guiding-bolt");
        Assert.Equal(bolts[0].Amount * 125 / 100, bolts[1].Amount, 1.0);
    }

    [Fact]
    public void Inflict_Wounds_awakes()
    {
        var drain = Fight(Once(Hero(Awake("inflict-wounds", 6))) with { StartHp = 100 }, Dummy(Front()));
        Assert.Equal(From(drain, "inflict-wounds")[0].Amount * 30 / 100, Heals(drain, "inflict-wounds")[0].Amount);

        var lasting = Fight(Once(Hero(Awake("inflict-wounds", 11, 0))), Dummy(Front()));
        Assert.Equal(7, From(lasting, "inflict-wounds").Count);

        var weaker = Fight(Once(Hero(Awake("inflict-wounds", 11, 1))), Dummy(Front()));
        Assert.Contains(Modifiers(weaker, "inflict-wounds", "damageDealtBp"), m => m.ValueBp == -2500);

        var hero = Hero(Awake("inflict-wounds", 16, 1));
        var dry = Fight(hero with { Stats = hero.Stats with { MaxMp = 0 } }, Dummy(Front()));
        var cast = dry.OfType<CastEvent>().First(c => c.SkillId == "inflict-wounds");
        Assert.Equal((0, 0), (cast.T, cast.Mp));
    }

    [Fact]
    public void Cure_Wounds_awakes()
    {
        Assert.Contains(Awake("cure-wounds", 6).Def.Traits, t => t is { Name: "cleanseTarget", Value: 1 });

        var lasting = Fight(Once(Hero(Awake("cure-wounds", 11, 0))) with { StartHp = 5 }, Dummy(Front()));
        Assert.Equal(7, Heals(lasting, "cure-wounds").Count);

        var hero = Once(Overhealer(600, Awake("cure-wounds", 11, 1)));
        var spare = Fight(hero, Dummy(Front()));
        // What the 420 heal cannot restore is shielded twice over.
        var restored = Heals(spare, "cure-wounds")[0].Amount;
        Assert.Equal((420 - restored) * 2, spare.OfType<ShieldGainEvent>().First(s => s.SourceId == "overheal").Amount);

        var smite = Fight(Once(Hero(Awake("cure-wounds", 16, 0))) with { StartHp = 5 }, Dummy(Front()));
        Assert.Equal(50, From(smite, "cure-wounds")[0].Amount);
    }

    [Fact]
    public void Bless_awakes()
    {
        var crit = Against(Hero(Awake("bless", 6)));
        Assert.Equal(500, Modifiers(crit, "bless", "critChanceBp")[0].ValueBp);

        Assert.Equal(2, Awake("bless", 11, 0).Def.Targeting!.Shape.Radius);

        var stronger = Against(Hero(Awake("bless", 11, 1)));
        // 10% + 1% x 10, then half as much again.
        Assert.Equal(3000, Modifiers(stronger, "bless", "accuracyBp")[0].ValueBp);

        // Already up at the start, even with no MP to cast it.
        var hero = Hero(Awake("bless", 16, 0));
        var opening = Fight(hero with { Stats = hero.Stats with { MaxMp = 0 } }, Dummy(Front()));
        Assert.Equal(0, Assert.Single(opening.OfType<CastEvent>(), c => c.SkillId == "bless" && c.T < 4000).T);
    }

    [Fact]
    public void Spirit_Guardians_move_with_the_Cleric()
    {
        var events = Fight(
            Once(Hero(Equip("spirit-guardians"))), Dummy(Front(), atk: 1),
            Enemy(At(3, 7), Stats(hp: Huge, atk: 1, range: 1)));

        var areas = events.OfType<AreaCreateEvent>().ToList();
        Assert.Single(areas.Select(a => a.AreaId).Distinct());
        Assert.Contains(From(events, "spirit-guardians"), d => d.TargetId == 3);
    }
}
