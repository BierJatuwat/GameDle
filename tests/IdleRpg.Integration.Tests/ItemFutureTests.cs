using IdleRpg.Core;
using IdleRpg.Data;
using static IdleRpg.Tests.BattleSetup;

namespace IdleRpg.Tests;

/// <summary>
/// The ten kinds of item task 31 asks the frame to take later, each read from tests/fixtures/items and
/// run with no code of its own.
/// </summary>
public class ItemFutureTests
{
    private static GameData Game => ItemFixtures.Game;

    private static UnitFactory Factory => new(
        Game.Skills, Game.ClassStats, Game.ClassTiers, Game.Combat, new BaseStatCalculator(Game.ClassStats),
        Game.Companions, Game.Stats, Game.Weapons);

    // Every row of a piece whose kind gives all of them, one row of a tiered one.
    private static ItemInstance Piece(string key, string id)
    {
        var item = Game.Items.Find(id)!;
        var tiered = Game.Items.Kinds.Single(k => k.Id == item.Kind).RollByTier;
        return new ItemInstance(key, id)
        {
            Base = item.Base.Select(_ => 5000).ToList(),
            Tier = tiered ? 1 : 0,
            Rows = item.Rows.Take(tiered ? 1 : item.Rows.Count).Select(r => new ItemRowRoll(r.Id, 0)).ToList(),
        };
    }

    private static CharacterBuild Build(
        ClassId classId, (string Skill, int Level)[] learned, string[] loadout, params (string Key, string Item)[] worn) =>
        new(
            "future", Enumerable.Repeat(classId, 10).ToList(),
            learned.Select(s => new SkillLevel(s.Skill, s.Level)).ToList(),
            loadout.Select(s => new LoadoutEntry(s)).ToList())
        {
            CharacterLevel = 60,
            CurrentJobLevel = 10,
            Stats = new StatAllocation(Str: 20, Int: 20),
            Equipment = worn.ToDictionary(w => w.Key, w => Piece(w.Key, w.Item)),
        };

    private static (UnitSpec Spec, Outfit Outfit) Make(CharacterBuild build)
    {
        var outfit = Wearing.Of(Game.Items, build, Game.Skills);
        Assert.Empty(outfit.Problems);
        return (Factory.Create(build, At(3, 3), outfit.Effects), outfit);
    }

    // The character as made, but hard to kill and never missing, against one enemy that lasts.
    private static IReadOnlyList<BattleEvent> Fight(UnitSpec hero) => BattleEngine.Run(Input(new[]
    {
        hero with { Stats = hero.Stats with { MaxHp = 100_000, AccuracyBp = 100_000, MoveMsPerHex = 100_000 } },
        Enemy(At(3, 4), Stats(hp: 100_000, atk: 1, range: 1, moveMs: 100_000)),
    }) with { Config = Game.Combat }).Events;

    private static int Level(UnitSpec spec, string skill) => spec.Skills.Single(s => s.Def.Id == skill).Level;

    [Fact]
    public void All_spell_skills_one_level_higher()
    {
        var learned = new[] { ("burning-hands", 3), ("scorching-ray", 3), ("fireball", 5) };
        var loadout = new[] { "fireball", "burning-hands" };
        var (bare, _) = Make(Build(ClassId.Sorcerer, learned, loadout));
        var (worn, _) = Make(Build(ClassId.Sorcerer, learned, loadout, ("head", "test-tome")));

        Assert.Equal(Level(bare, "fireball") + 1, Level(worn, "fireball"));
        Assert.Equal(Level(bare, "burning-hands") + 1, Level(worn, "burning-hands"));
    }

    [Fact]
    public void Physical_damage_up_only_while_hp_is_low()
    {
        var (worn, _) = Make(Build(ClassId.Fighter, Array.Empty<(string, int)>(), Array.Empty<string>(), ("legs", "test-belt")));
        var modifier = Assert.IsType<ModifierEffect>(
            worn.Skills.Single(s => s.Def.Id == "item:test-belt").Def.Effects.Single());

        Assert.Equal(3000, modifier.While!.SelfHpBelowBp);
        Assert.NotNull(modifier.Filter);
        Assert.Equal(4000, modifier.Value.At(1));
    }

    [Fact]
    public void Every_fifth_basic_attack_casts_a_fireball()
    {
        var (worn, _) = Make(Build(
            ClassId.Fighter, Array.Empty<(string, int)>(), Array.Empty<string>(), ("accessory:1", "test-fifth")));
        var log = Fight(worn);

        var swings = log.OfType<DamageEvent>().Count(d => d.UnitId == 1 && d.SourceId == "basic");
        var casts = log.OfType<DamageEvent>().Count(d => d.SourceId == "item:test-fifth/fireball")
            + log.OfType<MissEvent>().Count(m => m.SourceId == "item:test-fifth/fireball");

        Assert.True(casts > 0);
        Assert.Equal(swings / 5, casts);
    }

