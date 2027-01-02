using IdleRpg.Core;
using IdleRpg.Data;
using IdleRpg.Sim;

namespace IdleRpg.Tests;

/// <summary>Whole builds with stats, items and a companion (task 43).</summary>
public class WholeBuildTests
{
    private const int Many = 2000;

    private static readonly GameData Data = GameData.Load(TestPaths.GameData);
    private static readonly BuildGenerator Generator = new(Data);

    private static readonly IReadOnlyList<CharacterBuild> Builds =
        Enumerable.Range(0, Many).Select(i => Generator.WholeAt(1, i)).ToList();

    private static Outfit Outfit(CharacterBuild build) => Wearing.Of(Data.Items, build, Data.Skills);

    private static IEnumerable<ItemDef> Worn(CharacterBuild build) =>
        Outfit(build).Items.Select(i => i.Def!);

    [Fact]
    public void Every_build_is_legal_with_nothing_left_unused_by_a_problem()
    {
        var validator = new BuildValidator(
            Data.Skills, Data.ClassTiers, Data.Combat, Data.Companions, Data.Stats, Data.Weapons, Data.ItemSkills);

        Assert.All(Builds, build =>
        {
            var outfit = Outfit(build);
            Assert.Empty(outfit.Problems);
            Assert.Empty(validator.Validate(build, outfit.Effects));
            Assert.Equal(Data.Stats.MaxCharacterLevel, build.CharacterLevel);
            Assert.Equal(Data.Combat.Progression.MaxClassLevel, build.ClassLevels.Count);
        });
    }

    [Fact]
    public void The_same_seed_gives_the_same_builds()
    {
        var again = Enumerable.Range(0, 60).Select(i => BuildJson.Write(Generator.WholeAt(1, i)));

        Assert.Equal(Builds.Take(60).Select(BuildJson.Write), again);
        Assert.NotEqual(BuildJson.Write(Builds[0]), BuildJson.Write(Generator.WholeAt(2, 0)));
    }

    [Fact]
    public void Stat_points_run_out_at_their_real_prices()
    {
        var budget = StatRules.Budget(Data.Stats, Data.Stats.MaxCharacterLevel);

        Assert.All(Builds, build =>
        {
            var left = budget - StatRules.Spent(Data.Stats, build.Stats);
            Assert.True(left >= 0);
            Assert.All(Enum.GetValues<StatId>(), stat =>
                Assert.False(StatRules.NextCost(Data.Stats, build.Stats.Of(stat)) is { } cost && cost <= left));
        });
    }

    [Fact]
    public void Every_item_is_backed_by_the_points_put_in_not_by_other_items()
    {
        Assert.All(Builds.SelectMany(b => Worn(b).Select(item => (Build: b, Item: item))), worn =>
            Assert.All(worn.Item.Requires, r => Assert.True(worn.Build.Stats.Of(r.Key) >= r.Value)));
        Assert.Contains(Builds, b => Worn(b).Any(i => i.Requires.Count > 0));
    }

    [Fact]
    public void Every_position_that_can_be_filled_is_filled()
    {
        var positions = Wearing.Positions(Data.Items).ToList();

        Assert.All(Builds, build =>
        {
            // One two-handed weapon fills both hands; a pair of them is one in each (task 52).
            var twoHanded = Worn(build).Count(i => Wearing.TwoHanded(Data.Items, i)) == 1;
            foreach (var (key, slot) in positions)
            {
                Assert.Equal(!(slot.TakenByTwoHanded && twoHanded), build.Equipment.ContainsKey(key));
            }

            Assert.Equal(build.Equipment.Count, Worn(build).Select(i => i.Id).Distinct().Count());
            var top = Data.Items.Tiers.Max(t => t.Rows);
            Assert.All(Outfit(build).Items, i =>
                Assert.Equal(Data.Items.Kinds.First(k => k.Id == i.Def!.Kind).RollByTier ? top : 0, i.Instance.Tier));
        });
    }

