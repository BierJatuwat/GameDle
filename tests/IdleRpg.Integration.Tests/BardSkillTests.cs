using System.Text.Json;
using IdleRpg.Core;
using IdleRpg.Data;
using static IdleRpg.Tests.BattleSetup;
using static IdleRpg.Tests.TierSetup;

namespace IdleRpg.Tests;

/// <summary>Every Bard skill at levels 1 and 5, and Magical Secrets.</summary>
public class BardSkillTests
{
    private static SkillDef Def(string id) => Game.Skills.Single(s => s.Id == id);

    private static EquippedSkill Equip(string id, int level = 1, int delayMs = 0) =>
        new(Def(id), level) { InitialCooldownMs = delayMs };

    private static EquippedSkill Awake(string id, int level, int choice = 0) =>
        new(Awakening.Apply(Def(id), level, choice, Game.Combat.Progression.AwakeLevels), level);

    // Without Inspiration or songs, so that numbers are the skill's alone.
    private static UnitSpec Hero(params EquippedSkill[] skills)
    {
        var bare = TierSetup.Hero(ClassId.Bard, 1);
        return bare with
        {
            Skills = skills,
            Gauges = Array.Empty<EquippedGauge>(),
            Stats = bare.Stats with { StatusPowerBp = 10_000 },
        };
    }

    // With Inspiration but no song, or (below) with songs but no Inspiration.
    private static UnitSpec Performer(params EquippedSkill[] skills) => With("songs", false, skills);

    private static UnitSpec Singer(params EquippedSkill[] skills) => With("songs", true, skills);

    private static UnitSpec With(string passive, bool only, EquippedSkill[] skills)
    {
        var full = TierSetup.Hero(ClassId.Bard, 1);
        var gauges = full.Gauges
            .Select(g => g with { Passives = g.Passives.Where(p => (p.Id == passive) == only).ToList() })
            .ToArray();
        return full with { Skills = skills, Gauges = gauges };
    }

    private static UnitSpec Once(UnitSpec hero) =>
        hero with { Skills = hero.Skills.Select(s => s with { Def = s.Def with { CooldownMs = 600_000 } }).ToArray() };

    private static List<DamageEvent> From(IReadOnlyList<BattleEvent> events, string source) =>
        events.OfType<DamageEvent>().Where(d => d.SourceId == source).ToList();

    private static List<HealEvent> Heals(IReadOnlyList<BattleEvent> events, string source) =>
        events.OfType<HealEvent>().Where(h => h.SourceId == source).ToList();

    private static List<ModifierApplyEvent> Modifiers(IReadOnlyList<BattleEvent> events, string source, string stat) =>
        events.OfType<ModifierApplyEvent>().Where(m => m.SourceId == source && m.Stat == stat).ToList();

    private static List<StatusApplyEvent> Applied(IReadOnlyList<BattleEvent> events, string source) =>
        events.OfType<StatusApplyEvent>().Where(s => s.SourceId == source).ToList();

    [Fact]
    public void The_Bard_has_every_skill_of_the_source_table()
    {
        using var file = JsonDocument.Parse(File.ReadAllText(Path.Combine(TestPaths.Data, "skills-source.json")));
        var source = file.RootElement.EnumerateArray()
            .Where(r => r.GetProperty("class").GetString() == "Bard")
            .Select(r => r.GetProperty("id").GetString()!)
            .Order();

        var converted = Game.Skills.Where(s => s.Category != SkillCategory.Mobility && s.Classes.Any(c => c.Class == ClassId.Bard)).Select(s => s.Id);

        Assert.Equal(source, converted.Order());
    }

    [Theory]
    [InlineData("blade-flourish", 1, 115)]
    [InlineData("blade-flourish", 5, 171)]
    [InlineData("thunderwave", 1, 90)]
    [InlineData("thunderwave", 5, 202)]
    [InlineData("shatter", 1, 135)]
    [InlineData("shatter", 5, 215)]
    [InlineData("blade-dance", 1, 135)]
    [InlineData("blade-dance", 5, 199)]
    [InlineData("phantasmal-killer", 1, 220)]
    [InlineData("phantasmal-killer", 5, 320)]
    [InlineData("prismatic-spray", 1, 350)]
    [InlineData("prismatic-spray", 5, 502)]
    [InlineData("grand-finale", 1, 200)]
    [InlineData("grand-finale", 5, 300)]
    [InlineData("animate-objects", 1, 22)]
    [InlineData("animate-objects", 5, 32)]
    public void Damage_skills_hit_for_their_share_of_attack(string id, int level, int amount)
    {
        // Grand Finale needs a charge to cast; here it is given none to add to the blow.
        var hero = id == "grand-finale" ? Performer(Equip(id, level)) : Hero(Equip(id, level));
        var events = Fight(hero, Dummy(Front()));

        var expected = id == "grand-finale" ? amount + 80 : amount;
        Assert.Equal(expected, From(events, id)[0].Amount);
    }