    [Fact]
    public void A_physical_skill_frees_the_next_spell_of_its_cooldown()
    {
        var (worn, _) = Make(Build(
            ClassId.Fighter, Array.Empty<(string, int)>(), Array.Empty<string>(), ("feet", "test-flow")));
        var trigger = Assert.IsType<TriggerEffect>(
            worn.Skills.Single(s => s.Def.Id == "item:test-flow").Def.Effects.Single());
        var next = Assert.IsType<NextActionEffect>(Assert.Single(trigger.Effects));

        Assert.Equal("cast", trigger.On);
        Assert.NotNull(trigger.Filter);
        Assert.True(next.NoCooldown);
        Assert.NotNull(next.Filter);
    }

    [Fact]
    public void A_set_of_eight_gives_bonuses_at_two_five_and_eight()
    {
        var keys = new[] { "head", "chest", "legs", "feet", "back", "accessory:1", "accessory:2", "offhand" };
        var pieces = Game.Items.Sets.Single(s => s.Id == "big").Pieces;
        var (_, outfit) = Make(Build(
            ClassId.Fighter, Array.Empty<(string, int)>(), Array.Empty<string>(), keys.Zip(pieces).ToArray()));

        Assert.Equal(8, outfit.Sets.Single().Count);
        Assert.Equal(3, outfit.Effects.Sources.Single(s => s.Id == "set:big").Effects.Count);
    }

    [Fact]
    public void Two_sets_a_unique_and_plain_items_fight_together()
    {
        var (worn, outfit) = Make(Build(
            ClassId.Fighter, Array.Empty<(string, int)>(), Array.Empty<string>(),
            ("head", "four-head-0"), ("chest", "four-chest-1"), ("legs", "four-legs-2"), ("feet", "four-feet-3"),
            ("offhand", "two-offhand-0"), ("back", "two-back-1"), ("accessory:1", "test-echo"),
            ("accessory:2", "test-ring"), ("weapon", "test-sword")));

        Assert.Equal(2, outfit.Sets.Count);
        Assert.NotEmpty(Fight(worn).OfType<DamageEvent>());
    }

    [Fact]
    public void A_fourth_kind_of_item_always_has_its_three_rows()
    {
        var relic = Game.Items.Find("test-relic")!;
        var rng = new Pcg32(5);

        for (var i = 0; i < 20; i++)
        {
            Assert.Equal(3, ItemRoller.Roll(Game.Items, relic, rng, "r").Rows.Count);
        }
    }

    [Fact]
    public void A_ninth_position_is_only_data()
    {
        Assert.Equal(9, Wearing.Positions(Game.Items).Count());
        var (worn, _) = Make(Build(
            ClassId.Fighter, Array.Empty<(string, int)>(), Array.Empty<string>(), ("back", "test-relic")));
        var (bare, _) = Make(Build(ClassId.Fighter, Array.Empty<(string, int)>(), Array.Empty<string>()));

        Assert.True(worn.Stats.MaxHp > bare.Stats.MaxHp);
    }

    [Fact]
    public void Two_uniques_that_patch_fireball_both_count()
    {
        var learned = new[] { ("burning-hands", 3), ("scorching-ray", 3), ("fireball", 10) };
        var (bare, _) = Make(Build(ClassId.Sorcerer, learned, new[] { "fireball" }));
        var (worn, _) = Make(Build(
            ClassId.Sorcerer, learned, new[] { "fireball" }, ("accessory:1", "test-triple"), ("accessory:2", "test-brand")));
        SkillDef Fireball(UnitSpec spec) => spec.Skills.Single(s => s.Def.Id == "fireball").Def;

        Assert.Equal(3, Fireball(worn).Copies!.Count);
        Assert.Equal(Fireball(bare).CooldownMs / 2, Fireball(worn).CooldownMs);
        Assert.Contains(Fight(worn).OfType<DamageEvent>(), d => d.SourceId == "fireball");
    }

    [Fact]
    public void An_item_with_something_added_to_it_keeps_it_and_uses_it()
    {
        var build = Build(ClassId.Fighter, Array.Empty<(string, int)>(), Array.Empty<string>(), ("accessory:1", "test-ring"));
        var (bare, _) = Make(build);
        var piece = build.Equipment["accessory:1"] with
        {
            Extras = new[] { new ItemExtra("gem", new FlatBonus("armor") { Value = 50 }, "{}") },
        };
        var (added, _) = Make(build with
        {
            Equipment = new Dictionary<string, ItemInstance> { ["accessory:1"] = piece },
        });

        Assert.Equal(bare.Stats.Armor + 50, added.Stats.Armor);
    }
}
