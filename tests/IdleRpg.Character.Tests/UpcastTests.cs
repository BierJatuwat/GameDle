using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Tests;

/// <summary>Task 23: equipping a skill below the highest rank it has opened.</summary>
public class UpcastTests
{
    private const string Skill = "burning-hands";

    private static readonly GameData Data = GameData.Load(TestPaths.GameData);

    private static CharacterBuild Build(int level, int? rank, int? choice = 0) =>
        new(
            "caster", Enumerable.Repeat(ClassId.Sorcerer, 4).ToList(),
            new[] { new SkillLevel(Skill, level) }, new[] { new LoadoutEntry(Skill) { Rank = rank } })
        {
            AwakeChoices = choice is { } c
                ? new Dictionary<string, int> { [Skill] = c }
                : new Dictionary<string, int>(),
        };

    private static BuildValidator Validator() =>
        new(Data.Skills, Data.ClassTiers, Data.Combat, Data.Companions, Data.Stats);

    private static EquippedSkill Equipped(CharacterBuild build) =>
        new UnitFactory(
                Data.Skills, Data.ClassStats, Data.ClassTiers, Data.Combat, new BaseStatCalculator(Data.ClassStats),
                Data.Companions, Data.Stats)
            .Create(build, HexCell.FromOffset(3, 1))
            .Skills!.Single(s => s.Def.Id == Skill);

    [Theory]
    [InlineData(0, 5)]
    [InlineData(1, 10)]
    [InlineData(2, 15)]
    [InlineData(3, 20)]
    public void A_rank_fights_like_the_last_level_of_that_rank(int rank, int level)
    {
        var ranked = Equipped(Build(20, rank));
        var plain = Equipped(Build(level, null));

        Assert.Equal(level, ranked.Level);
        Assert.Equal(plain.Def.Effects, ranked.Def.Effects);
        Assert.Equal(plain.Def.Traits, ranked.Def.Traits);
        Assert.Equal(plain.Def.Targeting, ranked.Def.Targeting);
    }

    [Fact]
    public void A_rank_keeps_a_lower_learned_level_and_refuses_a_rank_not_opened()
    {
        Assert.Equal(8, Equipped(Build(8, 1)).Level);
        Assert.Equal(8, Equipped(Build(8, null)).Level);
        foreach (var rank in new[] { -1, 2 })
        {
            Assert.Equal(
                new[] { BuildErrorCodes.RankNotUnlocked }, Validator().Validate(Build(8, rank)).Select(e => e.Code));
        }
    }

    [Fact]
    public void The_tier_2_choice_is_only_needed_from_rank_2()
    {
        Assert.Empty(Validator().Validate(Build(20, 1, choice: null)));
        Assert.Equal(
            new[] { BuildErrorCodes.AwakeChoiceMissing },
            Validator().Validate(Build(20, 2, choice: null)).Select(e => e.Code));
    }

    [Fact]
    public void Synergy_counts_the_learned_level_whatever_the_rank()
    {
        var dependent = Data.Skills.First(s => s.Kind == SkillKind.Active
            && s.Classes[0].Class == ClassId.Sorcerer && s.Classes[0].Requires.Any(r => r.SkillId == Skill));
        CharacterBuild Both(int rank) => new(
            "caster", Enumerable.Repeat(ClassId.Sorcerer, 10).ToList(),
            new[] { new SkillLevel(Skill, 20), new SkillLevel(dependent.Id, 5) },
            new[] { new LoadoutEntry(Skill) { Rank = rank }, new LoadoutEntry(dependent.Id) })
        {
            AwakeChoices = new Dictionary<string, int> { [Skill] = 0, [dependent.Id] = 0 },
        };
        int Synergy(int rank) => new UnitFactory(
                Data.Skills, Data.ClassStats, Data.ClassTiers, Data.Combat, new BaseStatCalculator(Data.ClassStats),
                Data.Companions, Data.Stats)
            .Create(Both(rank), HexCell.FromOffset(3, 1))
            .Skills!.Single(s => s.Def.Id == dependent.Id).SynergyBp;

        Assert.True(Synergy(3) > 0);
        Assert.Equal(Synergy(3), Synergy(0));
    }
}
