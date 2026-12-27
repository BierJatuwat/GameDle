using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Tests;

public class StatTests
{
    private static readonly GameData Data = GameData.Load(TestPaths.Data);

    private static readonly StatConfig Rules = Data.Stats;

    // Round numbers, so that every percentage shows.
    private static readonly UnitStats Base = new(
        MaxHp: 10000, PAtk: 1000, MAtk: 1000, AccuracyBp: 9000, EvasionBp: 1000, Armor: 30, MagicResist: 15,
        CritChanceBp: 500, CritDamageBp: 15000, AttackRange: 1, AttackIntervalMs: 1500, MoveMsPerHex: 500,
        MaxMp: 1000, MpRegenBpPerSec: 100);

    private static BuildValidator Validator() =>
        new(Data.Skills, Data.ClassTiers, Data.Combat, Data.Companions, Rules);

    private static CharacterBuild Build(int level, StatAllocation stats) =>
        new("tester", new[] { ClassId.Fighter }, Array.Empty<SkillLevel>(), Array.Empty<LoadoutEntry>())
        {
            CharacterLevel = level, Stats = stats,
        };

    private static string[] Codes(int level, StatAllocation stats) =>
        Validator().Validate(Build(level, stats)).Select(e => e.Code).ToArray();

    [Theory]
    [InlineData(0, 0, 1)]
    [InlineData(20, 20, 2)]
    [InlineData(40, 60, 3)]
    [InlineData(60, 120, 4)]
    public void A_stat_costs_more_in_each_bracket(int value, int cost, int next)
    {
        Assert.Equal(cost, StatRules.Cost(Rules, value));
        Assert.Equal(next, StatRules.NextCost(Rules, value));
    }

    [Fact]
    public void The_cap_costs_200_and_has_no_next_point()
    {
        Assert.Equal(200, StatRules.Cost(Rules, 80));
        Assert.Null(StatRules.NextCost(Rules, 80));
    }

    [Theory]
    [InlineData(10, 20)]
    [InlineData(30, 60)]
    [InlineData(60, 120)]
    [InlineData(100, 200)]
    public void Each_character_level_gives_2_points_and_they_buy_exactly_their_cost(int level, int points)
    {
        var value = new[] { 20, 40, 60, 80 }.Single(v => StatRules.Cost(Rules, v) == points);

        Assert.Equal(points, StatRules.Budget(Rules, level));
        Assert.Empty(Codes(level, new StatAllocation(Str: value)));
        Assert.Contains(BuildErrorCodes.StatPointsExceeded, Codes(level - 1, new StatAllocation(Str: value)));
    }

    [Fact]
    public void Point_81_is_above_the_cap()
    {
        Assert.Equal(new[] { BuildErrorCodes.StatAboveCap }, Codes(100, new StatAllocation(Vit: 81)));
    }

    [Fact]
    public void Negative_stats_and_impossible_levels_are_reported()
    {
        Assert.Equal(new[] { BuildErrorCodes.StatNegative }, Codes(10, new StatAllocation(Dex: -1)));
        Assert.Equal(new[] { BuildErrorCodes.CharacterLevelInvalid }, Codes(0, StatAllocation.None));
        Assert.Equal(new[] { BuildErrorCodes.CharacterLevelInvalid }, Codes(101, StatAllocation.None));
    }

    [Fact]
    public void Stats_without_rules_are_refused_loudly()
    {
        var validator = new BuildValidator(Data.Skills, Data.ClassTiers, Data.Combat);

        Assert.Throws<InvalidOperationException>(() => validator.Validate(Build(10, new StatAllocation(Str: 1))));
    }

    [Fact]
    public void No_stats_leave_the_unit_alone() =>
        Assert.Equal(Base, StatRules.Apply(Rules, Base, StatAllocation.None));

    private static UnitStats With(StatId stat, int points) =>
        StatRules.Apply(Rules, Base, StatAllocation.None.With(stat, points));

