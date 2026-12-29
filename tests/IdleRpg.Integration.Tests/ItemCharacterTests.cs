using IdleRpg.Core;
using IdleRpg.Data;
using static IdleRpg.Tests.BattleSetup;

namespace IdleRpg.Tests;

/// <summary>What worn items do to a character before the fight (task 31).</summary>
public class ItemCharacterTests
{
    private static GameData Game => ItemFixtures.Game;

    private static UnitFactory Factory => new(
        Game.Skills, Game.ClassStats, Game.ClassTiers, Game.Combat, new BaseStatCalculator(Game.ClassStats),
        Game.Companions, Game.Stats, Game.Weapons);

    private static BuildValidator Validator => new(
        Game.Skills, Game.ClassTiers, Game.Combat, Game.Companions, Game.Stats, Game.Weapons, Game.ItemSkills);

    private static CharacterBuild Build(
        ClassId classId, (string Skill, int Level)[] learned, string[] loadout, params (string Key, string Item)[] worn)
    {
        var rng = new Pcg32(3);
        return new CharacterBuild(
            "worn", Enumerable.Repeat(classId, 10).ToList(),
            learned.Select(s => new SkillLevel(s.Skill, s.Level)).ToList(),
            loadout.Select(s => new LoadoutEntry(s)).ToList())
        {
            CharacterLevel = 60,
            CurrentJobLevel = 10,
            Stats = new StatAllocation(Str: 20, Int: 20),
            // The lowest rolls, and no rows: each test sees only what it is about.
            Equipment = worn.ToDictionary(
                w => w.Key,
                w => Piece(w.Key, w.Item)),
        };
    }

    private static ItemInstance Piece(string uid, string id)
    {
        var item = Game.Items.Find(id)!;
        var tiered = Game.Items.Kinds.Single(k => k.Id == item.Kind).RollByTier;
        return new ItemInstance(uid, id)
        {
            Base = item.Base.Select(_ => 5000).ToList(),
            Tier = tiered ? 1 : 0,
            Rows = item.Rows.Take(tiered ? 1 : item.Rows.Count).Select(r => new ItemRowRoll(r.Id, 0)).ToList(),
        };
    }

    private static CharacterBuild Fireballer(params (string Key, string Item)[] worn) => Build(
        ClassId.Sorcerer, new[] { ("burning-hands", 3), ("scorching-ray", 3), ("fireball", 10) }, new[] { "fireball" }, worn);

    private static (UnitSpec Spec, EquipmentEffects Worn) Make(CharacterBuild build)
    {
        var outfit = Wearing.Of(Game.Items, build, Game.Skills);
        Assert.Empty(outfit.Problems);
        return (Factory.Create(build, At(3, 3), outfit.Effects), outfit.Effects);
    }

    private static EquippedSkill Skill(UnitSpec spec, string id) => spec.Skills.Single(s => s.Def.Id == id);

    // A base value and a row of the same stat are two bonuses, not one replacing the other.
    [Fact]
    public void Two_bonuses_of_one_stat_on_one_item_add_up()
    {
        var worn = new EquipmentEffects(new[]
        {
            new EquipmentSource("item:x", "x", new[]
            {
                (ItemEffect)new ModifierBonus("damageDealtBp") { Value = 1000 },
                new ModifierBonus("damageDealtBp") { Value = 500 },
            }),
        });

        var passive = Assert.Single(EquipmentRules.Passives(Game.Combat.Tags, worn));

        var modifier = Assert.IsType<ModifierEffect>(Assert.Single(passive.Def.Effects));
        Assert.Equal(1500, modifier.Value.At(1));
    }

    [Fact]
    public void Wearing_nothing_changes_nothing()
    {
        var build = Fireballer();
        var bare = Factory.Create(build, At(3, 3));
        var empty = Factory.Create(build, At(3, 3), EquipmentEffects.None);

        Assert.Equal(bare.Stats, empty.Stats);
        Assert.Equal(bare.Skills.Select(s => (s.Def.Id, s.Level)), empty.Skills.Select(s => (s.Def.Id, s.Level)));
    }

    [Fact]
    public void An_item_weapon_takes_the_place_of_the_builds_own()
    {
        var build = Fireballer(("weapon", "test-staff"));
        var (spec, _) = Make(build);

        Assert.Equal(3, spec.Stats.AttackRange);
        Assert.Equal(AtkType.M, spec.BasicAttackAtk);
    }

