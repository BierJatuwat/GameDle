using IdleRpg.Core;
using IdleRpg.Data;
using Codes = IdleRpg.Core.BuildErrorCodes;

namespace IdleRpg.Tests;

/// <summary>Lower tiers are paid for before higher ones (task 52). Other rules are left out of sight here.</summary>
public class LowerTierTests
{
    private static readonly GameData Data = GameData.Load(TestPaths.Data);
    private static readonly Progression Rules = new(Data.Skills, Data.Combat.Progression, Data.ClassTiers);
    private static readonly BuildValidator Validator = new(Data.Skills, Data.ClassTiers, Data.Combat);
    private static readonly int PerTier = Data.Combat.Progression.JobLevelsPerClassLevel;

    private static SkillDef Of(ClassId id, int tier, int nth = 0) => Data.Skills
        .Where(s => s.Classes.Count == 1 && s.Classes[0].Class == id && s.Classes[0].UnlockLevel == tier)
        .OrderBy(s => s.Id, StringComparer.Ordinal)
        .ElementAt(nth);

    private static CharacterBuild Build(ClassId[] history, params SpentPoint[] spent) =>
        new("b", history, Array.Empty<SkillLevel>(), Array.Empty<LoadoutEntry>()) { SpentPoints = spent };

    private static ClassId[] Levels(ClassId id, int count) => Enumerable.Repeat(id, count).ToArray();

    private static List<BuildError> Short(CharacterBuild build) =>
        Validator.Validate(build).Where(e => e.Code == Codes.LowerTierPoints).ToList();

    [Fact]
    public void A_tier_one_point_short_says_which_class_tier_and_how_many()
    {
        var high = Of(ClassId.Fighter, 2);
        var build = Build(
            Levels(ClassId.Fighter, 2),
            new(Of(ClassId.Fighter, 1).Id, ClassId.Fighter, PerTier - 1), new(high.Id, ClassId.Fighter, 1));

        var error = Assert.Single(Short(build));

        Assert.Equal(high.Id, error.SkillId);
        Assert.Contains("tier 2 of Fighter: 1 more", error.Message);
    }

    [Fact]
    public void Exactly_enough_in_any_mix_of_lower_skills_is_enough()
    {
        var build = Build(
            Levels(ClassId.Fighter, 3),
            new(Of(ClassId.Fighter, 1).Id, ClassId.Fighter, PerTier - 7),
            new(Of(ClassId.Fighter, 1, 1).Id, ClassId.Fighter, 7),
            new(Of(ClassId.Fighter, 2).Id, ClassId.Fighter, PerTier),
            new(Of(ClassId.Fighter, 3).Id, ClassId.Fighter, 1));

        Assert.Empty(Short(build));
    }

    [Fact]
    public void Each_class_pays_for_its_own_tiers()
    {
        var history = Levels(ClassId.Fighter, 2).Concat(Levels(ClassId.Rogue, 2)).ToArray();
        var build = Build(
            history,
            new(Of(ClassId.Fighter, 1).Id, ClassId.Fighter, PerTier), new(Of(ClassId.Rogue, 2).Id, ClassId.Rogue, 1));

        Assert.Equal(Of(ClassId.Rogue, 2).Id, Assert.Single(Short(build)).SkillId);
    }

    [Fact]
    public void A_magical_secret_is_as_high_as_the_lowest_level_that_could_take_it()
    {
        var bard = Data.Combat.Progression.SecretClasses[0];
        var history = Levels(bard, Data.Combat.Progression.MaxClassLevel);
        var open = Build(history);
        var secret = Data.Skills.First(s => Rules.CanBeSecret(open, s) && Rules.SkillTier(s, bard) > 1);
        var tier = secret.Classes.Min(c => c.UnlockLevel) + Data.Combat.Progression.SecretUnlockGap;
        Assert.Equal(tier, Rules.SkillTier(secret, bard));
        var needed = PerTier * (tier - 1);
        var own = Of(bard, 1);
        CharacterBuild With(int below) =>
            Build(history, new(own.Id, bard, below), new(secret.Id, bard, 1)) with
            {
                MagicalSecrets = new[] { secret.Id },
            };

        Assert.Equal(secret.Id, Assert.Single(Short(With(needed - 1))).SkillId);
        Assert.Empty(Short(With(needed)));
    }

    [Fact]
    public void Nothing_in_a_tier_can_be_learned_until_it_is_paid_for()
    {
        var history = Levels(ClassId.Fighter, 2);
        // Spread over every tier 1 skill, so that what tier 2 requires is there either way.
        var low = Data.Skills
            .Where(s => s.Classes.Count == 1 && s.Classes[0].Class == ClassId.Fighter && s.Classes[0].UnlockLevel == 1)
            .Select(s => s.Id)
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToList();
        SpentPoint[] Spread(int points) => low
            .Select((id, i) => new SpentPoint(id, ClassId.Fighter, points / low.Count + (i < points % low.Count ? 1 : 0)))
            .ToArray();
        bool HasTierTwo(int below) => Rules.LearnableNow(Build(history, Spread(below)))
            .Any(o => Rules.SkillTier(Data.Skills.First(s => s.Id == o.SkillId), o.From) == 2);

        Assert.False(HasTierTwo(PerTier - 1));
        Assert.True(HasTierTwo(PerTier));
    }

    [Fact]
    public void An_older_build_is_told_and_left_as_it_is()
    {
        var build = Build(Levels(ClassId.Fighter, 3), new SpentPoint(Of(ClassId.Fighter, 3).Id, ClassId.Fighter, 5));

        Assert.Single(Short(build));
        Assert.Equal(5, build.LevelOf(Of(ClassId.Fighter, 3).Id));
    }
}
