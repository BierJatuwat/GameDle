using System.Text.Json;
using IdleRpg.Core;
using IdleRpg.Data;
using static IdleRpg.Tests.BattleSetup;

namespace IdleRpg.Tests;

/// <summary>The weapons and off-hand items of task 32: every row of every one does something.</summary>
public class ItemWeaponContentTests
{
    private static readonly GameData Game = GameData.Load(TestPaths.GameData);

    private static readonly string[] Added =
    {
        "moonshade-dagger", "veteran-sword", "mage-sword", "warbreaker-greatsword", "headsman-greatsword",
        "vanguard-spear", "gale-spear", "smith-hammer", "judgement-hammer", "saint-scepter", "plague-scepter",
        "apprentice-wand", "slumber-wand", "blaze-staff", "warden-staff", "hunter-bow", "moon-bow", "ashen-tome",
        "wanderer-lute",
    };

    public static IEnumerable<object[]> Items => Added.Select(id => new object[] { id });

    private static UnitFactory Factory => new(
        Game.Skills, Game.ClassStats, Game.ClassTiers, Game.Combat, new BaseStatCalculator(Game.ClassStats),
        Game.Companions, Game.Stats, Game.Weapons);

    private static int Need(ItemDef item, StatId stat) => item.Requires.TryGetValue(stat, out var need) ? need : 0;

    // A character with nothing learned but what a test asks for, wearing the item with the rows given.
    private static (CharacterBuild Build, Outfit Outfit) Wear(
        ItemDef item, IReadOnlyList<ItemRowDef> rows, ClassId? classId = null, params SkillLevel[] learned)
    {
        var slot = Game.Items.Slots.Single(s => s.Id == item.Slot);
        var build = new CharacterBuild(
            "w", Enumerable.Repeat(classId ?? ClassId.Fighter, 10).ToList(), learned, Array.Empty<LoadoutEntry>())
        {
            CharacterLevel = 100,
            Stats = new StatAllocation(
                Need(item, StatId.Str), Need(item, StatId.Agi), Need(item, StatId.Vit),
                Need(item, StatId.Int), Need(item, StatId.Dex), Need(item, StatId.Luk)),
            Equipment = new Dictionary<string, ItemInstance>
            {
                [slot.Key(0)] = new ItemInstance(item.Id, item.Id)
                {
                    Tier = rows.Count,
                    Base = item.Base.Select(_ => 0).ToList(),
                    Rows = rows.Select(r => new ItemRowRoll(r.Id, ItemInstance.Positions - 1)).ToList(),
                },
            },
        };
        return (build, Wearing.Of(Game.Items, build, Game.Skills));
    }

    [Theory]
    [MemberData(nameof(Items))]
    public void It_is_a_common_item_of_four_normal_and_two_rare_rows(string id)
    {
        var item = Game.Items.Find(id)!;

        Assert.Equal("common", item.Kind);
        Assert.Equal(4, item.Rows.Count(r => r.Group == "normal"));
        Assert.Equal(2, item.Rows.Count(r => r.Group == "rare"));
        Assert.NotEqual("", item.Description);
    }

    [Theory]
    [MemberData(nameof(Items))]
    public void Each_row_but_a_trigger_changes_the_character(string id)
    {
        var item = Game.Items.Find(id)!;
        foreach (var row in item.Rows.Where(r => r.Effect is not ItemTrigger))
        {
            // A bonus picked by tags needs something learned to raise.
            var learned = row.Effect is SkillLevelBonus { Skills.SkillId: null } tagged
                ? Game.Skills.Where(s => s.Kind == SkillKind.Active
                        && EquipmentRules.Selects(Game.Combat.Tags, tagged.Skills, s))
                    .Take(1).Select(s => new SkillLevel(s.Id, 1)).ToArray()
                : Array.Empty<SkillLevel>();
            var (build, bare) = Wear(item, Array.Empty<ItemRowDef>(), ClassId.Fighter, learned);
            var (rolled, worn) = Wear(item, new[] { row }, ClassId.Fighter, learned);
            Assert.Empty(worn.Problems);

            if (row.Effect is SkillLevelBonus bonus)
            {
                var skill = Game.Skills.Single(s => s.Id == (bonus.Skills.SkillId ?? learned[0].SkillId));
                Assert.True(EquipmentRules.LevelBonus(Game.Combat.Tags, worn.Effects, rolled, skill) > 0, row.Id);
            }
            else if (row.Effect is CapacityGrant)
            {
                Assert.True(EquipmentRules.Capacity(worn.Effects) > EquipmentRules.Capacity(bare.Effects), row.Id);
            }
            else
            {
                Assert.True(
                    Written(Factory.Create(build, At(3, 3), bare.Effects))
                        != Written(Factory.Create(rolled, At(3, 3), worn.Effects)),
                    $"{id}: row '{row.Id}' changes nothing");
            }
        }
    }

    private static string Written(UnitSpec spec) => JsonSerializer.Serialize(new
    {
        spec.Stats,
        Skills = spec.Skills.Select(s => new
        {
            s.Def.Id, s.Level,
            Effects = s.Def.Effects.Select(e => JsonSerializer.Serialize(e, e.GetType())),
        }),
    });