    [Theory]
    [InlineData("cure-wounds", 1, 120)]
    [InlineData("cure-wounds", 5, 240)]
    [InlineData("regenerate", 1, 50)]
    [InlineData("regenerate", 5, 70)]
    public void Healing_skills_restore_their_share_of_attack(string id, int level, int amount)
    {
        var events = Fight(Once(Hero(Equip(id, level))) with { StartHp = 100 }, Dummy(Front()));

        Assert.Equal(amount, Heals(events, id)[0].Amount);
    }

    [Theory]
    [InlineData("sleep", StatusId.Sleep, 3000)]
    [InlineData("hold-person", StatusId.Hold, 2000)]
    [InlineData("hypnotic-pattern", StatusId.Daze, 2000)]
    [InlineData("hold-monster", StatusId.Hold, 2000)]
    [InlineData("irresistible-dance", StatusId.Dance, 3000)]
    [InlineData("power-word-stun", StatusId.Stun, 2500)]
    public void Control_skills_apply_their_status(string id, StatusId status, int duration)
    {
        var dummy = Dummy(Front()) with { Tags = new[] { UnitTag.Humanoid } };

        var events = Fight(Once(Hero(Equip(id))), dummy);

        Assert.Equal(duration, Applied(events, id).First(s => s.Status == status).DurationMs);
    }

    [Theory]
    [InlineData("irresistible-dance", 1, 7000)]
    [InlineData("irresistible-dance", 5, 7800)]
    public void Irresistible_Dance_grows_more_likely_to_stick(string id, int level, int chance) =>
        Assert.Equal(chance, Def(id).Effects.OfType<StatusEffect>().Single().ChanceBp.At(level));

    [Theory]
    [InlineData("faerie-fire", "hitTakenBp", 1, 2000)]
    [InlineData("faerie-fire", "hitTakenBp", 5, 2400)]
    [InlineData("bestow-curse", "damageTakenBp", 1, 1500)]
    [InlineData("bestow-curse", "damageTakenBp", 5, 1900)]
    [InlineData("heroism", "statusResistBp", 1, 1500)]
    [InlineData("heroism", "statusResistBp", 5, 1500)]
    [InlineData("shatter", "armorBp", 1, -1000)]
    [InlineData("shatter", "armorBp", 5, -1000)]
    [InlineData("greater-invisibility", "evasionBp", 1, 2000)]
    [InlineData("greater-invisibility", "evasionBp", 5, 2400)]
    [InlineData("foresight", "accuracyBp", 1, 2000)]
    [InlineData("foresight", "accuracyBp", 5, 2400)]
    [InlineData("glibness", "pAtkBp", 1, 0)]
    [InlineData("glibness", "pAtkBp", 5, 400)]
    [InlineData("words-of-creation", "echoBp", 1, 5000)]
    [InlineData("words-of-creation", "echoBp", 5, 5800)]
    [InlineData("bardic-inspiration", "inspireBonusBp", 1, 200)]
    [InlineData("bardic-inspiration", "inspireBonusBp", 5, 1000)]
    [InlineData("jack-of-all-trades", "crossAtkBp", 1, 600)]
    [InlineData("jack-of-all-trades", "crossAtkBp", 5, 3000)]
    [InlineData("encore", "encoreBp", 1, 400)]
    [InlineData("encore", "encoreBp", 5, 2000)]
    public void Skills_that_change_a_stat(string id, string stat, int level, int value)
    {
        var events = Fight(Hero(Equip(id, level)), Dummy(Front()));

        Assert.Equal(value, Modifiers(events, id, stat)[0].ValueBp);
    }

    [Theory]
    [InlineData(1, 90)]
    [InlineData(5, 138)]
    public void Heroism_shields(int level, int amount)
    {
        var events = Fight(Once(Hero(Equip("heroism", level))), Dummy(Front()));

        Assert.Equal(amount, events.OfType<ShieldGainEvent>().First().Amount);
    }

