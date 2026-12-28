using System.Text.Json;
using IdleRpg.Core;
using static IdleRpg.Tests.BattleSetup;
using static IdleRpg.Tests.TierSetup;

namespace IdleRpg.Tests;

/// <summary>Every Fighter skill: its main effect, and its values at levels 1 and 5.</summary>
public class FighterSkillTests
{
    private static readonly UnitFactory Factory = new(
        Game.Skills, Game.ClassStats, Game.ClassTiers, Game.Combat, new BaseStatCalculator(Game.ClassStats));

    private static SkillDef Def(string id) => Game.Skills.Single(s => s.Id == id);

    // The skill alone on a hero whose attacks are 100, skipping tree rules.
    private static UnitSpec Hero(string id, int level = 1, int delayMs = 0, HexCell? at = null)
    {
        var bare = TierSetup.Hero(ClassId.Fighter, 1, at: at);
        var skill = new EquippedSkill(Def(id), level) { InitialCooldownMs = delayMs };
        return bare with { Skills = new[] { skill }, Gauges = Array.Empty<EquippedGauge>() };
    }

    private static UnitSpec Friend(HexCell cell, int hp = Huge) =>
        Player(cell, Stats(hp: hp, atk: 1, range: 1));

    private static List<DamageEvent> From(IReadOnlyList<BattleEvent> events, string source) =>
        events.OfType<DamageEvent>().Where(d => d.SourceId == source).ToList();

    private static int ModifierValue(IReadOnlyList<BattleEvent> events, string source, string stat) =>
        events.OfType<ModifierApplyEvent>().First(m => m.SourceId == source && m.Stat == stat).ValueBp;

    [Fact]
    public void The_Fighter_has_every_skill_of_the_source_table()
    {
        using var file = JsonDocument.Parse(File.ReadAllText(Path.Combine(TestPaths.Data, "skills-source.json")));
        var source = file.RootElement.EnumerateArray()
            .Where(r => r.GetProperty("class").GetString() == "Fighter")
            .Select(r => r.GetProperty("id").GetString()!)
            .Order();

        var converted = Game.Skills.Where(s => s.Category != SkillCategory.Mobility && !s.Forms.Any(f => f.Group == WeaponGroups.Melee) && s.Classes.Any(c => c.Class == ClassId.Fighter)).Select(s => s.Id);

        Assert.Equal(source, converted.Order());
    }

    [Theory]
    [InlineData("power-strike", 1, 150)]
    [InlineData("power-strike", 5, 222)]
    [InlineData("cleave", 1, 90)]
    [InlineData("cleave", 5, 138)]
    [InlineData("shield-bash", 1, 60)]
    [InlineData("shield-bash", 5, 92)]
    [InlineData("whirlwind", 1, 180)]
    [InlineData("whirlwind", 5, 260)]
    [InlineData("execute", 1, 300)]
    [InlineData("execute", 5, 420)]
    [InlineData("sunder-armor", 1, 250)]
    [InlineData("sunder-armor", 5, 350)]
    [InlineData("rampage", 1, 350)]
    [InlineData("rampage", 5, 490)]
    [InlineData("earthshaker", 1, 450)]
    [InlineData("earthshaker", 5, 630)]
    [InlineData("thousand-cuts", 1, 110)]
    [InlineData("thousand-cuts", 5, 154)]
    public void Damage_skills_hit_for_their_share_of_attack(string id, int level, int amount)
    {
        // Two boss dummies, so that area and finisher conditions are met.
        var first = Dummy(Front()) with { Tags = new[] { UnitTag.Boss } };

        // The line needs its second dummy straight ahead.
        var second = id == "earthshaker" ? Front(2) : At(3, 3).Neighbor(0);

        var events = Fight(Hero(id, level), first, Dummy(second));

        Assert.Equal(amount, From(events, id)[0].Amount);
    }

    [Theory]
    [InlineData("second-wind", 1, 150)]
    [InlineData("second-wind", 5, 190)]
    public void Second_Wind_heals(string id, int level, int amount)
    {
        var events = Fight(Hero(id, level) with { StartHp = 100 }, Dummy(Front()));

        Assert.Equal(amount, events.OfType<HealEvent>().First(h => h.SourceId == id).Amount);
    }

