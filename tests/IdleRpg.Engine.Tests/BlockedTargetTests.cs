using IdleRpg.Core;
using static IdleRpg.Tests.BattleSetup;

namespace IdleRpg.Tests;

/// <summary>A target out of reach with no walk to it gives way to an enemy in range (docs/02 §6).</summary>
public class BlockedTargetTests
{
    private const int Huge = 1_000_000;

    // The corner, and every cell touching it.
    private static readonly HexCell Corner = At(0, 0);

    private static readonly HexCell[] Ring = Enumerable.Range(0, HexCell.DirectionCount)
        .Select(Corner.Neighbor)
        .Where(c => Enumerable.Range(0, 7).Any(col => Enumerable.Range(0, 8).Any(row => At(col, row) == c)))
        .ToArray();

    private static readonly HexCell Far = At(0, 4);

    // A guard behind this enemy wants whoever is nearest to it, which is the far player.
    private static readonly HexCell Rear = At(0, 5);

    private static UnitStats Still(int hp = Huge) => Stats(hp: hp, atk: 1, range: 20, intervalMs: 1_000_000);

    private static UnitStats Surrounded => Stats(hp: Huge, atk: 1, accuracyBp: 10000);

    private static EquippedSkill Status(StatusId status, Affects affects) =>
        new(
            new SkillDef(
                status.ToString(), status.ToString(), SkillKind.Active, Array.Empty<SkillClassDef>(), 20,
                SkillCategory.Control, NoteType.Attack, new[] { SkillTag.Spell }, 60000, 0, 0, false,
                new TargetingDef(
                    20, new ShapeDef(ShapeType.Single), affects, false, null),
                new EffectDef[] { new StatusEffect(status, 60000, 0, new ScaledValue(10000, 0)) }),
            1);

    private static List<BasicAttackEvent> Attacks(BattleResult result, int unit) =>
        result.Events.OfType<BasicAttackEvent>().Where(a => a.UnitId == unit).ToList();

    [Theory]
    [InlineData(Behavior.Flanker)]
    [InlineData(Behavior.GuardBack)]
    public void A_surrounded_unit_hits_the_weakest_of_those_beside_it(Behavior behavior)
    {
        // The hero is unit 1; the far enemy is what both behaviours would rather have.
        var units = new List<UnitSpec> { Player(Corner, Surrounded, behavior) };
        if (behavior == Behavior.GuardBack)
        {
            units.Add(Player(At(0, 3), Still()));
        }

        var first = units.Count + 1;
        units.AddRange(Ring.Select((c, i) => Enemy(c, Still(i == 1 ? Huge - 1 : Huge))));
        units.Add(Enemy(Far, Still()));

        var attacks = Attacks(Run(units.ToArray()), 1);

        Assert.All(attacks, a => Assert.Equal(first + 1, a.TargetId));
        Assert.Equal(new[] { 0, 1500, 3000 }, attacks.Take(3).Select(a => a.T));
    }

    [Fact]
    public void A_taunted_unit_keeps_to_its_taunter()
    {
        // Enemies act after players, so the taunt is in place before the surrounded one moves.
        var units = new List<UnitSpec>
        {
            Player(Far, Still()) with { Skills = new[] { Status(StatusId.Taunt, Affects.Enemies) } },
        };
        units.AddRange(Ring.Select(c => Player(c, Still())));
        var hero = units.Count + 1;
        units.Add(Enemy(Corner, Surrounded, Behavior.Flanker));

        var result = Run(units.ToArray());

        Assert.Contains(result.Events.OfType<StatusApplyEvent>(), e => e.TargetId == hero);
        Assert.Empty(Attacks(result, hero));
    }

    [Fact]
    public void A_hidden_enemy_in_range_is_passed_over()
    {
        var units = Ring.Select((c, i) => i == 0
            ? Player(c, Still(Huge - 1)) with { Skills = new[] { Status(StatusId.Stealth, Affects.Self) } }
            : Player(c, Still())).ToList();
        units.Add(Player(Far, Still()));
        var hero = units.Count + 1;
        units.Add(Enemy(Corner, Surrounded, Behavior.GuardBack));
        units.Add(Enemy(Rear, Still()));

        var first = Attacks(Run(units.ToArray()), hero)[0];

        Assert.Equal(0, first.T);
        Assert.Equal(2, first.TargetId);
    }

    [Fact]
    public void With_nobody_in_range_the_unit_waits()
    {
        var units = new List<UnitSpec> { Player(Corner, Surrounded) };
        units.AddRange(Ring.Select(c => Player(c, Still())));
        units.Add(Enemy(Far, Still()));

        var result = Run(units.ToArray());

        Assert.Empty(Attacks(result, 1));
        Assert.DoesNotContain(result.Events.OfType<MoveEvent>(), m => m.UnitId == 1);
    }
}
