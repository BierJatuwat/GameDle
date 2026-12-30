using System.Text.Json;
using IdleRpg.Core;
using IdleRpg.Data;
using static IdleRpg.Tests.BattleSetup;
using Codes = IdleRpg.Core.BuildErrorCodes;

namespace IdleRpg.Tests;

public class ProgressionTests
{
    private static readonly ClassId Fighter = ClassId.Fighter;
    private static readonly ClassId Rogue = ClassId.Rogue;
    private static readonly ClassId Sorcerer = ClassId.Sorcerer;
    private static readonly ClassId Bard = ClassId.Bard;

    private static readonly GameData Data = GameData.Load(TestPaths.Data);

    // The whole tree, without effects, straight from the source table.
    private static readonly IReadOnlyList<SkillDef> Tree = LoadTree();

    private static readonly Progression Rules = new(Tree, Data.Combat.Progression, Data.ClassTiers);

    private static readonly BuildValidator Validator = new(Tree, Data.ClassTiers, Data.Combat);

    private static IReadOnlyList<SkillDef> LoadTree()
    {
        using var file = JsonDocument.Parse(File.ReadAllText(Path.Combine(TestPaths.Data, "skills-source.json")));
        return file.RootElement.EnumerateArray()
            .GroupBy(row => row.GetProperty("id").GetString()!)
            .Select(rows =>
            {
                var first = rows.First();
                var active = first.GetProperty("kind").GetString() == "active";
                var classes = rows.Select(row => new SkillClassDef(
                    new ClassId(row.GetProperty("class").GetString()!),
                    row.GetProperty("unlockLevel").GetInt32(),
                    row.GetProperty("requires").EnumerateArray().Select(r => new SkillRequirement(
                        r.TryGetProperty("skill", out var s) ? s.GetString() : null,
                        r.TryGetProperty("anyOfUnlockLevel", out var a) ? a.GetInt32() : null,
                        r.GetProperty("level").GetInt32())).ToList())).ToList();
                return new SkillDef(
                    rows.Key, first.GetProperty("name").GetString()!,
                    active ? SkillKind.Active : SkillKind.Passive, classes,
                    first.GetProperty("maxLevel").GetInt32(), null, null, Array.Empty<string>(),
                    0, 0, false, null, Array.Empty<EffectDef>());
            })
            .ToList();
    }

    private static SkillDef Skill(string id) => Tree.Single(s => s.Id == id);

    private static CharacterBuild Build(ClassId[] history, params SpentPoint[] spent) =>
        new("b", history, Array.Empty<SkillLevel>(), Array.Empty<LoadoutEntry>()) { SpentPoints = spent };

    private static ClassId[] Of(ClassId id, int levels, params ClassId[] then) =>
        Enumerable.Repeat(id, levels).Concat(then).ToArray();

    private static string[] CodesOf(CharacterBuild build) =>
        Validator.Validate(build).Select(e => e.Code).ToArray();

    [Theory]
    [InlineData(1, 0, "burning-hands", 5)]
    [InlineData(2, 1, "sleep", 15)]
    [InlineData(2, 1, "burning-hands", 10)]
    [InlineData(3, 1, "hypnotic-pattern", 5)]
    [InlineData(5, 5, "hold-monster", 10)]
    [InlineData(2, 1, "fireball", 0)]
    public void Cap_examples(int sorcerer, int bard, string skill, int cap)
    {
        var history = Of(Sorcerer, sorcerer).Concat(Of(Bard, bard)).ToArray();
        Assert.Equal(cap, Rules.Cap(Build(history), Skill(skill)));
    }

    [Fact]
    public void A_class_the_game_does_not_have_is_UNKNOWN_CLASS()
    {
        var build = BuildJson.Read("""{ "classHistory": ["Wizard"], "loadout": [] }""");

        Assert.Equal(new[] { Codes.UnknownClass }, CodesOf(build));
        Assert.Contains("Wizard", Validator.Validate(build)[0].Message);
    }

    [Fact]
    public void Rogue_points_cannot_go_into_Burning_Hands()
    {
        var build = Build(new[] { Rogue, Sorcerer }, new SpentPoint("burning-hands", Rogue, 1));

        Assert.Equal(new[] { Codes.WrongClassPoints }, CodesOf(build));
    }

