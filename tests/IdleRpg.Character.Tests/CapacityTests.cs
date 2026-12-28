using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Tests;

public class CapacityTests
{
    private static readonly GameData Data = GameData.Load(TestPaths.GameData);

    private static readonly CapacityConfig Rules = Data.Capacity;

    private static SkillDef Skill(string id) => Data.Skills.Single(s => s.Id == id);

    private static CharacterBuild Build(
        StatAllocation? stats = null, params (string Id, int Level)[] skills) =>
        new(
            "tester", Enumerable.Repeat(ClassId.Sorcerer, 10).ToList(),
            skills.Select(s => new SkillLevel(s.Id, s.Level)).ToList(), Array.Empty<LoadoutEntry>())
        {
            Stats = stats ?? StatAllocation.None,
        };

    private static CapacityLine Line(CharacterBuild build, string id, int rank) =>
        CapacityRules.Line(Rules, Data.Skills, build, Skill(id), rank);

    [Theory]
    [InlineData(1, 50)]
    [InlineData(10, 55)]
    [InlineData(11, 55)]
    [InlineData(80, 90)]
    [InlineData(100, 100)]
    public void The_pool_grows_with_character_level(int level, int pool) =>
        Assert.Equal(pool, CapacityRules.Pool(Rules, Data.Skills, Build() with { CharacterLevel = level }).Total);

    [Theory]
    [InlineData(0, 0)]
    [InlineData(3, 0)]
    [InlineData(4, 1)]
    [InlineData(70, 17)]
    public void Int_adds_a_quarter_of_a_point_to_the_pool_rounded_down_once(int points, int added)
    {
        var build = Build(new StatAllocation(Int: points)) with { CharacterLevel = 10 };

        var pool = CapacityRules.Pool(Rules, Data.Skills, build);

        Assert.Equal(added, pool.FromInt);
        Assert.Equal(55 + added, pool.Total);
    }

    [Fact]
    public void Font_of_magic_adds_one_to_the_pool_per_level()
    {
        var build = Build(skills: ("font-of-magic", 5)) with { CharacterLevel = 10 };

        Assert.Equal(new CapacityPool(50, 5, 0, 5), CapacityRules.Pool(Rules, Data.Skills, build));
    }

    [Fact]
    public void Ranks_cost_more_and_a_late_skill_costs_more_than_a_fully_upcast_early_one()
    {
        var build = Build();

        Assert.Equal(new[] { 8, 10, 12, 14 }, Enumerable.Range(0, 4).Select(r => Line(build, "burning-hands", r).Cost));
        Assert.Equal(16, Line(build, "fireball", 0).Cost);
        Assert.True(Line(build, "fireball", 0).Cost > Line(build, "burning-hands", 3).Cost);
    }

    [Fact]
    public void Jack_of_All_Trades_discounts_only_skills_outside_the_Bard_tree()
    {
        var bard = Build(skills: ("jack-of-all-trades", 5));
        var outside = Data.Skills.First(s => s.Capacity > 0 && s.Classes.All(c => c.Class != ClassId.Bard));
        var inside = Data.Skills.First(s => s.Capacity > 0 && s.Classes.Any(c => c.Class == ClassId.Bard));

        Assert.Equal(2000, Line(bard, outside.Id, 0).DiscountBp);
        Assert.Equal(0, Line(bard, inside.Id, 0).DiscountBp);
    }

    [Fact]
    public void Str_discounts_physical_skills_from_class_level_5_and_Int_discounts_nothing()
    {
        var build = Build(new StatAllocation(Str: 40, Int: 80));
        var physical = Data.Skills.First(s => s.Capacity > 0 && s.Tags.Contains(SkillTag.Physical)
            && s.Classes.Min(c => c.UnlockLevel) >= 5);
        var spell = Data.Skills.First(s => s.Capacity > 0 && s.Tags.Contains(SkillTag.Spell)
            && s.Classes.Min(c => c.UnlockLevel) >= 5);

        Assert.Equal(1000, Line(build, physical.Id, 0).DiscountBp);
        Assert.Equal(0, Line(build, spell.Id, 0).DiscountBp);
        Assert.Equal(0, Line(build, "burning-hands", 0).DiscountBp);
    }

    [Fact]
    public void Discounts_add_then_stop_at_the_cap_and_the_cost_rounds_up()
    {
        var both = Build(new StatAllocation(Str: 80), ("jack-of-all-trades", 5));
        var physical = Data.Skills.First(s => s.Capacity > 0 && s.Tags.Contains(SkillTag.Physical)
            && s.Classes.All(c => c.Class != ClassId.Bard) && s.Classes.Min(c => c.UnlockLevel) >= 5);

        var capped = Line(both, physical.Id, 0);
        var more = Line(both with { Stats = new StatAllocation(Str: 1000) }, physical.Id, 0);

        Assert.Equal(4000, capped.DiscountBp);
        Assert.Equal(4000, more.DiscountBp);
        // 8 less 4% is 7.68.
        Assert.Equal(8, Line(Build(skills: ("jack-of-all-trades", 1)), "burning-hands", 0).Cost);
    }

    [Fact]
    public void A_passive_counts_whatever_the_data_says_it_costs()
    {
        var passive = Data.Skills.First(s => s.Kind == SkillKind.Passive
            && s.Classes.Any(c => c.Class == ClassId.Sorcerer));
        var build = Build(skills: (passive.Id, 1));
        var changed = Data.Skills.Select(s => s.Id == passive.Id ? s with { Capacity = 5 } : s).ToList();
        var levels = Data.Combat.Progression.AwakeLevels;

        Assert.Equal(0, CapacityRules.Use(Rules, Data.Skills, levels, build).Used);
        Assert.Equal(5, CapacityRules.Use(Rules, changed, levels, build).Used);
    }

    [Fact]
    public void Going_over_the_pool_is_reported_and_changes_nothing()
    {
        var ids = new[] { "burning-hands", "fireball" };
        var big = Data.Skills.Where(s => s.Kind == SkillKind.Active && s.Classes.Any(c => c.Class == ClassId.Sorcerer))
            .OrderByDescending(s => s.Capacity).Take(3).ToList();
        var build = Build(skills: big.Select(s => (s.Id, 1)).ToArray()) with
        {
            Loadout = big.Select(s => new LoadoutEntry(s.Id)).ToList(),
        };

        var codes = new BuildValidator(Data.Skills, Data.ClassTiers, Data.Combat).Validate(build).Select(e => e.Code);

        Assert.Contains(BuildErrorCodes.CapacityExceeded, codes);
        Assert.Equal(3, build.Loadout.Count);
    }
}
