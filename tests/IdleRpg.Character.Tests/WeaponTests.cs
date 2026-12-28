using IdleRpg.Core;
using IdleRpg.Data;
using static IdleRpg.Tests.BattleSetup;

namespace IdleRpg.Tests;

/// <summary>Task 25: the bow, and which skills go with it.</summary>
public class WeaponTests
{
    private static readonly GameData Data = GameData.Load(TestPaths.Data);

    private static readonly UnitFactory Factory = new(
        Data.Skills, Data.ClassStats, Data.ClassTiers, Data.Combat, new BaseStatCalculator(Data.ClassStats),
        Data.Companions, Data.Stats, Data.Weapons);

    private static CharacterBuild Build(ClassId classId, string? weapon, params string[] equipped) =>
        new(
            "archer", Enumerable.Repeat(classId, 4).ToList(),
            new[]
            {
                "power-strike", "cleave", "piercing-shot", "arrow-rain", "cut-throat", "quick-shot", "pinning-shot",
            }// Only what the class itself opens.
            .Where(id => Data.Skills.First(d => d.Id == id).Classes.Any(c => c.Class == classId))
            .Select(id => new SkillLevel(id, 3)).ToList(),
            equipped.Select(id => new LoadoutEntry(id)).ToList())
        {
            Weapon = weapon,
        };

    private static IReadOnlyList<string> Codes(CharacterBuild build) =>
        new BuildValidator(
                Data.Skills, Data.ClassTiers, Data.Combat, Data.Companions, Data.Stats, Data.Weapons)
            .Validate(build).Select(e => e.Code).ToList();

    [Theory]
    [InlineData("bow", "cleave", true)]
    [InlineData("bow", "power-strike", false)]
    [InlineData("bow", "piercing-shot", false)]
    [InlineData(null, "piercing-shot", true)]
    [InlineData(null, "cleave", false)]
    public void A_skill_that_does_not_fit_the_weapon_cannot_be_equipped(string? weapon, string skill, bool refused)
    {
        var codes = Codes(Build(ClassId.Fighter, weapon, skill));

        Assert.Equal(refused, codes.Contains(BuildErrorCodes.WeaponMismatch));
    }

    [Fact]
    public void There_is_no_other_weapon()
    {
        Assert.Contains(BuildErrorCodes.UnknownWeapon, Codes(Build(ClassId.Fighter, "sling")));
    }

    [Fact]
    public void A_bow_reaches_4_keeps_its_distance_and_hits_with_P()
    {
        var bare = Factory.Create(Build(ClassId.Sorcerer, null), At(3, 0));
        var bow = Factory.Create(Build(ClassId.Sorcerer, "bow"), At(3, 0));

        Assert.Equal((4, Behavior.KeepDistance, AtkType.P, 2000),
            (bow.Stats.AttackRange, bow.Behavior, bow.BasicAttackAtk, bow.CrowdedPenaltyBp));
        Assert.Equal(bare.Stats.PAtk, bow.Stats.PAtk);
        Assert.Equal(0, bare.CrowdedPenaltyBp);

        var chosen = Factory.Create(Build(ClassId.Fighter, "bow") with { Behavior = Behavior.Frontline }, At(3, 3));
        Assert.Equal(Behavior.Frontline, chosen.Behavior);
    }

    [Fact]
    public void With_a_bow_Dex_gives_the_P_attack_that_Str_gave()
    {
        var plain = Factory.Create(Build(ClassId.Fighter, "bow"), At(3, 3)).Stats;
        UnitStats With(string? weapon, StatAllocation stats) => Factory.Create(
            Build(ClassId.Fighter, weapon) with { CharacterLevel = 80, Stats = stats }, At(3, 3)).Stats;

        var str = With("bow", StatAllocation.None.With(StatId.Str, 40));
        var dex = With("bow", StatAllocation.None.With(StatId.Dex, 40));

        Assert.Equal(plain.PAtk, str.PAtk);
        Assert.True(str.MaxHp > plain.MaxHp);
        Assert.Equal(With(null, StatAllocation.None.With(StatId.Str, 40)).PAtk, dex.PAtk);
        Assert.True(dex.AccuracyBp > plain.AccuracyBp);
    }

    [Theory]
    [InlineData(null, 1)]
    [InlineData("bow", 4)]
    public void Power_Strike_reaches_as_far_as_the_weapon(string? weapon, int range)
    {
        var unit = Factory.Create(Build(ClassId.Fighter, weapon, "power-strike"), At(3, 3));

        Assert.Equal(range, unit.Skills.Single(s => s.Def.Id == "power-strike").Def.Targeting!.Range);
    }
}