    [Fact]
    public void A_build_cannot_name_a_weapon_that_only_items_give()
    {
        var errors = Validator.Validate(Fireballer() with { Weapon = "test-blade" });

        Assert.Contains(errors, e => e.Code == BuildErrorCodes.UnknownWeapon);
    }

    [Fact]
    public void Item_stats_pass_the_cap_and_still_count()
    {
        var bonus = new EquipmentEffects(new[]
        {
            new EquipmentSource("item:x", "x", new ItemEffect[] { new StatBonus(StatId.Int) { Value = 100 } }),
        });
        var build = Fireballer() with { Stats = new StatAllocation(Int: 60) };

        var plain = Factory.Create(build, At(3, 3));
        var more = Factory.Create(build, At(3, 3), bonus);

        Assert.True(more.Stats.MAtk > plain.Stats.MAtk);
        Assert.True(CapacityOf(build, bonus).FromInt > CapacityOf(build, EquipmentEffects.None).FromInt);
        Assert.Empty(Validator.Validate(build, bonus));
    }

    private static CapacityPool CapacityOf(CharacterBuild build, EquipmentEffects worn) => CapacityRules.Use(
        Game.Combat.Capacity, Game.Skills, Game.Combat.Progression.AwakeLevels, build, worn, Game.Combat.Tags).Sources;

    [Fact]
    public void A_level_bonus_raises_the_level_but_not_the_awakes()
    {
        var (bare, _) = Make(Fireballer());
        var (worn, _) = Make(Fireballer(("head", "test-tome")));

        Assert.Equal(10, Skill(bare, "fireball").Level);
        Assert.Equal(11, Skill(worn, "fireball").Level);
        Assert.Equal(Skill(bare, "fireball").Def.CooldownMs, Skill(worn, "fireball").Def.CooldownMs);
        Assert.Equal(Skill(bare, "fireball").Def.Targeting, Skill(worn, "fireball").Def.Targeting);
    }

    [Fact]
    public void A_bonus_may_pass_the_skills_highest_level()
    {
        var bonus = new EquipmentEffects(new[]
        {
            new EquipmentSource("item:x", "x", new ItemEffect[]
            {
                new SkillLevelBonus(new SkillSelector("fireball", null)) { Value = 30 },
            }),
        });
        var spec = Factory.Create(Fireballer(), At(3, 3), bonus);

        Assert.Equal(40, Skill(spec, "fireball").Level);
    }

    [Fact]
    public void A_bonus_by_tag_raises_what_is_learned_and_opens_nothing()
    {
        var fire = new EquipmentEffects(new[]
        {
            new EquipmentSource("item:x", "x", new ItemEffect[]
            {
                new SkillLevelBonus(new SkillSelector(
                    null, new TagFilterDef(new[] { "element:fire" }, Array.Empty<string>(), Array.Empty<string>())))
                {
                    Value = 2,
                },
            }),
        });
        var fireball = Game.Skills.Single(s => s.Id == "fireball");

        Assert.Equal(2, EquipmentRules.LevelBonus(Game.Combat.Tags, fire, Fireballer(), fireball));
        var fighter = Build(ClassId.Fighter, Array.Empty<(string, int)>(), new[] { "fireball" });
        Assert.Equal(0, EquipmentRules.LevelBonus(Game.Combat.Tags, fire, fighter, fireball));
        Assert.NotEmpty(Validator.Validate(fighter, fire));
    }

    [Fact]
    public void A_bonus_lends_an_unlearned_skill_to_any_class_at_full_cost()
    {
        // Only a bonus that names the skill lends it.
        var build = Build(ClassId.Fighter, Array.Empty<(string, int)>(), new[] { "fireball" });
        var worn = new EquipmentEffects(new[]
        {
            new EquipmentSource("item:x", "x", new ItemEffect[]
            {
                new SkillLevelBonus(new SkillSelector("fireball", null)) { Value = 1 },
            }),
        });
        var spec = Factory.Create(build, At(3, 3), worn);

        Assert.Equal(1, Skill(spec, "fireball").Level);
        var use = CapacityRules.Use(
            Game.Combat.Capacity, Game.Skills, Game.Combat.Progression.AwakeLevels, build, worn, Game.Combat.Tags);
        Assert.Equal(Game.Skills.Single(s => s.Id == "fireball").Capacity, use.Lines.Single().Cost);

        var without = Validator.Validate(build);
        Assert.Contains(without, e => e.Code == BuildErrorCodes.NotEquippable && e.SkillId == "fireball");
    }

