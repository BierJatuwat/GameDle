using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Tests;

/// <summary>Task 27: every skill goes with every weapon and comes out in that weapon's form.</summary>
public class WeaponFormTests
{
    private static readonly GameData Game = GameData.Load(TestPaths.Data);

    private static SkillDef Resolve(string id, string? weapon, int level = 1, int? choice = null) =>
        WeaponRules.Resolve(
            Game.Skills.Single(s => s.Id == id), Game.Weapons.FirstOrDefault(w => w.Id == weapon), level, choice,
            Game.Combat.Progression.AwakeLevels);

    private static int Tier(int tier) => Game.Combat.Progression.AwakeLevels[tier - 1];

    [Fact]
    public void Cleave_fans_out_with_a_bow_and_costs_the_same()
    {
        var sword = Resolve("cleave", null);
        var bow = Resolve("cleave", "bow");

        Assert.Equal((1, 3), (sword.Targeting!.Shape.Depth, bow.Targeting!.Shape.Depth));
        Assert.Equal(
            (sword.CooldownMs, sword.MpCost, sword.Capacity, sword.CapacityPerRank),
            (bow.CooldownMs, bow.MpCost, bow.Capacity, bow.CapacityPerRank));
        Assert.NotEqual(sword.Name, bow.Name);
    }

    [Theory]
    [InlineData("cleave", 2, 0)]
    [InlineData("crashing-leap", 2, 0)]
    [InlineData("blade-flourish", 2, 0)]
    [InlineData("blade-flourish", 2, 1)]
    [InlineData("piercing-shot", 2, 0)]
    [InlineData("arrow-rain", 2, 0)]
    public void An_awake_that_re_aims_does_so_in_each_form(string id, int tier, int choice)
    {
        var skill = Game.Skills.Single(s => s.Id == id);
        var patch = skill.Awakes.Single(a => a.Tier == tier).Choices[choice];
        var other = Assert.Single(patch.FormTargeting);
        var held = Game.Weapons.FirstOrDefault(w => w.Group == other.Group);

        var own = Resolve(id, other.Group == "ranged" ? null : "bow", Tier(tier), choice);
        var formed = Resolve(id, held?.Id, Tier(tier), choice);

        Assert.Equal(patch.Targeting, own.Targeting);
        Assert.Equal(other.Targeting, formed.Targeting);
    }

    [Theory]
    [InlineData("backstab", 1, null)]
    [InlineData("shadow-step", 1, null)]
    [InlineData("blade-flourish", 2, 1)]
    public void With_a_bow_nothing_carries_the_holder_to_the_enemy(string id, int tier, int? choice)
    {
        var level = tier == 1 ? 1 : Tier(tier);

        Assert.DoesNotContain(
            Resolve(id, "bow", level, choice).Effects.OfType<DisplaceEffect>(),
            d => d.Mode is DisplaceMode.JumpBehind or DisplaceMode.JumpToFarthest);
    }

    [Theory]
    [InlineData("charge", MobilityMode.ShootThenRetreat, 2)]
    [InlineData("crashing-leap", MobilityMode.RetreatThenShoot, 3)]
    public void The_moves_give_ground_with_a_bow(string id, MobilityMode mode, int retreat)
    {
        var moved = Resolve(id, "bow").Mobility!;

        Assert.Equal((mode, retreat), (moved.Mode, moved.Retreat));
    }

    [Fact]
    public void A_form_can_weaken_the_blow()
    {
        var own = Resolve("whirlwind", null).Effects.OfType<DamageEffect>().Single();
        var bow = Resolve("whirlwind", "bow").Effects.OfType<DamageEffect>().Single();

        Assert.Equal(own.Value.Base * 3 / 4, bow.Value.Base);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("bow")]
    public void No_skill_is_refused_for_the_weapon(string? weapon)
    {
        var validator = new BuildValidator(
            Game.Skills, Game.ClassTiers, Game.Combat, Game.Companions, Game.Stats, Game.Weapons);
        foreach (var skill in Game.Skills.Where(s => s.Kind == SkillKind.Active))
        {
            var build = new CharacterBuild(
                "any", new[] { skill.Classes[0].Class },
                new[] { new SkillLevel(skill.Id, 1) }, new[] { new LoadoutEntry(skill.Id) })
            {
                Weapon = weapon,
            };

            Assert.DoesNotContain(validator.Validate(build), e => e.Code == "WEAPON_MISMATCH");
        }
    }

    [Fact]
    public void A_saved_build_with_no_choice_for_a_new_awake_gets_the_first()
    {
        var named = Resolve("piercing-shot", "bow", Tier(2), 0);

        Assert.Equal(named.Targeting, Resolve("piercing-shot", "bow", Tier(2)).Targeting);
    }
}
