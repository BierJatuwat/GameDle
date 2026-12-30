using System.Text.Json;
using IdleRpg.Core;
using static IdleRpg.Tests.BattleSetup;
using static IdleRpg.Tests.TierSetup;

namespace IdleRpg.Tests;

/// <summary>Every Sorcerer skill at levels 1 and 5.</summary>
public class SorcererSkillTests
{
    private static SkillDef Def(string id) => Game.Skills.Single(s => s.Id == id);

    private static EquippedSkill Equip(string id, int level = 1, int delayMs = 0) =>
        new(Def(id), level) { InitialCooldownMs = delayMs };

    // A tier I Sorcerer without Metamagic, so that damage is the spell's alone.
    private static UnitSpec Hero(params EquippedSkill[] skills)
    {
        var bare = TierSetup.Hero(ClassId.Sorcerer, 1);
        return bare with
        {
            Skills = skills,
            Gauges = Array.Empty<EquippedGauge>(),
            Stats = bare.Stats with { StatusPowerBp = 10_000 },
        };
    }

    private static UnitSpec Once(UnitSpec hero) =>
        hero with { Skills = hero.Skills.Select(s => s with { Def = s.Def with { CooldownMs = 600_000 } }).ToArray() };

    private static UnitSpec Person(HexCell cell, int hp = Huge, int intervalMs = 1_000_000) =>
        Dummy(cell, hp, intervalMs: intervalMs) with { Tags = new[] { UnitTag.Humanoid } };

    private static UnitSpec Boss(HexCell cell, int intervalMs = 1_000_000) =>
        Dummy(cell, intervalMs: intervalMs) with { Tags = new[] { UnitTag.Boss } };

    private static List<DamageEvent> From(IReadOnlyList<BattleEvent> events, string source) =>
        events.OfType<DamageEvent>().Where(d => d.SourceId == source).ToList();

    private static List<StatusApplyEvent> Applied(IReadOnlyList<BattleEvent> events, StatusId status) =>
        events.OfType<StatusApplyEvent>().Where(s => s.Status == status).ToList();

    private static int ModifierValue(IReadOnlyList<BattleEvent> events, string source, string stat) =>
        events.OfType<ModifierApplyEvent>().First(m => m.SourceId == source && m.Stat == stat).ValueBp;

    [Fact]
    public void The_Sorcerer_has_every_skill_of_the_source_table()
    {
        using var file = JsonDocument.Parse(File.ReadAllText(Path.Combine(TestPaths.Data, "skills-source.json")));
        var source = file.RootElement.EnumerateArray()
            .Where(r => r.GetProperty("class").GetString() == "Sorcerer")
            .Select(r => r.GetProperty("id").GetString()!)
            .Order();

        var converted = Game.Skills.Where(s => s.Category != SkillCategory.Mobility && s.Classes.Any(c => c.Class == ClassId.Sorcerer)).Select(s => s.Id);

        Assert.Equal(source, converted.Order());
    }

    [Theory]
    [InlineData("burning-hands", 1, 105)]
    [InlineData("burning-hands", 5, 245)]
    [InlineData("magic-missile", 1, 45)]
    [InlineData("magic-missile", 5, 45)]
    [InlineData("scorching-ray", 1, 70)]
    [InlineData("scorching-ray", 5, 98)]
    [InlineData("fireball", 1, 280)]
    [InlineData("fireball", 5, 420)]
    [InlineData("cone-of-cold", 1, 360)]
    [InlineData("cone-of-cold", 5, 520)]
    [InlineData("chain-lightning", 1, 450)]
    [InlineData("chain-lightning", 5, 630)]
    [InlineData("disintegrate", 1, 750)]
    [InlineData("disintegrate", 5, 1050)]
    [InlineData("finger-of-death", 1, 615)]
    [InlineData("finger-of-death", 5, 855)]
    [InlineData("sunburst", 1, 420)]
    [InlineData("sunburst", 5, 588)]
    [InlineData("meteor-swarm", 1, 1400)]
    [InlineData("meteor-swarm", 5, 1960)]
    [InlineData("incendiary-cloud", 1, 110)]
    [InlineData("incendiary-cloud", 5, 154)]
    [InlineData("wall-of-fire", 1, 55)]
    [InlineData("wall-of-fire", 5, 79)]
    public void Damage_spells_hit_for_their_share_of_attack(string id, int level, int amount)
    {
        // A wall needs both dummies in one row; the other areas take the cell beside the hero too.
        var second = id == "wall-of-fire" ? Front().Offset(0) : At(3, 3).Offset(0);

        var events = Fight(Hero(Equip(id, level)), Dummy(Front()), Dummy(second));

        Assert.Equal(amount, From(events, id)[0].Amount);
    }

