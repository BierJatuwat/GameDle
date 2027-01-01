using System.Text.Json;
using System.Text.RegularExpressions;
using IdleRpg.Core;
using IdleRpg.Data;
using IdleRpg.Web;
using static IdleRpg.Tests.TierSetup;

namespace IdleRpg.Tests;

/// <summary>Task 18: what the build editor is told, and fighting with what it made.</summary>
public class BuildEditorTests
{
    private static readonly BuildAdvisor Advisor = new(Game);

    private static CharacterBuild Empty(params (ClassId Class, int Levels)[] classes) =>
        new("mine", classes.SelectMany(c => Enumerable.Repeat(c.Class, c.Levels)).ToList(),
            Array.Empty<SkillLevel>(), Array.Empty<LoadoutEntry>())
        {
            SpentPoints = Array.Empty<SpentPoint>(),
        };

    private static CharacterBuild Buy(CharacterBuild build, string skill, ClassId from, int points) =>
        build with { SpentPoints = build.SpentPoints!.Append(new SpentPoint(skill, from, points)).ToList() };

    // Presses + wherever the editor allows it until nothing is left to buy.
    private static CharacterBuild SpendEverything(CharacterBuild build)
    {
        while (true)
        {
            var report = Advisor.Check(build);
            var next = report.Skills
                .SelectMany(s => s.Add.Where(a => a.Blocked is null).Select(a => (s.Id, a.From)))
                .FirstOrDefault();
            if (next.Id is null)
            {
                return build;
            }

            build = Buy(build, next.Id, next.From, 1);
        }
    }

    private static BattleService Service() => new(Game, Array.Empty<NamedBuild>());

    private static JsonElement Json(CharacterBuild build) =>
        JsonDocument.Parse(BuildJson.Write(build)).RootElement.Clone();

    [Fact]
    public void A_full_Rogue_7_Bard_3_can_be_built_and_can_fight()
    {
        var build = SpendEverything(Empty((ClassId.Rogue, 7), (ClassId.Bard, 3)));
        var report = Advisor.Check(build);
        var missing = report.Errors.Select(e => e.Code).Distinct().ToList();
        Assert.All(missing, code => Assert.Contains(code, new[]
        {
            BuildErrorCodes.AwakeChoiceMissing, BuildErrorCodes.ElementMissing,
        }));
        Assert.All(report.Classes, c => Assert.Equal(c.Points, c.Spent));
        Assert.Equal(new[] { 140, 60 }, report.Classes.Select(c => c.Points));

        build = build with
        {
            // Six top-rank skills need the capacity of a high character level.
            CharacterLevel = 100,
            AwakeChoices = report.Skills.Where(s => s.AwakeOpen).ToDictionary(s => s.Id, _ => 0),
            Loadout = report.Skills
                .Where(s => s.Level > 0 && Game.Skills.Single(d => d.Id == s.Id).Kind == SkillKind.Active)
                .Take(6).Select(s => new LoadoutEntry(s.Id)).ToList(),
        };
        Assert.Empty(Advisor.Check(build).Errors);

        var response = Service().Run(new BattleRequest(null, 1, "squad", 1, Json(build)), out var problem);

        Assert.Null(problem);
        Assert.Equal("victory", response!.Outcome);
    }

    [Fact]
    public void Taking_points_from_a_prerequisite_warns_on_what_needed_it()
    {
        var needs = Game.Skills.First(s => s.Classes[0].Class == ClassId.Fighter
            && s.Classes[0].Requires.Any(r => r.SkillId is not null));
        var first = needs.Classes[0].Requires.First(r => r.SkillId is not null).SkillId!;
        // Tier 1 is paid for by other skills first, so that only the prerequisite is in question (task 52).
        var build = Game.Skills
            .Where(s => s.Id != first && s.Classes[0].Class == ClassId.Fighter && s.Classes[0].UnlockLevel == 1)
            .Take(4)
            .Aggregate(Empty((ClassId.Fighter, 7)), (b, s) => Buy(b, s.Id, ClassId.Fighter, 5));
        build = Buy(build, first, ClassId.Fighter, 3);
        build = Buy(build, needs.Id, ClassId.Fighter, 1);
        Assert.DoesNotContain(Advisor.Check(build).Errors, e => e.SkillId == needs.Id);

        var less = build with
        {
            SpentPoints = build.SpentPoints!.Select(p => p.SkillId == first ? p with { Points = 2 } : p).ToList(),
        };
        var report = Advisor.Check(less);

        Assert.Contains(report.Errors, e => e.SkillId == needs.Id && e.Code == BuildErrorCodes.PrereqNotMet);
        // It is still there with its points, only flagged.
        Assert.Equal(1, report.Skills.Single(s => s.Id == needs.Id).Level);
    }

    [Fact]
    public void The_editor_is_told_the_pool_and_what_each_rank_costs()
    {
        var build = Buy(Empty((ClassId.Sorcerer, 4)), "burning-hands", ClassId.Sorcerer, 8) with
        {
            Loadout = new[] { new LoadoutEntry("burning-hands") { Rank = 0 } },
        };

        var report = Advisor.Check(build);
        var card = report.Skills.Single(s => s.Id == "burning-hands").Capacity;

        Assert.Equal(new CapacityReport(50, 8, new CapacityPool(50, 0, 0, 0)), report.Capacity);
        Assert.Equal(0, card.Chosen);
        Assert.Equal(new[] { 8, 10, 12, 14 }, card.Ranks.Select(r => r.Cost));
        Assert.Equal(new[] { true, true, false, false }, card.Ranks.Select(r => r.Open));
        Assert.Equal(new[] { 5, 8 }, card.Ranks.Take(2).Select(r => r.Level));
    }