    [Theory]
    [InlineData(1, 100_000)]
    [InlineData(5, 140_000)]
    public void Power_Word_Kill_slays_the_weak_and_hits_a_boss_hard(int level, int bossBp)
    {
        var weak = Dummy(Front(), hp: 1000) with { StartHp = 140 };
        var boss = Dummy(Front()) with { Tags = new[] { UnitTag.Boss } };

        var slain = Fight(Once(Hero(Equip("power-word-kill", level))), weak);
        var struck = Fight(Once(Hero(Equip("power-word-kill", level))), boss);

        Assert.Equal((140, 0), (From(slain, "power-word-kill")[0].Amount, From(slain, "power-word-kill")[0].HpLeft));
        Assert.Equal(bossBp / 100, From(struck, "power-word-kill")[0].Amount);
    }

    [Theory]
    [InlineData(1, 5000)]
    [InlineData(5, 5400)]
    public void Power_Word_Stun_cannot_fail_below_its_threshold(int level, int threshold)
    {
        var hero = Once(Hero(Equip("power-word-stun", level)));
        hero = hero with { Stats = hero.Stats with { StatusPowerBp = 0 } };
        var hurt = Dummy(Front(), hp: 10_000) with { StartHp = threshold - 1 };

        for (ulong seed = 1; seed <= 30; seed++)
        {
            var events = BattleEngine.Run(Input(new[] { hero, hurt }, seed) with { Config = Exact }).Events;
            Assert.Single(Applied(events, "power-word-stun"));
        }
    }

    [Fact]
    public void Prismatic_Spray_adds_one_status_at_random()
    {
        var seen = new HashSet<StatusId>();
        for (ulong seed = 1; seed <= 40; seed++)
        {
            var events = BattleEngine.Run(
                Input(new[] { Once(Hero(Equip("prismatic-spray"))), Dummy(Front()) }, seed) with { Config = Exact })
                .Events;
            seen.Add(Assert.Single(Applied(events, "prismatic-spray")).Status);
        }

        Assert.Equal(new[] { StatusId.Stun, StatusId.Blind, StatusId.Slow }.Order(), seen.Order());
    }

    [Theory]
    [InlineData(1, 15)]
    [InlineData(2, 30)]
    public void Blade_Dance_shields_for_each_target(int enemies, int shield)
    {
        var dummies = new[] { Dummy(Front()), Dummy(At(3, 3).Offset(0)) }.Take(enemies);

        var events = Fight(dummies.Prepend(Once(Hero(Equip("blade-dance")))).ToArray());

        Assert.Equal(shield, events.OfType<ShieldGainEvent>().Last(s => s.T == 0).ShieldTotal);
    }

    [Theory]
    [InlineData(1, 720)]
    [InlineData(5, 1040)]
    public void Animate_Objects_deals_its_total_with_four_objects(int level, int total)
    {
        var events = Fight(Once(Hero(Equip("animate-objects", level))), Dummy(Front()));

        Assert.Equal(4, events.OfType<SpawnEvent>().Count(s => s.UnitId > 2));
        // Those that must walk in lose their first strikes.
        Assert.InRange(From(events, "animate-objects").Sum(d => d.Amount), total / 2, total);
    }

    [Fact]
    public void Grand_Finale_spends_every_charge()
    {
        var events = Fight(
            Performer(Equip("grand-finale", delayMs: 100)) with { StartCell = At(3, 3) }, Dummy(Front()));

        var blow = From(events, "grand-finale")[0];
        var held = events.OfType<GaugeChangeEvent>().Last(g => g.GaugeId == "charges" && g.T <= blow.T);
        Assert.Equal(0, held.Value);
        // One charge: 200% and 80% more, none of it boosted by Inspire.
        Assert.Equal(280, blow.Amount);
    }

    [Fact]
    public void Glibness_sings_all_three_songs()
    {
        // Charm raises status chance, healing raises healing and battle raises damage, all at once.
        var hero = Singer(Equip("glibness"), Equip("thunderwave", delayMs: 500), Equip("cure-wounds", delayMs: 600))
            with { StartHp = 600 };

        var events = Fight(hero, Dummy(Front()));

        Assert.Equal(103, From(events, "thunderwave")[0].Amount);
        Assert.True(Heals(events, "cure-wounds")[0].Amount > 120);
    }

    [Fact]
    public void Encore_skips_cooldowns_without_going_below_zero()
    {
        var bolt = Equip("blade-flourish");
        var events = Fight(
            Hero(bolt, Equip("encore", 5)), Dummy(Front()));

        var times = events.OfType<CastEvent>().Where(c => c.SkillId == "blade-flourish").Select(c => c.T).ToList();
        var gaps = times.Zip(times.Skip(1)).Select(p => p.Second - p.First).ToList();
        Assert.Contains(gaps, g => g < 4000);
        Assert.Contains(gaps, g => g >= 4000);
        Assert.All(gaps, g => Assert.True(g >= Game.Combat.ActionLockMs));
    }