    [Fact]
    public void Order_of_finished_classes_does_not_change_caps_or_points()
    {
        var first = Build(Of(Rogue, 4, Sorcerer));
        var last = Build(new[] { Sorcerer }.Concat(Of(Rogue, 4)).ToArray());

        Assert.All(Tree, s => Assert.Equal(Rules.Cap(first, s), Rules.Cap(last, s)));
        foreach (var id in Data.ClassStats.Order)
        {
            Assert.Equal(Rules.PointsFor(first, id), Rules.PointsFor(last, id));
        }

        Assert.Equal((80, 20), (Rules.PointsFor(first, Rogue), Rules.PointsFor(first, Sorcerer)));
    }

    [Fact]
    public void Points_count_the_job_level_of_the_current_class_only()
    {
        var build = Build(new[] { Rogue, Rogue, Bard }) with { CurrentJobLevel = 7 };

        Assert.Equal((40, 7, 0), (Rules.PointsFor(build, Rogue), Rules.PointsFor(build, Bard), Rules.PointsFor(build, Fighter)));
    }

    [Fact]
    public void Tiers_follow_the_class_level()
    {
        Assert.Equal(
            new[] { 1, 1, 2, 2, 3, 3, 4, 4, 4, 5 },
            Enumerable.Range(1, 10).Select(n => Rules.Tier(Build(Of(Fighter, n)), Fighter)));
    }

    [Fact]
    public void Every_problem_is_reported_with_its_code()
    {
        var build = Build(
            Of(Sorcerer, 11),
            new SpentPoint("fireball", Sorcerer, 500),
            new SpentPoint("nothing", Sorcerer, 1)) with
        {
            CurrentJobLevel = 21,
            Loadout = Enumerable.Repeat(new LoadoutEntry("burning-hands"), 7).ToList(),
            Subclasses = new Dictionary<ClassId, IReadOnlyList<string>> { [Bard] = new[] { "x" } },
            GaugeUses = new[] { new GaugeUseChoice("freeAttack") },
        };

        var codes = CodesOf(build);

        foreach (var code in new[]
        {
            Codes.TotalLevelExceeded, Codes.InvalidJobLevel, Codes.PointsExceeded, Codes.PrereqNotMet,
            Codes.UnknownSkill, Codes.AboveCap, Codes.TooManyActive, Codes.NotEquippable,
            Codes.SubclassNotAvailable, Codes.GaugeUseNotAvailable,
        })
        {
            Assert.Contains(code, codes);
        }
    }

    [Fact]
    public void A_skill_above_the_class_level_is_NOT_UNLOCKED()
    {
        var build = Build(new[] { Sorcerer }, new SpentPoint("fireball", Sorcerer, 1));

        Assert.Equal(new[] { Codes.NotUnlocked }, CodesOf(build));
    }

    [Theory]
    [InlineData(3, 1, true)]
    [InlineData(2, 1, false)]
    [InlineData(7, 2, true)]
    [InlineData(7, 3, false)]
    [InlineData(5, 2, false)]
    public void Subclasses_open_at_tier_2_and_4(int levels, int count, bool allowed)
    {
        var build = Build(Of(Fighter, levels)) with
        {
            Subclasses = new Dictionary<ClassId, IReadOnlyList<string>>
            {
                [Fighter] = Enumerable.Range(0, count).Select(i => "sub" + i).ToList(),
            },
        };

        Assert.Equal(allowed ? Array.Empty<string>() : new[] { Codes.SubclassNotAvailable }, CodesOf(build));
    }

    [Fact]
    public void Tier_2_awake_needs_a_choice_from_level_11()
    {
        var validator = new BuildValidator(Data.Skills, Data.ClassTiers, Data.Combat);
        var build = Build(Of(Sorcerer, 3), new SpentPoint("burning-hands", Sorcerer, 11)) with
        {
            Loadout = new[] { new LoadoutEntry("burning-hands") },
        };

        Assert.Equal(Codes.AwakeChoiceMissing, Assert.Single(validator.Validate(build)).Code);
        Assert.Empty(validator.Validate(build with { AwakeChoices = Choice(1) }));
        Assert.Equal(
            Codes.AwakeChoiceInvalid,
            Assert.Single(validator.Validate(build with { AwakeChoices = Choice(2) })).Code);

        static Dictionary<string, int> Choice(int value) => new() { ["burning-hands"] = value };
    }

    [Fact]
    public void Learnable_skills_follow_unlocks_prerequisites_caps_and_free_points()
    {
        var build = Build(new[] { Sorcerer, Sorcerer }, new SpentPoint("burning-hands", Sorcerer, 3));

        var now = Rules.LearnableNow(build);

        Assert.Contains(new Learnable("magic-missile", Sorcerer), now);
        Assert.Contains(new Learnable("burning-hands", Sorcerer), now);
        Assert.DoesNotContain(now, l => l.SkillId == "fireball");
        Assert.All(now, l => Assert.Equal(Sorcerer, l.From));
        Assert.Empty(Rules.LearnableNow(build with { SpentPoints = new[] { new SpentPoint("sleep", Sorcerer, 40) } }));
    }