    [Fact]
    public void The_builds_cover_classes_hands_sets_uniques_item_skills_and_companions()
    {
        Assert.All(Data.ClassStats.Order, c => Assert.Contains(Builds, b => b.ClassLevels.All(x => x == c)));
        Assert.Contains(Builds, b => b.ClassLevels.Distinct().Count() > 1);
        Assert.Contains(Builds, b => Worn(b).Any(i => Wearing.TwoHanded(Data.Items, i)));
        Assert.Contains(Builds, b => Outfit(b).Effects.OffHandWeapon is not null);
        Assert.All(Data.Items.Sets, set =>
            Assert.Contains(Builds, b => set.Pieces.All(p => Worn(b).Any(i => i.Id == p))));
        Assert.All(Data.Items.Items.Where(i => i.Kind == "unique"), unique =>
            Assert.Contains(Builds, b => Worn(b).Any(i => i.Id == unique.Id)));
        Assert.Contains(Builds, b =>
        {
            var granted = EquipmentRules.Granted(Outfit(b).Effects);
            return b.Loadout.Any(l => granted.Any(g => g.Id == l.SkillId));
        });
        var companions = BuildGenerator.Companions(Data.Companions);
        Assert.All(companions, choice => Assert.Contains(Builds, b => Same(b.Companion, choice)));
    }

    private static bool Same(CompanionChoice? a, CompanionChoice? b) =>
        a?.Type == b?.Type && (a?.Skills ?? Array.Empty<string>()).SequenceEqual(b?.Skills ?? Array.Empty<string>());

    [Fact]
    public void Companions_are_counted_from_the_data()
    {
        var rules = Data.Companions;
        var sets = rules.Types.Sum(t => Enumerable.Range(1, Math.Min(rules.MaxSkills, t.Skills.Count))
            .Sum(k => Choose(t.Skills.Count, k)));

        var all = BuildGenerator.Companions(rules);

        Assert.Equal(sets + 1, all.Count);
        Assert.Null(all[0]);
    }

    private static int Choose(int n, int k) => k == 0 ? 1 : Choose(n - 1, k - 1) * n / k;

    [Fact]
    public void Capacity_counts_what_the_items_add()
    {
        var levels = Data.Combat.Progression.AwakeLevels;
        var raised = 0;

        Assert.All(Builds.Take(400), build =>
        {
            var effects = Outfit(build).Effects;
            var with = CapacityRules.Use(Data.Capacity, Data.Skills, levels, build, effects, Data.Combat.Tags);
            Assert.True(with.Used <= with.Pool);
            var bare = CapacityRules.Use(Data.Capacity, Data.Skills, levels, build, null, Data.Combat.Tags);
            raised += with.Pool > bare.Pool ? 1 : 0;
        });
        Assert.True(raised > 0);
    }

    [Fact]
    public void Every_lists_each_allocation_on_the_steps_that_can_be_paid_for()
    {
        var level = Data.Stats.MaxCharacterLevel;
        var budget = StatRules.Budget(Data.Stats, level);
        var step = BuildGenerator.StatStep;

        var all = StatSpread.Every(Data.Stats, level, step).ToList();

        var values = Enumerable.Range(0, Data.Stats.StatCap / step + 1).Select(i => i * step).ToList();
        var counted = Count(values, budget, Enum.GetValues<StatId>().Length);
        Assert.Equal(counted, all.Count);
        Assert.Equal(all.Count, all.Distinct().Count());
        Assert.All(all, s => Assert.True(StatRules.Spent(Data.Stats, s) <= budget));
    }

    private static int Count(IReadOnlyList<int> values, int left, int stats) => stats == 0
        ? 1
        : values.Where(v => StatRules.Cost(Data.Stats, v) <= left)
            .Sum(v => Count(values, left - StatRules.Cost(Data.Stats, v), stats - 1));
}