    [Theory]
    [InlineData(1, 3)]
    [InlineData(5, 7)]
    public void Magic_Missile_gains_a_bolt_a_level(int level, int bolts)
    {
        var events = Fight(Once(Hero(Equip("magic-missile", level))), Dummy(Front()));

        Assert.Equal(bolts, From(events, "magic-missile").Count);
    }

    [Theory]
    [InlineData("sleep", 7000, 7800)]
    [InlineData("hold-person", 7000, 7800)]
    [InlineData("hold-monster", 7000, 7800)]
    [InlineData("hypnotic-pattern", 7000, 7800)]
    public void Control_spells_grow_more_likely_to_stick(string id, int first, int fifth)
    {
        var chance = Def(id).Effects.OfType<StatusEffect>().Single().ChanceBp;

        Assert.Equal((first, fifth), (chance.At(1), chance.At(5)));
    }

    [Theory]
    [InlineData("sleep", StatusId.Sleep, 3000)]
    [InlineData("hold-person", StatusId.Hold, 2000)]
    [InlineData("hold-monster", StatusId.Hold, 2000)]
    [InlineData("hypnotic-pattern", StatusId.Daze, 2000)]
    public void Control_spells_apply_their_status(string id, StatusId status, int duration)
    {
        var events = Fight(Once(Hero(Equip(id))), Person(Front()));

        Assert.Equal(duration, Applied(events, status)[0].DurationMs);
    }

    [Fact]
    public void Hold_Person_needs_a_humanoid_and_Hold_Monster_takes_a_boss()
    {
        var person = Fight(Once(Hero(Equip("hold-person"))), Boss(Front()));
        var monster = Fight(Once(Hero(Equip("hold-monster"))), Boss(Front()));

        Assert.Empty(Applied(person, StatusId.Hold));
        Assert.Single(Applied(monster, StatusId.Hold));
    }

    [Theory]
    [InlineData("shield", 1, 80)]
    [InlineData("shield", 5, 120)]
    public void Shield_absorbs(string id, int level, int amount)
    {
        var events = Fight(Once(Hero(Equip(id, level))), Dummy(Front()));

        Assert.Equal(amount, events.OfType<ShieldGainEvent>().First().Amount);
    }

    [Theory]
    [InlineData("greater-invisibility", "evasionBp", 1, 2000)]
    [InlineData("greater-invisibility", "evasionBp", 5, 2400)]
    [InlineData("greater-invisibility", "accuracyBp", 1, 2000)]
    [InlineData("greater-invisibility", "accuracyBp", 5, 2400)]
    [InlineData("arcane-apotheosis", "mAtkBp", 1, 0)]
    [InlineData("arcane-apotheosis", "mAtkBp", 5, 1600)]
    public void Skills_that_change_a_stat(string id, string stat, int level, int value)
    {
        var events = Fight(Hero(Equip(id, level)), Dummy(Front()));

        Assert.Equal(value, ModifierValue(events, id, stat));
    }

    [Theory]
    [InlineData(1, 300)]
    [InlineData(5, 1500)]
    public void Elemental_Affinity_raises_the_chosen_element(int level, int value)
    {
        var hero = Hero(new EquippedSkill(Def("elemental-affinity"), level) { Element = SkillTag.Fire });

        var events = Fight(hero, Dummy(Front()));

        Assert.Equal(value, events.OfType<ModifierApplyEvent>().First(m => m.SourceId == "elemental-affinity").ValueBp);
    }

    [Theory]
    [InlineData("cone-of-cold", StatusId.Slow, 4000)]
    [InlineData("sunburst", StatusId.Blind, 3000)]
    public void Damage_spells_also_leave_a_status(string id, StatusId status, int duration)
    {
        var events = Fight(Once(Hero(Equip(id))), Dummy(Front()));

        Assert.Equal(duration, Applied(events, status)[0].DurationMs);
    }

    [Fact]
    public void Scorching_Ray_splits_its_rays_between_targets()
    {
        var events = Fight(Once(Hero(Equip("scorching-ray"))), Dummy(Front()), Dummy(Front(3)));

        Assert.Equal(new[] { 2, 2, 3 }, From(events, "scorching-ray").Select(d => d.TargetId).Order());
    }

    [Theory]
    [InlineData(1, 420)]
    [InlineData(5, 588)]
    public void Delayed_Blast_Fireball_goes_off_after_3_seconds(int level, int amount)
    {
        var events = Fight(Once(Hero(Equip("delayed-blast-fireball", level))), Dummy(Front()));

        var blast = Assert.Single(From(events, "delayed-blast-fireball"));
        Assert.Equal((3000, amount), (blast.T, blast.Amount));
    }