    [Theory]
    [InlineData("weapon-training", "pAtkBp", 1, 200)]
    [InlineData("weapon-training", "pAtkBp", 5, 1000)]
    [InlineData("heavy-armor", "damageTakenBp", 1, -200)]
    [InlineData("heavy-armor", "damageTakenBp", 5, -1000)]
    [InlineData("improved-critical", "critChanceBp", 1, 200)]
    [InlineData("improved-critical", "critChanceBp", 5, 1000)]
    [InlineData("interceptor", "statusResistBp", 1, 400)]
    [InlineData("interceptor", "statusResistBp", 5, 2000)]
    [InlineData("extra-attack", "freeAttackBp", 1, 1000)]
    [InlineData("extra-attack", "freeAttackBp", 5, 5000)]
    public void Passives_change_a_stat(string id, string stat, int level, int value)
    {
        var events = Fight(Hero(id, level), Dummy(Front()));

        Assert.Equal(value, ModifierValue(events, id, stat));
    }

    [Theory]
    [InlineData(1, 18_000)]
    [InlineData(5, 17_000)]
    public void Action_Surge_doubles_attack_and_cooldown_speed(int level, int cooldown)
    {
        Assert.Equal(cooldown, Def("action-surge").CooldownAt(level));
        var strike = new EquippedSkill(Def("power-strike"), 1);
        var hero = Hero("action-surge", level);
        hero = hero with { Skills = hero.Skills.Append(strike).ToList() };

        var events = Fight(hero, Dummy(Front()));

        // 4 s of cooldown, of which the 3 s of the surge count twice.
        var casts = events.OfType<CastEvent>().Where(c => c.SkillId == "power-strike").Select(c => c.T).ToList();
        Assert.InRange(casts[1] - casts[0], 1000, 2500);
        Assert.Equal(10_000, ModifierValue(events, "action-surge", "attackSpeedBp"));
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(5, -400)]
    public void Challenge_taunts_and_toughens(int level, int taken)
    {
        var events = Fight(Hero("challenge", level), Friend(At(2, 3)), Dummy(Front()), Dummy(Front(2)));

        var taunted = events.OfType<StatusApplyEvent>().Where(s => s.T == 0 && s.Status == StatusId.Taunt);
        Assert.Equal(2, taunted.Count());
        Assert.Equal(taken, ModifierValue(events, "challenge", "damageTakenBp"));
    }

    [Theory]
    [InlineData(1, 120)]
    [InlineData(5, 168)]
    public void Riposte_strikes_back_at_every_melee_miss(int level, int amount)
    {
        var attacker = Dummy(Front(), atk: 50, intervalMs: 100);

        var events = Fight(Hero("riposte", level), attacker);

        Assert.Equal(2000, ModifierValue(events, "riposte", "evasionBp"));
        var during = events.Where(e => e.T < 4000).ToList();
        var missed = during.OfType<MissEvent>().Count(m => m.UnitId == 2);
        var countered = From(during, "riposte").Count
            + during.OfType<MissEvent>().Count(m => m.SourceId == "riposte");
        Assert.InRange(missed, 1, 39);
        Assert.Equal(missed, countered);
        // Attacks still land: the enemy misses on its own, nothing forces it to.
        Assert.Contains(during.OfType<DamageEvent>(), d => d.UnitId == 2);
        Assert.Equal(amount, From(events, "riposte")[0].Amount);
    }