    [Fact]
    public void Removing_a_class_keeps_its_skills_and_warns()
    {
        var build = Buy(Empty((ClassId.Fighter, 1), (ClassId.Rogue, 1)), "backstab", ClassId.Rogue, 1);
        var fighterOnly = build with { ClassLevels = new[] { ClassId.Fighter } };

        var report = Advisor.Check(fighterOnly);

        Assert.Contains(report.Errors, e => e.SkillId == "backstab");
        Assert.Equal(1, report.Skills.Single(s => s.Id == "backstab").Level);
        Assert.Null(Service().Run(new BattleRequest(null, 1, "squad", 1, Json(fighterOnly)), out var problem));
        Assert.Contains("NOT_UNLOCKED", problem);
    }

    [Fact]
    public void The_editor_says_why_a_point_cannot_be_added()
    {
        var report = Advisor.Check(Empty((ClassId.Sorcerer, 1)) with { CurrentJobLevel = 1 });
        var open = report.Skills.Single(s => s.Id == "burning-hands");
        var locked = report.Skills.Single(s => s.Id == "fireball");

        Assert.Null(open.Add.Single().Blocked);
        Assert.Equal((5, 0), (open.Cap, open.Level));
        Assert.Null(open.Now);
        Assert.NotNull(open.Next);
        Assert.NotNull(locked.Add.Single().Blocked);

        var spent = Advisor.Check(Buy(
            Empty((ClassId.Sorcerer, 1)) with { CurrentJobLevel = 1 }, "burning-hands", ClassId.Sorcerer, 1));
        Assert.Contains("points spent", spent.Skills.Single(s => s.Id == "burning-hands").Add.Single().Blocked);
    }

    [Fact]
    public void The_page_gets_class_names_as_the_build_spells_them()
    {
        var report = JsonSerializer.Serialize(Advisor.Check(Empty((ClassId.Fighter, 1))), Editor.Options);

        Assert.Contains("\"id\":\"Fighter\"", report);
        Assert.Contains("\"from\":\"Fighter\"", report);
    }

    [Fact]
    public void A_saved_build_loads_as_the_same_build()
    {
        var build = Buy(Empty((ClassId.Fighter, 5), (ClassId.Bard, 3)), "power-strike", ClassId.Fighter, 7) with
        {
            CurrentJobLevel = 13,
            Loadout = new[] { new LoadoutEntry("power-strike", new SkillConditions { TargetHpBelowBp = 5000 }) },
            Subclasses = new Dictionary<ClassId, IReadOnlyList<string>>
            {
                [ClassId.Fighter] = new[] { "champion" },
            },
            GaugeUses = new[] { new GaugeUseChoice("champion"), new GaugeUseChoice("freeAttack") },
            Behavior = Behavior.Flanker,
            StartCell = HexCell.FromOffset(2, 0),
            Companion = new CompanionChoice("helper", new[] { "cheer" }, HexCell.FromOffset(1, 1)),
            AwakeChoices = new Dictionary<string, int> { ["power-strike"] = 1 },
        };

        var saved = Advisor.Check(build).Json.ToJsonString();
        var loaded = BuildJson.Read(saved);

        Assert.Equal(BuildJson.Write(build), BuildJson.Write(loaded));
        Assert.Equal(saved, Advisor.Check(loaded).Json.ToJsonString());
    }

    [Theory]
    [InlineData(3, 4, BuildErrorCodes.StartCellInvalid)]
    [InlineData(1, 1, BuildErrorCodes.CompanionCellInvalid)]
    public void Start_cells_are_checked(int col, int row, string code)
    {
        var build = Empty((ClassId.Fighter, 1)) with
        {
            StartCell = HexCell.FromOffset(col, row),
            Companion = new CompanionChoice("helper", Array.Empty<string>(), HexCell.FromOffset(1, 1)),
        };

        Assert.Contains(Advisor.Check(build).Errors, e => e.Code == code);
    }

    [Fact]
    public void Every_skill_has_words_for_everything_it_does_at_every_level()
    {
        // Names of handlers, traits and stats as the data spells them; text that still has one was not put in words.
        var raw = new Regex(
            "[a-z]+Bp\\b|OnKill|Effect\\b|\\b(intercept|randomHits|rupture|plague|timeStop|revivify|massHeal|shieldPerHit|"
            + "grandFinale|randomStatus|powerStun|wordKill|cutMaxHp|resetCooldowns|lowHpRegen|guide|pullInstead|"
            + "followsCaster|castAtStart|glowNote|shieldToHeal|startHidden|spreadHits|piercesShields)\\b");
        var levels = Game.Combat.Progression.AwakeLevels;
        foreach (var skill in Game.Skills)
        {
            var choices = skill.Awakes.FirstOrDefault(a => a.Choices.Count > 0)?.Choices.Count ?? 1;
            for (var choice = 0; choice < choices; choice++)
            {
                for (var level = 1; level <= skill.MaxLevel; level++)
                {
                    var text = SkillText.Describe(Awakening.Apply(skill, level, choice, levels), level);
                    Assert.True(text.Length > 0 && !raw.IsMatch(text), $"{skill.Id} Lv{level}: {text}");
                }
            }
        }
    }
}