    [Fact]
    public void Wall_of_Fire_burns_those_standing_in_it_and_those_walking_through()
    {
        var walker = Enemy(At(3, 7), Stats(hp: Huge, atk: 1, range: 1, moveMs: 2000));

        var events = Fight(Once(Hero(Equip("wall-of-fire"))), Dummy(At(4, 5)), Dummy(At(5, 5)), walker);

        var wall = From(events, "wall-of-fire");
        Assert.Equal(6, wall.Count(d => d.TargetId == 2));
        // The walker is outside when the wall goes up and is hit only after walking in.
        Assert.Equal(0, events.OfType<AreaCreateEvent>().Single().T);
        Assert.Equal(2100, wall.First(d => d.TargetId == 4).T);
    }

    [Fact]
    public void Incendiary_Cloud_drifts_forward()
    {
        var events = Fight(Once(Hero(Equip("incendiary-cloud"))), Dummy(Front()));

        var clouds = events.OfType<AreaCreateEvent>().ToList();
        Assert.True(clouds.Count >= 3);
        Assert.Single(clouds.Select(c => c.AreaId).Distinct());
        Assert.True(clouds[1].Cells.Min(c => c.Row) > clouds[0].Cells.Min(c => c.Row));
    }

    [Fact]
    public void Meteor_Swarm_hits_each_enemy_once()
    {
        var cells = new[] { At(0, 4), At(6, 4), At(0, 7), At(6, 7), At(1, 4) };

        var events = Fight(cells.Select(c => Dummy(c)).Prepend(Once(Hero(Equip("meteor-swarm")))).ToArray());

        var hits = From(events, "meteor-swarm");
        Assert.Equal(5, hits.Count);
        Assert.Equal(5, hits.Select(d => d.TargetId).Distinct().Count());
    }

    [Fact]
    public void Finger_of_Death_raises_the_corpse_for_6_seconds()
    {
        var corpse = Enemy(Front(), Stats(hp: 500, atk: 20, range: 1));

        var events = Fight(Once(Hero(Equip("finger-of-death"))), corpse, Dummy(Front(3), hp: 400));

        var risen = events.OfType<SpawnEvent>().Single(s => s.UnitId == 4);
        Assert.Equal((0, Side.Player), (risen.T, risen.Side));
        Assert.Contains(events.OfType<DamageEvent>(), d => d.UnitId == 4 && d.TargetId == 3);
        Assert.Equal(6000, events.OfType<DeathEvent>().Single(d => d.UnitId == 4).T);
    }

    [Theory]
    [InlineData(1, 28_000)]
    [InlineData(5, 27_000)]
    public void Time_Stop_holds_enemies_and_their_statuses(int level, int cooldown)
    {
        Assert.Equal(cooldown, Def("time-stop").CooldownAt(level));
        var held = new EquippedSkill(
            Stand(
                "pin", ClassId.Sorcerer, cooldownMs: 60_000,
                effects: new StatusEffect(StatusId.Hold, 2000, 0, new ScaledValue(10000, 0))),
            1);

        var events = Fight(
            Once(Hero(held, Equip("time-stop", level))),
            Dummy(Front(), intervalMs: 500), Boss(Front(3), intervalMs: 500));

        var swings = events.OfType<BasicAttackEvent>().Where(a => a.UnitId != 1 && a.T > 0).ToList();
        Assert.True(swings.Where(a => a.UnitId == 3).Min(a => a.T) >= 1500);
        Assert.True(swings.Where(a => a.UnitId == 3).Min(a => a.T) < 3000);
        var unpinned = events.OfType<StatusExpireEvent>().First(e => e.Status == StatusId.Hold);
        Assert.Equal(5000, unpinned.T);
    }

    [Fact]
    public void Arcane_Apotheosis_gives_every_spell_Metamagic()
    {
        var bolt = new EquippedSkill(
            Stand("bolt", ClassId.Sorcerer, kind: SkillTag.Spell, cooldownMs: 60_000, effects: Damage()), 1);
        var hero = TierSetup.Hero(ClassId.Sorcerer, 1) with { Skills = new[] { Equip("arcane-apotheosis"), bolt } };

        var events = Fight(hero, Dummy(Front()));

        var cast = events.OfType<CastEvent>().First(c => c.SkillId == "bolt");
        Assert.Contains(events.OfType<GaugeUseEvent>(), g => g.T == cast.T);
        Assert.Equal(112, From(events, "bolt")[0].Amount);
    }

