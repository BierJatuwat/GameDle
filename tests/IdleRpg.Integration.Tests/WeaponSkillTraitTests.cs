using IdleRpg.Core;
using IdleRpg.Data;
using static IdleRpg.Tests.BattleSetup;

namespace IdleRpg.Tests;

/// <summary>What the weapon in hand adds to skills that attack with it (task 52).</summary>
public class WeaponSkillTraitTests
{
    private static readonly GameData Shipped = GameData.Load(TestPaths.GameData);

    private static readonly HexCell HeroAt = At(3, 3);

    private static SkillDef Def(string id) => Shipped.Skills.Single(s => s.Id == id);

    private static WeaponDef Weapon(string id) => Shipped.Weapons.Single(w => w.Id == id);

    private static UnitSpec Hero(string weapon, string skill, HexCell? cell = null)
    {
        var held = Weapon(weapon);
        var stats = Stats(hp: 1_000_000, atk: 1000, range: held.AttackRange, moveMs: 100_000, accuracyBp: 100_000)
            with { CritChanceBp = 0 };
        return Player(cell ?? HeroAt, stats) with
        {
            WeaponGroup = held.Group,
            WeaponId = held.Id,
            BasicPierceBp = held.ArmorPierceBp,
            WeaponTrait = held.Trait,
            Skills = new[] { new EquippedSkill(Def(skill), 1) },
        };
    }

    // Enemies on every other tile, so that whatever a shape covers is struck.
    private static UnitSpec[] Crowd(HexCell hero, int armor = 0) =>
        (from col in Enumerable.Range(0, 7)
         from row in Enumerable.Range(0, 8)
         let cell = At(col, row)
         where cell != hero
         select Enemy(cell, Stats(hp: 1_000_000, atk: 1, intervalMs: 100_000, moveMs: 100_000) with { Armor = armor }))
        .ToArray();

    private static IReadOnlyList<BattleEvent> Fight(params UnitSpec[] units) =>
        BattleEngine.Run(Input(units, maxEnemies: 60) with { Config = Shipped.Combat }).Events;

    private sealed record Use(
        CastEvent Cast, IReadOnlyList<HexCell> Reached, IReadOnlyList<DamageEvent> Hits,
        IReadOnlyList<BattleEvent> AtOnce);

    private static Use? First(IReadOnlyList<BattleEvent> log, string skill)
    {
        var cast = log.OfType<CastEvent>().FirstOrDefault(c => c.UnitId == 1 && c.SkillId == skill);
        if (cast is null)
        {
            return null;
        }

        var after = log.SkipWhile(e => !ReferenceEquals(e, cast)).Skip(1)
            .TakeWhile(e => e is not (CastEvent or BasicAttackEvent)).ToList();
        return new Use(
            cast, after.OfType<WeaponReachEvent>().FirstOrDefault()?.Cells ?? Array.Empty<HexCell>(),
            after.OfType<DamageEvent>().Where(d => d.UnitId == 1 && d.SourceId == skill).ToList(), after);
    }

    private static Use Cast(string weapon, string skill, HexCell? cell = null, int armor = 0) =>
        First(Fight(new[] { Hero(weapon, skill, cell) }.Concat(Crowd(cell ?? HeroAt, armor)).ToArray()), skill)
        ?? throw new InvalidOperationException($"{skill} never went off");

    [Fact]
    public void Every_skill_that_may_strike_with_P_atk_says_whether_it_strikes_with_the_weapon()
    {
        static bool Physical(IEnumerable<EffectDef> effects) => effects.Any(e => e switch
        {
            DamageEffect d => d.Atk != AtkType.M,
            TriggerEffect t => Physical(t.Effects),
            _ => false,
        });

        var silent = Shipped.Skills
            .Where(s => s.Kind == SkillKind.Active && (s.Tags.Contains("physical") || Physical(s.Effects)))
            .Where(s => s.WeaponAttack is null)
            .Select(s => s.Id);

        Assert.Empty(silent);
    }

    [Fact]
    public void The_skills_that_attack_with_the_weapon_are_the_agreed_ones()
    {
        var marked = Shipped.Skills.Where(s => s.WeaponAttack is not (null or "none")).Select(s => s.Id).OrderBy(s => s);
        var agreed = (
            "power-strike cleave whirlwind execute sunder-armor thousand-cuts charge crashing-leap backstab cut-throat "
            + "shadow-step assassinate death-strike riposte rampage piercing-shot arrow-rain quick-shot pinning-shot "
            + "earthshaker").Split(' ').OrderBy(s => s);

        Assert.Equal(agreed, marked);
        Assert.Equal("hammer", Def("earthshaker").WeaponAttack);
    }

    // Area shapes: self circle, cone and line, with the two weapons that widen or lengthen them.
    [Theory]
    [InlineData("greatsword", "whirlwind", true)]
    [InlineData("spear", "whirlwind", false)]
    [InlineData("greatsword", "cleave", true)]
    [InlineData("spear", "cleave", true)]
    [InlineData("greatsword", "earthshaker", false)]
    [InlineData("spear", "earthshaker", false)]
    [InlineData("hammer", "whirlwind", false)]
    [InlineData("sword", "cleave", false)]
    [InlineData("bow", "cleave", false)]
    [InlineData("staff", "whirlwind", false)]
    public void An_area_grows_only_with_a_weapon_that_grows_it(string weapon, string skill, bool grows)
    {
        var use = Cast(weapon, skill);

        Assert.Equal(grows, use.Reached.Count > 0);
        Assert.Empty(use.Reached.Intersect(use.Cast.Cells));
        Assert.DoesNotContain(HeroAt, use.Reached);
        // Nobody is struck by the same cast for being in both.
        var per = use.Hits.GroupBy(h => h.TargetId).Select(g => g.Count()).Distinct().ToList();
        Assert.Single(per);
    }