    [Fact]
    public void A_build_survives_the_trip_to_json_and_back()
    {
        var json = BuildJson.Write(BuildJson.Read("""
            {
              "classHistory": ["Sorcerer", "Sorcerer", "Bard"],
              "currentJobLevel": 20,
              "spentPoints": [{ "skill": "sleep", "from": "Bard", "points": 3 }],
              "awakeChoices": { "sleep": 0 },
              "subclasses": { "Sorcerer": [], "Bard": [] },
              "gaugeUses": ["empowered"],
              "loadout": ["sleep"],
              "conditions": { "sleep": { "targetLacksStatus": "death-mark", "mpAboveBp": 2000 } },
              "behavior": "keepDistance",
              "startCell": { "col": 3, "row": 0 }
            }
            """));

        var build = BuildJson.Read(json);

        Assert.Equal(json, BuildJson.Write(build));
        Assert.Equal(new[] { Sorcerer, Sorcerer, Bard }, build.ClassLevels);
        Assert.Equal(3, build.LevelOf("sleep"));
        Assert.Equal(StatusId.DeathMark, build.Loadout[0].Conditions!.TargetLacksStatus);
        Assert.Equal((3, 0), (build.StartCell!.Value.Col, build.StartCell.Value.Row));
        Assert.Throws<GameDataException>(() => BuildJson.Read("""{ "classHistory": [], "loadout": [], "extra": 1 }"""));
    }

    [Theory]
    [InlineData(0, 100)]
    [InlineData(5, 110)]
    public void Prerequisite_levels_strengthen_damage_and_healing(int points, int expected)
    {
        SkillDef Active(string id, SkillCategory category, Affects affects, EffectDef effect, string? requires) =>
            new(
                id, id, SkillKind.Active,
                new[]
                {
                    new SkillClassDef(
                        Fighter, 1,
                        requires is null
                            ? Array.Empty<SkillRequirement>()
                            : new[] { new SkillRequirement(requires, null, 3) }),
                },
                20, category, NoteType.Attack, new[] { SkillTag.Physical }, 1000, 0, false,
                new TargetingDef(affects == Affects.Self ? 0 : 1, new ShapeDef(ShapeType.Single), affects, false),
                new[] { effect });

        var flat = new ScaledValue(10000, 0);
        var skills = new[]
        {
            Active("root", SkillCategory.SingleDamage, Affects.Enemies,
                new DamageEffect(AtkType.P, flat, 1, 0, false, null, false), null),
            Active("strike", SkillCategory.SingleDamage, Affects.Enemies,
                new DamageEffect(AtkType.P, flat, 1, 0, false, null, false), "root"),
            Active("mend", SkillCategory.Heal, Affects.Self, new HealEffect(AtkType.P, flat), "root"),
        };
        var factory = new UnitFactory(
            skills, Data.ClassStats, Data.ClassTiers, Data.Combat, new BaseStatCalculator(Data.ClassStats));
        var levels = new[] { "root", "strike", "mend" }
            .Select(id => new SkillLevel(id, id == "root" ? points : 1)).Where(s => s.Level > 0).ToList();
        // Without the root there is nothing to require, so the rule is dropped for that case.
        if (points == 0)
        {
            skills[1] = skills[1] with { Classes = skills[0].Classes };
            skills[2] = skills[2] with { Classes = skills[0].Classes };
        }

        var build = new CharacterBuild(
            "b", new[] { Fighter }, levels, new[] { new LoadoutEntry("mend"), new LoadoutEntry("strike") })
        {
            GaugeUses = Array.Empty<GaugeUseChoice>(),
        };
        var spec = factory.Create(build, At(3, 3));
        var hero = spec with
        {
            Stats = spec.Stats with { PAtk = 100, AccuracyBp = 10000, CritChanceBp = 0 },
            StartHp = 1,
        };
        var exact = Config with { VarianceMinBp = 10000, VarianceMaxBp = 10000, HitMaxBp = 10000 };

        var events = BattleEngine.Run(
            Input(new[] { hero, Enemy(At(3, 4), Stats(hp: 1000, atk: 1)) }) with { Config = exact }).Events;

        Assert.Equal(expected, events.OfType<HealEvent>().First().Amount);
        Assert.Equal(expected, events.OfType<DamageEvent>().First(d => d.SourceId == "strike").Amount);
    }
}