    [Fact]
    public void Quickened_cuts_only_the_altered_spells_cooldown()
    {
        SkillDef Spell(string id, int cooldownMs) => Stand(
            id, ClassId.Sorcerer, kind: SkillTag.Spell, cooldownMs: cooldownMs, effects: Damage());
        var hero = TierSetup.Hero(
            ClassId.Sorcerer, 2, new[] { "quickened" }, new[] { Spell("long", 12_000), Spell("other", 5000) });

        var events = Fight(hero, Dummy(Front()));

        var use = events.OfType<GaugeUseEvent>().First(g => g.UseId.Contains("quicken")).T;
        var casts = events.OfType<CastEvent>().ToList();
        var altered = casts.Single(c => c.T == use).SkillId;
        var untouched = altered == "long" ? "other" : "long";
        var cooldown = untouched == "long" ? 12_000 : 5000;
        Assert.Equal("long", altered);
        Assert.True(casts.First(c => c.T > use && c.SkillId == altered).T - use < 12_000);
        var times = casts.Where(c => c.SkillId == untouched).Select(c => c.T).ToList();
        Assert.All(times.Zip(times.Skip(1)), pair => Assert.True(pair.Second - pair.First >= cooldown));
    }

    private static int[] Quickens(IReadOnlyList<BattleEvent> events) =>
        events.OfType<GaugeUseEvent>().Where(g => g.UseId == "quickened").Select(g => g.T).ToArray();

    private static void AssertRested(int[] uses) =>
        Assert.All(uses.Zip(uses.Skip(1)), pair => Assert.True(pair.Second - pair.First >= 6000));

    [Fact]
    public void Quickened_rests_and_Metamagic_takes_another_use_meanwhile()
    {
        var bolt = new EquippedSkill(
            Stand("bolt", ClassId.Sorcerer, kind: SkillTag.Spell, cooldownMs: 12_000, effects: Damage()), 1);
        var other = new EquippedSkill(
            Stand("other", ClassId.Sorcerer, kind: SkillTag.Spell, cooldownMs: 1000, effects: Damage()), 1);
        var hero = TierSetup.Hero(ClassId.Sorcerer, 5, new[] { "quickened" }, Array.Empty<SkillDef>())
            with { Skills = new[] { Equip("arcane-apotheosis"), bolt, other } };

        var events = Fight(hero, Dummy(Front()));

        var uses = Quickens(events);
        Assert.True(uses.Length >= 1);
        AssertRested(uses);
        // Every spell of the eight seconds is altered, by the base use while Quickened rests.
        Assert.Contains(
            events.OfType<GaugeUseEvent>(),
            g => g.UseId == "empowered" && g.T > uses[0] && g.T < uses[0] + 6000);
    }

    [Fact]
    public void A_full_gauge_is_kept_while_Quickened_rests_and_no_other_use_fits()
    {
        // None of these does damage, so Empowered cannot change them.
        EquippedSkill Quiet(string id, int cooldownMs, int delayMs) => new(
            Stand(id, ClassId.Sorcerer, kind: SkillTag.Spell, cooldownMs: cooldownMs), 1) { InitialCooldownMs = delayMs };
        var hero = TierSetup.Hero(ClassId.Sorcerer, 2, new[] { "quickened" }, Array.Empty<SkillDef>())
            with { Skills = new[] { Quiet("first", 12_000, 5000), Quiet("second", 60_000, 9000), Quiet("hum", 1000, 0) } };

        var events = Fight(hero, Dummy(Front()));

        var uses = Quickens(events);
        var second = events.OfType<CastEvent>().First(c => c.SkillId == "second").T;
        Assert.InRange(second, uses[0] + 1, uses[0] + 5999);
        AssertRested(uses);
        var gauge = events.OfType<GaugeChangeEvent>().Last(g => g.T <= second);
        Assert.Equal(gauge.Max, gauge.Value);
        Assert.Equal("first", events.OfType<CastEvent>().First(c => c.T == uses[1]).SkillId);
    }

    [Fact]
    public void Apotheosis_with_Quickened_no_longer_fires_Disintegrate_without_end()
    {
        var hero = TierSetup.Hero(ClassId.Sorcerer, 5, new[] { "quickened" }, Array.Empty<SkillDef>())
            with { Skills = new[] { Equip("arcane-apotheosis"), Equip("disintegrate"), Equip("time-stop") } };

        var events = Fight(hero, Dummy(Front()));

        AssertRested(Quickens(events));
        var casts = events.OfType<CastEvent>().Where(c => c.SkillId == "disintegrate" && c.T < 30_000).ToList();
        Assert.InRange(casts.Count, 1, 6);
    }
}