    [Fact]
    public void Words_of_Creation_repeats_the_previous_skill_at_half()
    {
        var hero = Hero(
            Equip("shatter"), Equip("words-of-creation", delayMs: 100), Equip("faerie-fire", delayMs: 800));

        var events = Fight(Once(hero), Dummy(Front()));

        var words = events.OfType<CastEvent>().First(c => c.SkillId == "words-of-creation").T;
        var next = events.OfType<CastEvent>().First(c => c.SkillId == "faerie-fire").T;
        Assert.DoesNotContain(From(events, "shatter"), d => d.T == words);
        var echo = Assert.Single(From(events, "shatter"), d => d.T == next);
        // Half of the 135 that Shatter does.
        Assert.InRange(echo.Amount, 67, 68);
    }

    [Theory]
    [InlineData(4, false)]
    [InlineData(5, true)]
    public void A_Bard_takes_Fireball_from_level_5(int bardLevel, bool allowed)
    {
        var build = Secrets(bardLevel, "fireball");

        var errors = new BuildValidator(Game.Skills, Game.ClassTiers, Game.Combat).Validate(build);

        Assert.Equal(allowed, errors.Count == 0);
        if (!allowed)
        {
            Assert.Contains(errors, e => e.Code == BuildErrorCodes.SecretNotAllowed);
        }
    }

    [Theory]
    [InlineData(2, 1, false)]
    [InlineData(3, 1, true)]
    [InlineData(5, 2, false)]
    [InlineData(6, 2, true)]
    public void Secret_slots_open_at_levels_3_and_6(int bardLevel, int picks, bool allowed)
    {
        var build = Secrets(bardLevel, new[] { "magic-missile", "bless" }.Take(picks).ToArray());

        var errors = new BuildValidator(Game.Skills, Game.ClassTiers, Game.Combat).Validate(build);

        Assert.Equal(allowed, errors.Count == 0);
    }

    [Fact]
    public void A_secret_is_paid_with_Bard_points_up_to_10_and_needs_no_tree()
    {
        var progression = new Progression(Game.Skills, Game.Combat.Progression, Game.ClassTiers);
        var build = Secrets(7, "fireball");
        // The tiers below the secret's are paid for, so that it can be learned (task 52).
        var tier = progression.SkillTier(Def("fireball"), ClassId.Bard);
        build = build with
        {
            SpentPoints = Game.Skills
                .Where(s => s.Classes.Any(c => c.Class == ClassId.Bard && c.UnlockLevel == 1))
                .Take(progression.PointsNeededBelow(tier) / 10)
                .Select(s => new SpentPoint(s.Id, ClassId.Bard, 10))
                .ToList(),
        };

        Assert.Equal(10, progression.Cap(build, Def("fireball")));
        Assert.Contains(new Learnable("fireball", ClassId.Bard), progression.LearnableNow(build));
        var over = build with { SpentPoints = new[] { new SpentPoint("fireball", ClassId.Bard, 11) } };
        var errors = new BuildValidator(Game.Skills, Game.ClassTiers, Game.Combat).Validate(over);
        Assert.Contains(errors, e => e.Code == BuildErrorCodes.AboveCap);
        Assert.Equal(new[] { "fireball" }, BuildJson.Read(BuildJson.Write(build)).MagicalSecrets);
    }

    [Fact]
    public void A_Bard_build_casts_shared_skills_with_the_higher_attack()
    {
        var build = Secrets(1) with
        {
            SpentPoints = new[] { new SpentPoint("cure-wounds", ClassId.Bard, 1) },
            Loadout = new[] { new LoadoutEntry("cure-wounds") },
        };

        var spec = new UnitFactory(
            Game.Skills, Game.ClassStats, Game.ClassTiers, Game.Combat, new BaseStatCalculator(Game.ClassStats))
            .Create(build, At(3, 3));

        Assert.Equal(AtkType.Max, spec.Skills[0].Def.Effects.OfType<HealEffect>().Single().Atk);
    }

    private static CharacterBuild Secrets(int bardLevel, params string[] secrets) =>
        new("b", Enumerable.Repeat(ClassId.Bard, bardLevel).ToArray(), Array.Empty<SkillLevel>(),
            Array.Empty<LoadoutEntry>())
        {
            SpentPoints = Array.Empty<SpentPoint>(),
            MagicalSecrets = secrets,
        };