    [Theory]
    [InlineData(1, 1006, 10020)]
    [InlineData(20, 1120, 10400)]
    [InlineData(80, 1480, 11600)]
    public void Str(int points, int pAtk, int hp) =>
        Assert.Equal(Base with { PAtk = pAtk, MaxHp = hp }, With(StatId.Str, points));

    [Theory]
    [InlineData(1, 1491, 1025, 30)]
    [InlineData(20, 1339, 1500, 600)]
    [InlineData(80, 1013, 3000, 2400)]
    public void Agi(int points, int interval, int evasion, int cooldownSpeed) =>
        Assert.Equal(
            Base with { AttackIntervalMs = interval, EvasionBp = evasion, CooldownSpeedBp = cooldownSpeed },
            With(StatId.Agi, points));

    [Theory]
    [InlineData(1, 10080, 30, 15, 20)]
    [InlineData(20, 11600, 36, 21, 400)]
    [InlineData(80, 16400, 54, 39, 1600)]
    public void Vit(int points, int hp, int armor, int resist, int statusResist) =>
        Assert.Equal(
            Base with { MaxHp = hp, Armor = armor, MagicResist = resist, StatusResistBp = statusResist },
            With(StatId.Vit, points));

    [Theory]
    [InlineData(1, 1006, 1005, 100)]
    [InlineData(20, 1120, 1100, 110)]
    [InlineData(80, 1480, 1400, 140)]
    public void Int(int points, int mAtk, int mp, int regen) =>
        Assert.Equal(Base with { MAtk = mAtk, MaxMp = mp, MpRegenBpPerSec = regen }, With(StatId.Int, points));

    [Theory]
    [InlineData(1, 9030, 25, 12)]
    [InlineData(20, 9600, 500, 240)]
    [InlineData(80, 11400, 2000, 960)]
    public void Dex(int points, int accuracy, int statusPower, int lowRoll) =>
        Assert.Equal(
            Base with { AccuracyBp = accuracy, StatusPowerBp = statusPower, VarianceMinBonusBp = lowRoll },
            With(StatId.Dex, points));

    [Theory]
    [InlineData(1, 530, 15050, 50)]
    [InlineData(20, 1100, 16000, 1000)]
    [InlineData(80, 2900, 19000, 4000)]
    public void Luk(int points, int crit, int critDamage, int drop) =>
        Assert.Equal(
            Base with { CritChanceBp = crit, CritDamageBp = critDamage, DropChanceBp = drop },
            With(StatId.Luk, points));

    [Fact]
    public void Shares_of_two_stats_are_summed_before_the_one_rounding()
    {
        // 999 HP with STR 1 and VIT 1 is 999 * 1.01 = 1008; rounding twice would give 1007.
        var stats = StatRules.Apply(Rules, Base with { MaxHp = 999 }, new StatAllocation(Str: 1, Vit: 1));

        Assert.Equal(1008, stats.MaxHp);
    }

    [Fact]
    public void The_factory_puts_stats_on_the_unit_and_its_companion_follows_the_owner()
    {
        var factory = new UnitFactory(
            Data.Skills, Data.ClassStats, Data.ClassTiers, Data.Combat, new BaseStatCalculator(Data.ClassStats),
            Data.Companions, Rules);
        var plain = Build(100, StatAllocation.None) with
        {
            Companion = new CompanionChoice(Data.Companions.Types[0].Id, Array.Empty<string>()),
        };
        var cell = HexCell.FromOffset(3, 2);

        var before = factory.CreateParty(plain, cell);
        var after = factory.CreateParty(plain with { Stats = new StatAllocation(Str: 80) }, cell);

        Assert.True(after[0].Stats.PAtk > before[0].Stats.PAtk);
        Assert.True(after[0].Stats.MaxHp > before[0].Stats.MaxHp);
        Assert.True(after[1].Stats.PAtk > before[1].Stats.PAtk);
        Assert.True(after[1].Stats.MaxHp > before[1].Stats.MaxHp);
    }
}
