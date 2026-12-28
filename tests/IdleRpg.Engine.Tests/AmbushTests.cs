using IdleRpg.Core;
using IdleRpg.Data;
using static IdleRpg.Tests.BattleSetup;

namespace IdleRpg.Tests;

/// <summary>Who enemies go for: the nearest by default, the rearmost for an ambush (docs/02 §6).</summary>
public class AmbushTests
{
    private const int Huge = 1_000_000;

    private static UnitStats Still(int hp = Huge) => Stats(hp: hp, atk: 1, range: 20, intervalMs: 1_000_000);

    private static UnitStats Fighting(int range = 1) => Stats(hp: Huge, atk: 1, range: range, accuracyBp: 10000);

    private static EquippedSkill Ambush() =>
        new(
            new SkillDef(
                "ambush", "ambush", SkillKind.Active, Array.Empty<SkillClassDef>(), 1, null, null,
                new[] { SkillTag.Physical }, 600_000, 0, false,
                new TargetingDef(20, new ShapeDef(ShapeType.Single), Affects.Enemies, false),
                new EffectDef[]
                {
                    new DisplaceEffect(DisplaceMode.JumpToRearmost, 0),
                    new DamageEffect(AtkType.P, new ScaledValue(15000, 0), 1, 0, true, null, false),
                }),
            1, InitialCooldownMs: 1000);

    private static UnitSpec Assassin(HexCell cell) => Enemy(cell, Fighting()) with { Skills = new[] { Ambush() } };

    private static List<BasicAttackEvent> Attacks(BattleResult result, int unit) =>
        result.Events.OfType<BasicAttackEvent>().Where(a => a.UnitId == unit).ToList();

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void The_nearest_is_attacked_and_nobody_behind_it(int range)
    {
        // A tank in front of its owner: melee and ranged enemies both stay on the tank.
        var tank = Player(At(3, 3), Still(), tags: UnitTag.Companion);
        var owner = Player(At(3, 0), Still());

        var result = Run(tank, owner, Enemy(At(3, 6), Fighting(range), Behavior.KeepDistance));

        // Companions take the ids after their owners.
        var front = result.Events.OfType<SpawnEvent>().Single(s => s.Cell == At(3, 3)).UnitId;
        var attacks = Attacks(result, 3);
        Assert.NotEmpty(attacks);
        Assert.All(attacks, a => Assert.Equal(front, a.TargetId));
    }

    [Fact]
    public void An_ambush_lands_beside_the_rearmost_and_stays_on_it()
    {
        var result = Run(Player(At(3, 3), Still()), Player(At(1, 0), Still()), Assassin(At(3, 5)));

        var jump = Assert.Single(result.Events.OfType<JumpEvent>());
        Assert.Equal(1000, jump.T);
        Assert.Equal(1, jump.To.DistanceTo(At(1, 0)));
        var hit = Assert.Single(result.Events.OfType<DamageEvent>(), d => d.SourceId == "ambush");
        Assert.Equal(2, hit.TargetId);
        Assert.All(Attacks(result, 3).Where(a => a.T > 1000), a => Assert.Equal(2, a.TargetId));
    }

    [Fact]
    public void With_no_cell_to_land_on_the_ambush_walks_to_the_nearest_instead()
    {
        var corner = At(0, 0);
        var units = new List<UnitSpec> { Player(corner, Still(Huge - 1)) };
        var ring = Enumerable.Range(0, HexCell.DirectionCount).Select(corner.Neighbor)
            .Where(c => Enumerable.Range(0, 7).Any(col => Enumerable.Range(0, 8).Any(row => At(col, row) == c)));
        units.AddRange(ring.Select(c => Player(c, Still())));
        var assassin = units.Count + 1;
        units.Add(Assassin(At(3, 5)));

        var result = Run(units.ToArray());

        Assert.DoesNotContain(result.Events, e => e is JumpEvent);
        Assert.NotEmpty(Attacks(result, assassin));
        Assert.All(Attacks(result, assassin), a => Assert.NotEqual(1, a.TargetId));
    }

    [Fact]
    public void An_interceptor_stops_an_ambush()
    {
        var interceptor = GameData.Load(TestPaths.Data).Skills.Single(s => s.Id == "interceptor");
        var guard = Player(At(3, 3), Still()) with { Skills = new[] { new EquippedSkill(interceptor, 5) } };

        var result = Run(guard, Player(At(3, 0), Still()), Assassin(At(3, 5)));

        Assert.Single(result.Events.OfType<InterceptEvent>());
        Assert.DoesNotContain(result.Events, e => e is JumpEvent);
        Assert.DoesNotContain(result.Events.OfType<DamageEvent>(), d => d.SourceId == "ambush");
    }
}
