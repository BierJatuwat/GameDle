using IdleRpg.Core;
using IdleRpg.Data;
using static IdleRpg.Tests.BattleSetup;

namespace IdleRpg.Tests;

/// <summary>Weapons that strike more than one, and where an item's skill starts from (task 32).</summary>
public class WeaponAttackTests
{
    private static GameData Game => ItemFixtures.Game;

    private static readonly GameData Shipped = GameData.Load(TestPaths.GameData);

    private static WeaponDef Weapon(string id) => Shipped.Weapons.Single(w => w.Id == id);

    private static SkillDef Def(string id) => Game.Skills.Single(s => s.Id == id);

    private static EquippedSkill Item(params EffectDef[] effects) => new(
        new SkillDef(
            "item:test", "test", SkillKind.Passive, Array.Empty<SkillClassDef>(), 1, null, null,
            new[] { "spell", "untyped" }, 0, 0, false, null, effects),
        1);

    private static TriggerEffect On(string on, EffectDef effect, int cooldown = 0) =>
        new(on, new[] { effect }, null, cooldown) { View = EventDef.Doer, IgnoresProc = true, OncePerAction = true };

    private static UnitSpec Hero(HexCell cell, string weapon, params EquippedSkill[] skills)
    {
        var held = Weapon(weapon);
        return Player(cell, Stats(hp: 100_000, atk: 1000, range: held.AttackRange, moveMs: 100_000, accuracyBp: 100_000) with { CritChanceBp = 0 }) with
        {
            WeaponGroup = held.Group,
            WeaponId = held.Id,
            BasicPattern = held.Pattern,
            BasicPierceBp = held.ArmorPierceBp,
            Skills = skills,
        };
    }

    private static UnitSpec Dummy(HexCell cell, int hp = 100_000, int moveMs = 100_000, int armor = 0) =>
        Enemy(cell, Stats(hp: hp, atk: 1, range: 1, moveMs: moveMs) with { Armor = armor });

    private static IReadOnlyList<BattleEvent> Fight(params UnitSpec[] units) =>
        BattleEngine.Run(Input(units) with { Config = Game.Combat }).Events;

    // What the hero's first swing did.
    private static List<DamageEvent> FirstSwing(IReadOnlyList<BattleEvent> log)
    {
        var at = log.OfType<BasicAttackEvent>().First(a => a.UnitId == 1).T;
        return log.OfType<DamageEvent>().Where(d => d.T == at && d.UnitId == 1 && d.SourceId == "basic").ToList();
    }

    private static IEnumerable<HexCell> Cells() =>
        from col in Enumerable.Range(0, 7) from row in Enumerable.Range(0, 8) select At(col, row);

    private static bool Has(DamageEvent hit, string axis, string id) => Game.Combat.Tags.Has(hit.Tags, axis, id);

    [Fact]
    public void A_greatsword_also_strikes_who_stands_beside_both_the_target_and_the_wielder()
    {
        var me = At(3, 3);
        var target = At(4, 3);
        var both = Cells().First(c => c.DistanceTo(me) == 1 && c.DistanceTo(target) == 1);
        var targetOnly = Cells().First(c => c.DistanceTo(target) == 1 && c.DistanceTo(me) == 2);

        var swing = FirstSwing(Fight(Hero(me, "greatsword"), Dummy(target), Dummy(both), Dummy(targetOnly)));

        Assert.Equal(new[] { 2, 3 }, swing.Select(d => d.TargetId).OrderBy(id => id));
        var main = swing.Single(d => d.TargetId == 2).Amount;
        Assert.InRange(swing.Single(d => d.TargetId == 3).Amount, main * 4 / 10, main * 6 / 10);
        Assert.All(swing, d => Assert.True(Has(d, "spread", "multi") && Has(d, "source", "basic")));
        // Its own kind, and so also the group it is in.
        Assert.All(swing, d => Assert.True(Has(d, "weapon", "greatsword") && Has(d, "weapon", "melee")));
    }

    [Fact]
    public void A_spear_also_strikes_the_one_behind_its_target()
    {
        var me = At(2, 3);
        var target = At(3, 3);

        var swing = FirstSwing(Fight(Hero(me, "spear"), Dummy(target), Dummy(At(4, 3))));

        var main = swing.Single(d => d.TargetId == 2).Amount;
        Assert.InRange(swing.Single(d => d.TargetId == 3).Amount, main * 4 / 10, main * 6 / 10);
    }

    [Theory]
    [InlineData("greatsword")]
    [InlineData("spear")]
    public void With_nobody_else_in_reach_of_it_only_the_target_is_struck(string weapon)
    {
        var swing = FirstSwing(Fight(Hero(At(3, 3), weapon), Dummy(At(4, 3)), Dummy(At(0, 7))));

        Assert.Equal(2, Assert.Single(swing).TargetId);
    }

