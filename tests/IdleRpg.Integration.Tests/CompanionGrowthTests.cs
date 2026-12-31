using System.Text.Json.Nodes;
using IdleRpg.Core;
using IdleRpg.Data;
using static IdleRpg.Tests.BattleSetup;
using static IdleRpg.Tests.TierSetup;

namespace IdleRpg.Tests;

/// <summary>Task 50: a companion's attack grows with its owner's character level.</summary>
public class CompanionGrowthTests
{
    // Points of its own, so that tuning the data does not move these tests.
    private static readonly LevelBp[] Points = { new(10, 1000), new(20, 2000), new(40, 2300) };

    private static CompanionDef Type(string id) => Game.Companions.Types.Single(t => t.Id == id);

    private static UnitFactory Factory(CompanionRules rules) => new(
        Game.Skills, Game.ClassStats, Game.ClassTiers, Game.Combat,
        new BaseStatCalculator(Game.ClassStats), rules);

    private static CompanionRules Grown(params LevelBp[] points) => Game.Companions with
    {
        Types = Game.Companions.Types
            .Select(t => t.Id == "striker" ? t with { AtkByLevel = points, AtkBp = points.LastOrDefault()?.Bp ?? t.AtkBp } : t)
            .ToList(),
    };

    private static IReadOnlyList<UnitSpec> Party(CompanionRules rules, int level) =>
        Factory(rules).CreateParty(
            new CharacterBuild("owner", new[] { ClassId.Fighter }, Array.Empty<SkillLevel>(), Array.Empty<LoadoutEntry>())
            {
                CharacterLevel = level,
                Companion = new CompanionChoice("striker", Array.Empty<string>()),
            },
            At(3, 3));

    [Theory]
    [InlineData(1, 1000)]
    [InlineData(10, 1000)]
    [InlineData(15, 1500)]
    [InlineData(20, 2000)]
    [InlineData(27, 2105)]
    [InlineData(40, 2300)]
    [InlineData(100, 2300)]
    public void The_share_follows_the_line_between_the_points(int level, int expected)
    {
        Assert.Equal(expected, StatRules.CompanionAtkBp(Type("striker") with { AtkByLevel = Points }, level));
    }

    [Fact]
    public void A_companion_without_points_has_one_share_at_every_level()
    {
        var guardian = Type("guardian");

        Assert.Empty(guardian.AtkByLevel);
        Assert.All(new[] { 1, 50, 100 }, level => Assert.Equal(guardian.AtkBp, StatRules.CompanionAtkBp(guardian, level)));
    }

    [Fact]
    public void The_share_is_the_same_when_made_when_the_fight_starts_and_after_coming_back()
    {
        var party = Party(Grown(Points), 15);
        var pet = party[1];
        Assert.Equal(1500, pet.Companion!.AtkBp);

        // Frail, and the one the enemy is beside.
        var frail = pet with { StartCell = At(3, 4), Companion = pet.Companion with { HpBp = 100 } };
        var owner = party[0] with { StartCell = At(0, 0) };
        owner = owner with { Stats = owner.Stats with { MaxHp = Huge, MoveMsPerHex = 1_000_000 } };
        var enemy = Enemy(At(3, 5), Stats(hp: Huge, atk: 100, intervalMs: 3000, accuracyBp: 10000));

        var events = Fight(owner, frail, enemy);

        Assert.True(events.OfType<SpawnEvent>().Count(s => s.UnitId == 2) > 1, "it never came back");
        var hits = events.OfType<DamageEvent>().Where(d => d.UnitId == 2 && !d.Crit).ToList();
        var back = events.OfType<SpawnEvent>().Where(s => s.UnitId == 2).ElementAt(1).T;
        Assert.Contains(hits, h => h.T < back);
        Assert.Contains(hits, h => h.T > back);
        Assert.Single(hits.Select(h => h.Amount).Distinct());

        // The same as a flat share of that size, from start to end.
        var flat = Fight(owner, frail with { Companion = frail.Companion! with { AtkBp = 1500 } }, enemy);
        Assert.Equal(hits.Select(h => h.Amount), flat.OfType<DamageEvent>().Where(d => d.UnitId == 2 && !d.Crit).Select(h => h.Amount));
    }

    [Fact]
    public void A_higher_level_hits_harder()
    {
        int Hit(int level)
        {
            var party = Party(Grown(Points), level);
            return party[1].Stats.PAtk + party[1].Stats.MAtk;
        }

        Assert.True(Hit(10) < Hit(20));
    }

    [Fact]
    public void A_level_past_the_last_point_fights_as_a_flat_share_does()
    {
        string Log(CompanionRules rules)
        {
            var party = Party(rules, 100);
            return EventLogSerializer.Serialize(Fight(
                party[0], party[1] with { StartCell = At(2, 3) }, Dummy(Front())));
        }

        var last = Type("striker").AtkByLevel[^1];
        var flat = Grown() with
        {
            Types = Grown().Types.Select(t => t.Id == "striker" ? t with { AtkBp = last.Bp } : t).ToList(),
        };

        Assert.True(last.Level <= 100);
        Assert.Equal(Log(flat), Log(Game.Companions));
    }

    [Theory]
    [InlineData("twice", "must come after level")]
    [InlineData("order", "must come after level")]
    [InlineData("high", "must be from 1 to")]
    [InlineData("zero", "must be from 1 to")]
    [InlineData("both", "exactly one of")]
    [InlineData("none", "needs at least one point")]
    public void Points_that_make_no_sense_are_reported(string mistake, string expected)
    {
        var error = Assert.Throws<GameDataException>(() => ItemFixtures.Load(root =>
            ItemFixtures.Edit(root, "character/companions.json", node =>
            {
                var striker = node["types"]!.AsArray().Single(t => (string?)t!["id"] == "striker")!.AsObject();
                var points = striker["atkByLevel"]!.AsArray();
                switch (mistake)
                {
                    case "twice": points[1]!["level"] = 1; break;
                    case "order": points[2]!["level"] = 40; break;
                    case "high": points[3]!["level"] = 101; break;
                    case "zero": points[0]!["level"] = 0; break;
                    case "both": striker["atkBp"] = 100; break;
                    default: striker["atkByLevel"] = new JsonArray(); break;
                }
            })));

        Assert.Contains(error.Errors, e => e.ToString().Contains(expected));
    }
}
