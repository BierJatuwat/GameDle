using IdleRpg.Core;
using IdleRpg.Data;
using static IdleRpg.Tests.BattleSetup;

namespace IdleRpg.Tests;

/// <summary>Holding two weapons (task 32): who may, and what the second one does.</summary>
public class DualWieldTests
{
    private static readonly GameData Shipped = GameData.Load(TestPaths.GameData);

    private static readonly SkillDef TwoWeapons = Shipped.Skills.Single(s => s.Id == "two-weapon-fighting");

    private static readonly SkillDef TwinFangs = Shipped.Skills.Single(s => s.Id == "twin-fangs");

    // Two swords and a dagger of one fixed blow each, so that nothing of the shipped items decides a test.
    private static ItemCatalog Catalog(params ItemEffect[] onBlade)
    {
        ItemDef Blade(string id, string weapon, int pAtk) => Shipped.Items.Items.First(i => i.Weapon != null) with
        {
            Id = id,
            Name = id,
            Weapon = weapon,
            Kind = "unique",
            Slot = "weapon",
            Set = null,
            Requires = new Dictionary<StatId, int>(),
            Base = new ItemEffect[] { new FlatBonus(ItemStats.PAtk) { Value = pAtk } },
            Rows = Array.Empty<ItemRowDef>(),
            Powers = onBlade,
        };

        return Shipped.Items with
        {
            Items = new[] { Blade("long", "sword", 100), Blade("short", "dagger", 40), Blade("spare", "sword", 100) },
            Sets = Array.Empty<ItemSetDef>(),
        };
    }

    private static CharacterBuild Build(IEnumerable<SkillLevel> skills, params string[] items)
    {
        var keys = new[] { "weapon", "offhand" };
        var worn = items.Select((id, i) => (Key: keys[i], Id: id))
            .ToDictionary(x => x.Key, x => new ItemInstance(x.Id, x.Id) { Base = new[] { 5000 } });
        return new CharacterBuild(
            "two", Enumerable.Repeat(ClassId.Fighter, 4).ToList(), skills.ToList(), Array.Empty<LoadoutEntry>())
        {
            CharacterLevel = 100,
            Equipment = worn,
        };
    }

    private static Outfit Wear(CharacterBuild build, ItemCatalog? catalog = null) =>
        Wearing.Of(catalog ?? Catalog(), build, Shipped.Skills);

    private static SkillLevel Level(SkillDef skill, int level = 1) => new(skill.Id, level);

    [Theory]
    [InlineData("long", "short")]
    [InlineData("long", "spare")]
    public void Without_the_passive_the_second_weapon_stays_and_does_nothing(string main, string second)
    {
        var outfit = Wear(Build(Array.Empty<SkillLevel>(), main, second));

        var problem = Assert.Single(outfit.Problems);
        Assert.Equal((EquipProblemCodes.OffHandNotAllowed, "offhand"), (problem.Code, problem.Key));
        Assert.Contains("passive", problem.Message);
        Assert.Null(outfit.Effects.OffHandWeapon);
        Assert.Equal(2, outfit.Items.Count);
    }

    [Fact]
    public void Twin_fangs_holds_a_dagger_there_but_no_sword()
    {
        var learned = new[] { Level(TwinFangs) };

        Assert.Equal("dagger", Wear(Build(learned, "long", "short")).Effects.OffHandWeapon);
        Assert.Equal(EquipProblemCodes.OffHandNotAllowed, Wear(Build(learned, "long", "spare")).Problems.Single().Code);
    }

    [Fact]
    public void The_first_hand_must_hold_something_that_pairs()
    {
        // No item in the first hand and no weapon of the build's own.
        var build = Build(new[] { Level(TwoWeapons) }, "long", "short");
        build = build with
        {
            Equipment = build.Equipment.Where(p => p.Key == "offhand").ToDictionary(p => p.Key, p => p.Value),
        };

        Assert.Contains("first hand", Wear(build).Problems.Single().Message);
    }

    [Fact]
    public void One_item_cannot_be_in_both_hands()
    {
        var outfit = Wear(Build(new[] { Level(TwoWeapons) }, "long", "long"));

        Assert.Equal(EquipProblemCodes.DuplicateItem, outfit.Problems.Single().Code);
    }

    [Fact]
    public void The_second_weapon_gives_nothing_of_its_own_to_the_character()
    {
        var effects = Wear(Build(new[] { Level(TwoWeapons) }, "long", "short")).Effects;

        Assert.Equal(100, effects.Sources.SelectMany(s => s.Effects).OfType<FlatBonus>().Sum(f => f.Value));
        Assert.Equal(-60, EquipmentRules.OffHandPAtkDelta(effects));
    }