    // ---- Awakes ----

    [Fact]
    public void Blade_Flourish_awakes()
    {
        var drain = Fight(Once(Hero(Awake("blade-flourish", 6))) with { StartHp = 100 }, Dummy(Front()));
        Assert.Equal(From(drain, "blade-flourish")[0].Amount * 20 / 100, Heals(drain, "blade-flourish")[0].Amount);

        var wide = Fight(
            Once(Hero(Awake("blade-flourish", 11, 0))), Dummy(Front()), Dummy(At(3, 3).Offset(0)));
        Assert.Equal(2, From(wide, "blade-flourish").Count);

        var dash = Fight(Once(Hero(Awake("blade-flourish", 11, 1))), Dummy(Front(3)));
        Assert.Contains(dash.OfType<CastEvent>(), c => c.SkillId == "blade-flourish" && c.T == 0);
        Assert.Contains(dash.OfType<JumpEvent>(), j => j.UnitId == 1 && j.T == 0);

        var hero = Hero(Awake("blade-flourish", 16, 0));
        var dodger = Fight(
            hero with { Stats = hero.Stats with { EvasionBp = 9000 } }, Dummy(Front(), atk: 1, intervalMs: 700));
        var times = dodger.OfType<CastEvent>().Select(c => c.T).ToList();
        Assert.Contains(times.Zip(times.Skip(1)), p => p.Second - p.First < 4000);
    }

    [Fact]
    public void Thunderwave_awakes()
    {
        var slow = Fight(Once(Hero(Awake("thunderwave", 6))), Dummy(Front()));
        Assert.Equal(2000, Applied(slow, "thunderwave").Single(s => s.Status == StatusId.Slow).DurationMs);

        var far = Fight(Once(Hero(Awake("thunderwave", 11, 0))), Dummy(Front()));
        Assert.Equal(2, far.OfType<MoveEvent>().Count(m => m.UnitId == 2 && m.T == 0));

        var pull = Fight(Once(Hero(Awake("thunderwave", 11, 1))), Dummy(Front(2)));
        var moved = pull.OfType<MoveEvent>().First(m => m.UnitId == 2);
        Assert.True(moved.To.DistanceTo(At(3, 3)) < moved.From.DistanceTo(At(3, 3)));

        Assert.Contains(Awake("thunderwave", 16).Def.Traits, t => t.Name == "freeCastOnCharge");
    }

    [Fact]
    public void Faerie_Fire_awakes()
    {
        var lit = Fight(Once(Hero(Awake("faerie-fire", 6))), Dummy(Front()));
        Assert.Equal(6000, Applied(lit, "faerie-fire").Single(s => s.Status == StatusId.Exposed).DurationMs);

        var crit = Fight(Once(Hero(Awake("faerie-fire", 11, 0))), Dummy(Front()));
        Assert.Equal(1000, Modifiers(crit, "faerie-fire", "critTakenBp")[0].ValueBp);

        Assert.Equal(2, Awake("faerie-fire", 11, 1).Def.Targeting!.Shape.Radius);

        var glow = Fight(Performer(Awake("faerie-fire", 16, 0)), Dummy(Front()));
        var notes = glow.OfType<GaugeChangeEvent>().Where(g => g.GaugeId != "charges" && g.T < 4000).ToList();
        Assert.Equal(2, notes.Count);
    }

    [Fact]
    public void Heroism_awakes()
    {
        var damage = Fight(Once(Hero(Awake("heroism", 6))), Dummy(Front()));
        Assert.Equal(800, Modifiers(damage, "heroism", "damageDealtBp")[0].ValueBp);

        var friend = TierSetup.Hero(ClassId.Fighter, 1) with
        {
            Gauges = Array.Empty<EquippedGauge>(), StartCell = At(4, 3),
        };
        var two = Fight(Once(Hero(Awake("heroism", 11, 0))), friend, Dummy(Front()));
        Assert.Equal(2, two.OfType<ShieldGainEvent>().Count(s => s.SourceId == "heroism"));

        var thick = Fight(Once(Hero(Awake("heroism", 11, 1))), Dummy(Front()));
        // 90% + 12% x 10, then 60% more.
        Assert.Equal(336, thick.OfType<ShieldGainEvent>().First().Amount);

        var fading = Fight(Once(Hero(Awake("heroism", 16, 0))) with { StartHp = 100 }, Dummy(Front()));
        Assert.Equal(6000, Heals(fading, "heroism")[0].T);
    }
}