    [Fact]
    public void Riposte_ignores_a_miss_from_further_away()
    {
        var events = Fight(Hero("riposte"), Dummy(Front(2), atk: 50, intervalMs: 100));

        var first = events.OfType<MoveEvent>().FirstOrDefault()?.T ?? 4000;
        Assert.Contains(events.OfType<MissEvent>(), m => m.UnitId == 2 && m.T < first);
        Assert.Empty(From(events.Where(e => e.T < first).ToList(), "riposte"));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    public void Interceptor_stops_an_enemy_jumping_past(int level)
    {
        var jump = Stand(
            "leap", ClassId.Rogue, cooldownMs: 60_000,
            effects: new EffectDef[] { new DisplaceEffect(DisplaceMode.JumpBehind, 0), Damage() });
        var jumper = Enemy(At(3, 7), Stats(hp: Huge, atk: 100, range: 1)) with
        {
            Skills = new[] { new EquippedSkill(jump, 1) },
        };
        var victim = Friend(At(3, 1));
        var guard = Hero("interceptor", level, at: At(3, 3));

        var stopped = Fight(guard, victim, jumper);
        var free = Fight(TierSetup.Hero(ClassId.Fighter, 1, at: At(0, 3)), victim, jumper);

        var intercept = Assert.Single(stopped.OfType<InterceptEvent>(), i => i.T == 0);
        Assert.Equal((1, 3), (intercept.UnitId, intercept.TargetId));
        Assert.DoesNotContain(stopped.OfType<JumpEvent>(), j => j.T == 0);
        Assert.DoesNotContain(From(stopped, "leap"), d => d.T == 0);
        Assert.Contains(free.OfType<JumpEvent>(), j => j.T == 0);
        var landed = stopped.OfType<MoveEvent>().First(m => m.UnitId == 3).To;
        var guarding = stopped.OfType<MoveEvent>().First(m => m.UnitId == 1).To;
        Assert.True(landed.DistanceTo(guarding) <= 2);
    }

    [Theory]
    [InlineData(20, 600)]
    [InlineData(50, 300)]
    public void Execute_is_twice_as_strong_below_30_percent(int hpPercent, int amount)
    {
        var boss = Dummy(Front(), hp: 100_000) with { StartHp = hpPercent * 1000, Tags = new[] { UnitTag.Boss } };

        var hit = From(Fight(Hero("execute"), boss), "execute")[0];

        Assert.Equal(amount, hit.Amount);
    }

    [Theory]
    [InlineData(1, 100)]
    [InlineData(5, 100)]
    public void Extra_Attack_strengthens_Momentums_free_attack(int level, int tierValue)
    {
        var hero = TierSetup.Hero(ClassId.Fighter, 5);
        hero = hero with { Skills = new[] { new EquippedSkill(Def("extra-attack"), level) } };

        var free = From(Fight(hero, Dummy(Front())), "freeAttack")[0];

        Assert.Equal(tierValue * (10 + level) / 10, free.Amount);
    }

    [Fact]
    public void Sunder_Armor_lowers_armor_for_6_seconds()
    {
        var events = Fight(Hero("sunder-armor"), Dummy(Front()));

        var cut = events.OfType<ModifierApplyEvent>().First(m => m.Stat == "armorBp");
        Assert.Equal((-2500, 6000), (cut.ValueBp, cut.DurationMs));
    }

    [Theory]
    [InlineData(1, 2000)]
    [InlineData(5, 2400)]
    public void Battle_Cry_raises_the_attack_of_self_and_friends(int level, int value)
    {
        var events = Fight(Hero("battle-cry", level), Friend(At(2, 3)), Dummy(Front()));

        var raised = events.OfType<ModifierApplyEvent>().Where(m => m.T == 0 && m.Stat == "pAtkBp").ToList();
        Assert.Equal(new[] { 1, 2 }, raised.Select(m => m.TargetId));
        Assert.All(raised, m => Assert.Equal((value, 8000), (m.ValueBp, m.DurationMs)));
    }

    [Fact]
    public void Rampage_dashes_on_and_is_ready_again_after_a_kill_but_stops()
    {
        var victims = new[] { At(3, 4), At(3, 6), At(1, 7) }.Select(c => Dummy(c, hp: 100)).ToArray();
        var hero = Hero("rampage") with { StartMp = 100 };
        hero = hero with { Stats = hero.Stats with { MaxMp = 100, MpRegenBpPerSec = 0 } };

        var events = Fight(victims.Prepend(hero).ToArray());

        var casts = events.OfType<CastEvent>().Where(c => c.SkillId == "rampage").ToList();
        Assert.Equal(3, casts.Count);
        Assert.True(casts[^1].T < 12_000);
        Assert.Equal(3, events.OfType<DeathEvent>().Count());
    }

    [Theory]
    [InlineData(1, 2000)]
    [InlineData(5, 2800)]
    public void Bulwark_blocks_half_and_reflects(int level, int reflect)
    {
        var attacker = Dummy(Front(), atk: 200, intervalMs: 1000);

        var events = Fight(Hero("bulwark", level), Friend(At(2, 3)), attacker);

        var guarded = events.OfType<ModifierApplyEvent>().Where(m => m.T == 0 && m.Stat == "damageTakenBp").ToList();
        Assert.Equal(new[] { 1, 2 }, guarded.Select(m => m.TargetId));
        Assert.All(guarded, m => Assert.Equal(-5000, m.ValueBp));
        var hit = events.OfType<DamageEvent>().First(d => d.UnitId == 3);
        var back = From(events, "reflect")[0];
        Assert.Equal((3, hit.Amount * reflect / 10_000), (back.TargetId, back.Amount));
    }

    [Fact]
    public void Earthshaker_knocks_down_a_line()
    {
        var events = Fight(Hero("earthshaker"), Dummy(Front()), Dummy(Front(4)));

        var down = events.OfType<StatusApplyEvent>().Where(s => s.T == 0 && s.Status == StatusId.Knockdown).ToList();
        Assert.Equal(2, down.Count);
        Assert.All(down, s => Assert.Equal(1500, s.DurationMs));
    }

    [Theory]
    [InlineData(1, 5)]
    [InlineData(5, 25)]
    public void Survivor_regenerates_below_half(int level, int amount)
    {
        var events = Fight(Hero("survivor", level) with { StartHp = 100 }, Dummy(Front()));

        var heals = events.OfType<HealEvent>().Where(h => h.SourceId == "survivor").ToList();
        Assert.Equal((1000, amount), (heals[0].T, heals[0].Amount));
        Assert.All(heals, h => Assert.True(h.Hp - h.Amount < 500));
    }

    [Fact]
    public void Thousand_Cuts_counts_Momentum_on_every_hit()
    {
        var hero = TierSetup.Hero(ClassId.Fighter, 1);
        hero = hero with { Skills = new[] { new EquippedSkill(Def("thousand-cuts"), 1) } };

        var events = Fight(hero, Dummy(Front()));

        Assert.Equal(8, From(events, "thousand-cuts").Count(d => d.T == 0));
        Assert.Equal(2, events.OfType<GaugeUseEvent>().Count(g => g.T == 0));
    }

    [Theory]
    [InlineData(1, 24_000)]
    [InlineData(5, 23_000)]
    public void Last_Stand_keeps_hp_at_1(int level, int cooldown)
    {
        Assert.Equal(cooldown, Def("last-stand").CooldownAt(level));
        var killer = Dummy(Front(), atk: 100_000, intervalMs: 1000);

        var events = Fight(Hero("last-stand", level), killer);

        var hits = events.OfType<DamageEvent>().Where(d => d.UnitId == 2 && d.T < 4000).ToList();
        Assert.True(hits.Count >= 2);
        Assert.All(hits, d => Assert.Equal(1, d.HpLeft));
        Assert.True(events.OfType<DeathEvent>().First(d => d.UnitId == 1).T >= 4000);
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(5, 1600)]
    public void Master_of_War_fills_Momentum_in_two_hits(int level, int attack)
    {
        var hero = TierSetup.Hero(ClassId.Fighter, 1);
        hero = hero with { Skills = new[] { new EquippedSkill(Def("master-of-war"), level) } };

        var events = Fight(hero, Dummy(Front()));

        Assert.Equal(attack, ModifierValue(events, "master-of-war", "pAtkBp"));
        var during = events.OfType<GaugeChangeEvent>().Where(g => g.T is > 0 and < 8000).ToList();
        Assert.NotEmpty(during);
        Assert.All(during, g => Assert.Equal(2, g.Max));
    }
}