    // A Fighter and Rogue who has both passives.
    [Theory]
    [InlineData(1, 0, 4000)]
    [InlineData(5, 0, 6000)]
    [InlineData(1, 4, 5500)]
    [InlineData(5, 1, 6000)]
    public void The_harder_of_the_two_passives_counts(int two, int twin, int expected)
    {
        var skills = new List<SkillLevel> { new("weapon-training", 2), new("light-feet", 2), Level(TwoWeapons, two) };
        if (twin > 0)
        {
            skills.Add(Level(TwinFangs, twin));
        }

        var build = Build(skills, "long", "short") with
        {
            ClassLevels = new[]
            {
                ClassId.Fighter, ClassId.Fighter, ClassId.Fighter, ClassId.Rogue, ClassId.Rogue, ClassId.Rogue,
            },
        };
        var factory = new UnitFactory(
            Shipped.Skills, Shipped.ClassStats, Shipped.ClassTiers, Shipped.Combat,
            new BaseStatCalculator(Shipped.ClassStats), Shipped.Companions, Shipped.Stats, Shipped.Weapons);

        var unit = factory.Create(build, At(2, 3), Wear(build).Effects);

        Assert.Equal(new OffHandSpec("dagger", expected, -60), unit.OffHand);
    }

    // ---- In the fight ----

    private static EquippedSkill Item(string id, int hand, params EffectDef[] effects) => new(
        new SkillDef(
            "item:" + id, id, SkillKind.Passive, Array.Empty<SkillClassDef>(), 1, null, null,
            new[] { "spell", "untyped" }, 0, 0, false, null,
            effects.Select(e => e is TriggerEffect t ? t with { Hand = hand } : e).ToList()),
        1);

    private static TriggerEffect OnHit(EffectDef effect, int cooldown = 0) =>
        new("hit", new[] { effect }, null, cooldown)
        {
            View = EventDef.Doer,
            Filter = new TagFilterDef(new[] { "source:basic" }, Array.Empty<string>(), Array.Empty<string>()),
            IgnoresProc = true,
            OncePerAction = true,
        };

    private static HealEffect Mend => new(null, new ScaledValue(10, 0));

    private static UnitSpec Hero(int delta, params EquippedSkill[] skills) =>
        Player(At(2, 3), Stats(hp: 100_000, atk: 1000, moveMs: 100_000, accuracyBp: 100_000) with { CritChanceBp = 0 }) with
        {
            OffHand = new OffHandSpec("dagger", 5000, delta),
            Skills = skills,
            StartHp = 50_000,
        };

    private static IReadOnlyList<BattleEvent> Fight(UnitSpec hero, int dummyHp = 100_000) =>
        BattleEngine.Run(Input(new[]
        {
            hero, Enemy(At(3, 3), Stats(hp: dummyHp, atk: 1, range: 1, moveMs: 100_000)),
        }) with { Config = ItemFixtures.Game.Combat }).Events;

    private static int Count<T>(IReadOnlyList<BattleEvent> log, Func<T, bool> which) => log.OfType<T>().Count(which);

    private static int Swings(IReadOnlyList<BattleEvent> log) => Count<BasicAttackEvent>(log, a => a.UnitId == 1);

    private static int Heals(IReadOnlyList<BattleEvent> log, string source) =>
        Count<HealEvent>(log, h => h.SourceId == source);

    [Fact]
    public void The_second_weapon_follows_each_attack_with_its_own_blow()
    {
        var log = Fight(Hero(-500));

        Assert.Equal(Swings(log), Count<OffHandAttackEvent>(log, _ => true));
        var hits = log.OfType<DamageEvent>().Where(d => d.UnitId == 1 && d.T == 0).Select(d => d.Amount).ToList();
        Assert.Equal(2, hits.Count);
        // (1000 - 500) at half strength is about a quarter of the first blow.
        Assert.InRange(hits[1], hits[0] * 18 / 100, hits[0] * 32 / 100);
    }

    [Fact]
    public void It_does_not_swing_at_one_the_first_blow_killed()
    {
        var log = Fight(Hero(0), dummyHp: 10);

        Assert.Empty(log.OfType<OffHandAttackEvent>());
    }

    [Fact]
    public void A_weapons_trigger_answers_its_own_hand_and_a_rings_answers_both()
    {
        var log = Fight(Hero(
            0, Item("main", 1, OnHit(Mend)), Item("other", 2, OnHit(Mend)), Item("ring", 0, OnHit(Mend))));

        // Some swings miss, so the ring's count is the number of swings of either hand that landed.
        Assert.InRange(Heals(log, "item:main"), 1, Swings(log));
        Assert.InRange(Heals(log, "item:other"), 1, Swings(log));
        Assert.Equal(Heals(log, "item:main") + Heals(log, "item:other"), Heals(log, "item:ring"));
    }

    [Fact]
    public void Each_weapon_waits_on_its_own()
    {
        var log = Fight(Hero(0, Item("main", 1, OnHit(Mend, 600_000)), Item("other", 2, OnHit(Mend, 600_000))));

        Assert.Equal((1, 1), (Heals(log, "item:main"), Heals(log, "item:other")));
    }

    [Fact]
    public void A_skill_the_second_weapon_casts_is_as_strong_as_from_the_first()
    {
        var cast = new CastSkillEffect(ItemFixtures.Game.Skills.Single(s => s.Id == "burning-hands"), 3);
        int First(int hand) => Fight(Hero(-900, Item("blade", hand, OnHit(cast))))
            .OfType<DamageEvent>().First(d => d.SourceId == "item:blade/burning-hands").Amount;

        // One roll of the variance apart at most.
        Assert.InRange(First(2), First(1) * 8 / 10, First(1) * 12 / 10);
    }
}