    [Fact]
    public void A_hammer_goes_through_part_of_the_armour()
    {
        int Blow(string weapon) =>
            Assert.Single(FirstSwing(Fight(Hero(At(3, 3), weapon), Dummy(At(4, 3), armor: 1000)))).Amount;

        Assert.True(Blow("hammer") > Blow("sword") * 11 / 10);
    }

    [Fact]
    public void Striking_two_is_one_action_for_an_item()
    {
        var me = At(3, 3);
        var target = At(4, 3);
        var both = Cells().First(c => c.DistanceTo(me) == 1 && c.DistanceTo(target) == 1);
        var mend = Item(On("hit", new HealEffect(null, new ScaledValue(10, 0))));
        var hero = Hero(me, "greatsword", mend) with { StartHp = 50_000 };

        var log = Fight(hero, Dummy(target), Dummy(both));

        Assert.Equal(
            log.OfType<BasicAttackEvent>().Count(a => a.UnitId == 1),
            log.OfType<HealEvent>().Count(h => h.SourceId == "item:test"));
    }

    [Fact]
    public void A_skill_cast_on_a_kill_starts_from_the_cell_of_the_dead()
    {
        var item = Item(On("kill", new CastSkillEffect(Def("burning-hands"), 3)));

        var log = Fight(Hero(At(2, 3), "sword", item), Dummy(At(3, 3), hp: 10), Dummy(At(4, 3)));

        Assert.Contains(log.OfType<DamageEvent>(), d => d.SourceId == "item:test/burning-hands" && d.TargetId == 3);
    }

    [Fact]
    public void A_skill_cast_on_a_kill_with_nobody_left_does_no_harm()
    {
        var item = Item(On("kill", new CastSkillEffect(Def("burning-hands"), 3)));

        var log = Fight(Hero(At(2, 3), "sword", item), Dummy(At(3, 3), hp: 10));

        Assert.DoesNotContain(log.OfType<DamageEvent>(), d => d.SourceId == "item:test/burning-hands");
    }

    // A heal, a buff and a move: none of them is aimed at an enemy.
    [Theory]
    [InlineData("cure-wounds", 1, true)]
    [InlineData("cure-wounds", 4, false)]
    [InlineData("heroism", 1, true)]
    [InlineData("heroism", 4, false)]
    [InlineData("misty-step", 1, true)]
    public void A_skill_with_no_enemy_target_sends_the_attack_at_the_nearest_enemy_it_reaches(
        string used, int distance, bool sent)
    {
        var item = Item(On("cast", new CastSkillEffect(Def("burning-hands"), 3)));
        var me = At(1, 3);
        var hero = Hero(me, "sword", new EquippedSkill(Def(used), 5), item) with { StartHp = 10_000 };

        var log = Fight(hero, Dummy(At(1 + distance, 3)));

        var first = log.OfType<CastEvent>().First(c => c.UnitId == 1 && c.SkillId == used);
        Assert.Equal(sent, log.OfType<DamageEvent>().Any(
            d => d.T == first.T && d.SourceId == "item:test/burning-hands")
            || log.OfType<MissEvent>().Any(m => m.T == first.T && m.SourceId == "item:test/burning-hands"));
    }

    [Fact]
    public void Finding_nobody_does_not_start_the_wait_of_the_item()
    {
        var item = Item(On("cast", new CastSkillEffect(Def("burning-hands"), 3), cooldown: 600_000));
        var hero = Hero(At(0, 3), "sword", new EquippedSkill(Def("heroism"), 5), item);

        var log = Fight(hero, Dummy(At(6, 3), moveMs: 1500));

        Assert.Contains(log.OfType<DamageEvent>(), d => d.SourceId == "item:test/burning-hands");
    }

    [Fact]
    public void An_item_casts_the_form_that_goes_with_the_weapon_held()
    {
        var skill = Shipped.Skills.First(s => s.Forms.Any(f => f.Group == "ranged"));
        var effects = new EquipmentEffects(
            new[]
            {
                new EquipmentSource(
                    "item:x", "x", new ItemEffect[] { new ItemTrigger(On("hit", new CastSkillEffect(skill, 3))) }),
            });

        string Name(WeaponDef? held) => EquipmentRules.Passives(Shipped.Combat.Tags, effects, held)
            .Single().Def.Effects.OfType<TriggerEffect>().Single().Effects.OfType<CastSkillEffect>().Single().Skill.Name;

        Assert.Equal(skill.Name, Name(null));
        Assert.Equal(skill.Forms.First(f => f.Group == "ranged").Name, Name(Weapon("bow")));
    }
}