    [Fact]
    public void A_single_target_skill_reaches_beside_or_behind_the_target_at_half_strength()
    {
        var swept = Cast("greatsword", "power-strike");
        Assert.NotEmpty(swept.Reached);
        Assert.All(swept.Reached, c => Assert.Equal(1, c.DistanceTo(HeroAt)));

        var pierced = Cast("spear", "power-strike");
        Assert.Single(pierced.Reached);

        foreach (var use in new[] { swept, pierced })
        {
            var main = use.Hits.First(h => h.TargetId == use.Cast.TargetId).Amount;
            var others = use.Hits.Where(h => h.TargetId != use.Cast.TargetId).ToList();
            Assert.NotEmpty(others);
            Assert.All(others, h => Assert.InRange(h.Amount, main * 35 / 100, main * 65 / 100));
        }
    }

    [Fact]
    public void Those_struck_only_by_the_weapon_take_the_damage_and_nothing_else()
    {
        var use = Cast("greatsword", "cut-throat");

        Assert.NotEmpty(use.Reached);
        // Only the one aimed at bleeds.
        var bleeding = use.AtOnce.OfType<StatusApplyEvent>().Where(s => s.UnitId == 1).Select(s => s.TargetId).Distinct();
        Assert.Equal(new[] { use.Cast.TargetId }, bleeding);
        Assert.Contains(use.Hits, h => h.TargetId != use.Cast.TargetId);
    }

    [Fact]
    public void A_hammer_ignores_armour_for_a_skill_as_it_does_for_a_swing_and_only_earthshaker_asks_for_it()
    {
        var hammer = Cast("hammer", "power-strike", armor: 500);
        var sword = Cast("sword", "power-strike", armor: 500);

        Assert.True(hammer.Hits[0].Amount > sword.Hits[0].Amount);
        Assert.Empty(hammer.Reached);
        Assert.True(Cast("hammer", "earthshaker", armor: 500).Hits[0].Amount
            > Cast("sword", "earthshaker", armor: 500).Hits[0].Amount);
    }

    [Fact]
    public void A_sword_hurries_one_attack_after_the_skill_and_no_more()
    {
        static List<int> Gaps(IReadOnlyList<BattleEvent> log)
        {
            var at = log.OfType<BasicAttackEvent>().Where(a => a.UnitId == 1).Select(a => a.T).ToList();
            return at.Zip(at.Skip(1), (a, b) => b - a).ToList();
        }

        var plain = Gaps(Fight(new[] { Hero("sword", "power-strike") with { WeaponTrait = null } }.Concat(Crowd(HeroAt)).ToArray()));
        var quick = Gaps(Fight(new[] { Hero("sword", "power-strike") }.Concat(Crowd(HeroAt)).ToArray()));

        Assert.True(quick.Min() < plain.Min());
        Assert.Contains(plain.Min(), quick);
    }

    [Fact]
    public void A_dagger_adds_critical_damage_from_behind_only()
    {
        var target = HeroAt.Neighbor(0);
        var hero = Hero("dagger", "shield-bash");
        hero = hero with { Stats = hero.Stats with { CritChanceBp = 100_000 }, Skills = Array.Empty<EquippedSkill>() };
        var enemy = Enemy(target, Stats(hp: 1_000_000, atk: 1, intervalMs: 1000, moveMs: 100_000));

        // The hardest and the softest swing of the hero: the enemy is turned to whoever it fights.
        (int Most, int Least) Swings(UnitSpec one, params UnitSpec[] before)
        {
            var units = before.Append(one).Append(enemy).ToArray();
            var id = before.Length + 1;
            var amounts = Fight(units).OfType<DamageEvent>().Where(d => d.UnitId == id).Select(d => d.Amount)
                .Take(30).ToList();
            return (amounts.Max(), amounts.Min());
        }

        // Alone the hero is the one faced, so the trait changes nothing.
        Assert.Equal(Swings(hero with { WeaponTrait = null }), Swings(hero));

        // With a friend on the far side holding the enemy's eye, the hero stands behind it.
        var friend = Player(target.Neighbor(0), Stats(hp: 1_000_000, atk: 1, intervalMs: 100_000, moveMs: 100_000));
        Assert.True(Swings(hero, friend).Most > Swings(hero with { WeaponTrait = null }, friend).Most);
    }

    [Theory]
    [InlineData("greatsword")]
    [InlineData("spear")]
    [InlineData("hammer")]
    public void A_skill_that_does_not_attack_with_the_weapon_gets_nothing(string weapon)
    {
        var use = Cast(weapon, "shield-bash", armor: 500);
        var bare = Cast("sword", "shield-bash", armor: 500);

        Assert.Empty(use.Reached);
        Assert.Equal(bare.Hits.Count, use.Hits.Count);
    }

    [Theory]
    [InlineData("greatsword", "whirlwind")]
    [InlineData("greatsword", "cleave")]
    [InlineData("spear", "cleave")]
    [InlineData("spear", "power-strike")]
    public void At_the_edge_of_the_board_no_tile_outside_it_is_reached(string weapon, string skill)
    {
        var inside = Cells().ToHashSet();

        var use = Cast(weapon, skill, At(0, 0));

        Assert.All(use.Reached, c => Assert.Contains(c, inside));
    }

    private static IEnumerable<HexCell> Cells() =>
        from col in Enumerable.Range(0, 7) from row in Enumerable.Range(0, 8) select At(col, row);
}