    [Fact]
    public void A_bonus_does_nothing_for_an_unlearned_passive()
    {
        var passive = Game.Skills.First(s => s.Kind == SkillKind.Passive);
        var bonus = new EquipmentEffects(new[]
        {
            new EquipmentSource("item:x", "x", new ItemEffect[]
            {
                new SkillLevelBonus(new SkillSelector(passive.Id, null)) { Value = 5 },
            }),
        });
        var spec = Factory.Create(Fireballer(), At(3, 3), bonus);

        Assert.DoesNotContain(spec.Skills, s => s.Def.Id == passive.Id);
    }

    [Fact]
    public void A_granted_skill_is_equipped_only_while_the_item_is_worn()
    {
        var build = Build(ClassId.Fighter, Array.Empty<(string, int)>(), new[] { "test-crows" }, ("head", "test-crown"));
        var (spec, worn) = Make(build);

        Assert.Equal(1, Skill(spec, "test-crows").Level);
        var use = CapacityRules.Use(
            Game.Combat.Capacity, Game.Skills, Game.Combat.Progression.AwakeLevels, build, worn, Game.Combat.Tags);
        Assert.Equal(12, use.Used);

        var error = Assert.Single(Validator.Validate(build));
        Assert.Equal((BuildErrorCodes.NotEquippable, "test-crows"), (error.Code, error.SkillId));
    }

    [Fact]
    public void Losing_capacity_leaves_the_loadout_as_it_is_and_names_the_skills()
    {
        static EquipmentEffects Capacity(int value) => new(new[]
        {
            new EquipmentSource("item:x", "x", new ItemEffect[] { new CapacityGrant { Value = value } }),
        });
        var build = Fireballer();

        Assert.Equal(500, CapacityOf(build, Capacity(500)).FromItems);
        Assert.Empty(Validator.Validate(build, Capacity(500)));
        var over = Assert.Single(Validator.Validate(build, Capacity(-1000)));
        Assert.Equal(BuildErrorCodes.CapacityExceeded, over.Code);
        Assert.Contains("fireball", over.Skills);
        Assert.Equal("fireball", build.Loadout.Single().SkillId);
    }

    [Fact]
    public void Patches_on_one_skill_combine_and_their_scales_multiply()
    {
        var (bare, _) = Make(Fireballer());
        var (spec, _) = Make(Fireballer(("accessory:1", "test-triple"), ("accessory:2", "test-brand")));
        var plain = Skill(bare, "fireball").Def;
        var patched = Skill(spec, "fireball").Def;

        Assert.Equal(new CopiesDef(3, 6000, false), patched.Copies);
        Assert.Equal(plain.CooldownMs / 2, patched.CooldownMs);
        Assert.Equal(
            plain.Effects.OfType<DamageEffect>().Single().Value.Base * 3 / 2,
            patched.Effects.OfType<DamageEffect>().Single().Value.Base);
    }

    [Fact]
    public void A_convert_grows_magic_attack_from_another_stat()
    {
        var build = Fireballer(("chest", "test-heart")) with { Stats = new StatAllocation(Vit: 40) };
        var (spec, _) = Make(build);
        var without = Factory.Create(build with { Equipment = new Dictionary<string, ItemInstance>() }, At(3, 3));

        Assert.True(spec.Stats.MAtk > without.Stats.MAtk);
    }

    [Fact]
    public void Each_worn_thing_that_acts_in_a_fight_becomes_one_passive_named_for_it()
    {
        var (spec, _) = Make(Fireballer(("accessory:1", "test-fifth"), ("legs", "test-belt")));

        Assert.Equal(1, Skill(spec, "item:test-belt").Level);
        var trigger = Assert.IsType<TriggerEffect>(Skill(spec, "item:test-fifth").Def.Effects.Single());
        Assert.Equal(5, trigger.Every);
        Assert.True(trigger.IgnoresProc);
    }
}