    // Every effect a weapon sets off, with the chance taken out so that the first chance it gets is enough.
    [Theory]
    [MemberData(nameof(Items))]
    public void Its_triggered_skill_goes_out_in_a_fight(string id)
    {
        var item = Game.Items.Find(id)!;
        foreach (var row in item.Rows.Where(r => r.Effect is ItemTrigger))
        {
            var trigger = ((ItemTrigger)row.Effect).Trigger;
            var cast = trigger.Effects.OfType<CastSkillEffect>().Single();
            var held = new EquippedSkill(
                new SkillDef(
                    "item:" + id, id, SkillKind.Passive, Array.Empty<SkillClassDef>(), 1, null, null,
                    new[] { "spell", "untyped" }, 0, 0, false, null, new EffectDef[] { trigger with { ChanceBp = 0 } }),
                1);

            Assert.Contains($"item:{id}/{cast.Skill.Id}", Fight(held));
        }
    }

    private static EquippedSkill Learned(string id) => new(Game.Skills.Single(s => s.Id == id), 1);

    // A long fight in which each of the things a trigger waits for happens: hits and crits, a cast of a
    // spell, a heal and a buff, a slow put on an enemy, blows taken and dodged, and kills.
    private static string Fight(EquippedSkill held)
    {
        var slows = new EquippedSkill(
            new SkillDef(
                "test-slow", "slow", SkillKind.Active,
                Array.Empty<SkillClassDef>(), 1, SkillCategory.Control, null, new[] { "spell", "untyped" }, 3000, 0,
                false, Game.Skills.Single(s => s.Id == "magic-missile").Targeting,
                new EffectDef[] { new StatusEffect(StatusId.Slow, 2000, 3000, new ScaledValue(10000, 0)) }),
            1);
        var hero = Player(At(2, 3), Stats(hp: 100_000, atk: 300, moveMs: 300, evasionBp: 5000, accuracyBp: 100_000)) with
        {
            StartHp = 50_000,
            Skills = new[] { held, slows, Learned("magic-missile"), Learned("cure-wounds"), Learned("heroism") },
        };
        var units = new List<UnitSpec>
        {
            hero,
            Enemy(At(3, 3), Stats(hp: 100_000, atk: 50, intervalMs: 500)),
        };
        units.AddRange(new[] { At(1, 3), At(2, 2), At(2, 4), At(3, 2), At(3, 4), At(1, 2), At(1, 4), At(4, 3) }
            .Select(cell => Enemy(cell, Stats(hp: 200, atk: 50, intervalMs: 500))));
        var result = BattleEngine.Run(Input(units) with { Config = Game.Combat });
        return EventLogSerializer.Serialize(result.Events);
    }

    [Fact]
    public void A_buff_lasts_longer_with_the_lute()
    {
        var lute = Game.Items.Find("wanderer-lute")!;
        var row = lute.Rows.Single(r => r.Effect is ModifierBonus { Stat: "buffDurationBp" });
        int Lasts(IReadOnlyList<ItemRowDef> rows)
        {
            var (build, outfit) = Wear(lute, rows);
            var spec = Factory.Create(build, At(2, 3), outfit.Effects);
            var hero = spec with { Skills = spec.Skills.Append(Learned("heroism")).ToList() };
            var units = new[] { hero, Enemy(At(5, 3), Stats(hp: 100_000, atk: 1)) };
            return BattleEngine.Run(Input(units) with { Config = Game.Combat }).Events
                .OfType<ModifierApplyEvent>().First(e => e.SourceId == "heroism").DurationMs;
        }

        Assert.True(Lasts(new[] { row }) > Lasts(Array.Empty<ItemRowDef>()));
    }

    // Only a swing is a basic attack: a skill of one's own is not one, and a swing that strikes several
    // still happens once.
    [Theory]
    [InlineData("cleave", false)]
    [InlineData(null, true)]
    public void A_basic_attack_trigger_answers_swings_and_nothing_else(string? skill, bool sweeping)
    {
        var onHit = new TriggerEffect("hit", new EffectDef[] { new HealEffect(null, new ScaledValue(10, 0)) }, null, 0)
        {
            Filter = new TagFilterDef(new[] { "source:basic" }, Array.Empty<string>(), Array.Empty<string>()),
            IgnoresProc = true,
            OncePerAction = true,
        };
        var held = new EquippedSkill(
            new SkillDef(
                "item:probe", "probe", SkillKind.Passive, Array.Empty<SkillClassDef>(), 1, null, null,
                new[] { "spell", "untyped" }, 0, 0, false, null, new EffectDef[] { onHit }),
            1);
        var hero = Player(At(2, 3), Stats(hp: 100_000, atk: 100, moveMs: 100_000, accuracyBp: 100_000)) with
        {
            StartHp = 50_000,
            Skills = skill is null ? new[] { held } : new[] { held, Learned(skill) },
            BasicPattern = sweeping ? new AttackPattern(PatternType.Sweep, 5000) : null,
        };
        var units = new[] { At(3, 3), At(3, 2), At(3, 4) }
            .Select(cell => Enemy(cell, Stats(hp: 100_000, atk: 1, moveMs: 100_000)))
            .Prepend(hero).ToList();

        var log = BattleEngine.Run(Input(units) with { Config = Game.Combat }).Events;

        var swings = log.OfType<BasicAttackEvent>().Where(a => a.UnitId == 1).Select(a => a.T).ToList();
        var answered = log.OfType<HealEvent>().Where(h => h.SourceId == "item:probe").Select(h => h.T).ToList();
        Assert.NotEmpty(answered);
        Assert.All(answered, t => Assert.Contains(t, swings));
        Assert.Equal(answered.Count, answered.Distinct().Count());
        if (skill != null)
        {
            Assert.Contains(log.OfType<DamageEvent>(), d => d.SourceId == skill);
        }
    }
}
