using IdleRpg.Core;
using static IdleRpg.Tests.BattleSetup;

namespace IdleRpg.Tests;

/// <summary>Task 24: skills that move units, on made-up data.</summary>
public class MobilityTests
{
    private static readonly CombatConfig Exact = Config with
    {
        VarianceMinBp = 10000, VarianceMaxBp = 10000, HitMaxBp = 10000,
    };

    private static UnitStats Fighter(int hp = 10000) =>
        Stats(hp: hp, atk: 100, range: 1, accuracyBp: 10000) with { CritChanceBp = 0 };

    // Harmless, and stays where it is: it reaches everywhere and attacks once.
    private static UnitSpec Dummy(HexCell cell, int hp = 100000) =>
        Enemy(cell, Stats(hp: hp, atk: 1, range: 20, intervalMs: 1_000_000));

    private static EquippedSkill Move(
        string id, MobilityMode mode, MobilityPurpose purpose, int range, IReadOnlyList<EffectDef>? effects = null,
        int carry = 0, ShapeType shape = ShapeType.Single, Affects affects = Affects.Self,
        SkillConditions? conditions = null, params SkillTrait[] traits) =>
        new(
            new SkillDef(
                id, id, SkillKind.Active, Array.Empty<SkillClassDef>(), 20, SkillCategory.Mobility, NoteType.Buff,
                new[] { SkillTag.Physical }, 60000, 0, false,
                new TargetingDef(range, new ShapeDef(shape, Radius: 1, Length: range), affects, false),
                effects ?? Array.Empty<EffectDef>())
            {
                Mobility = new MobilityDef(purpose, mode, MobilityStyle.Blink, carry),
                Traits = traits,
            },
            1, conditions);

    private static EquippedSkill Escape(int range = 2, SkillConditions? conditions = null, int carry = 0) =>
        Move("escape", MobilityMode.SafeCell, MobilityPurpose.Escape, range, conditions: conditions, carry: carry);

    private static EffectDef Damage(int bp = 10000) =>
        new DamageEffect(AtkType.P, new ScaledValue(bp, 0), 1, 0, false, null, false);

    private static EffectDef Shield(int bp = 10000) => new ShieldEffect(AtkType.P, new ScaledValue(bp, 0), 5000);

    private static UnitSpec Hero(HexCell cell, UnitStats stats, params EquippedSkill[] skills) =>
        Player(cell, stats) with { Skills = skills };

    private static UnitSpec Friend(HexCell cell, int hp = 10000, int? startHp = null) =>
        Player(cell, Fighter(hp), Behavior.Frontline, UnitTag.Companion) with { StartHp = startHp };

    private static BattleResult Run(params UnitSpec[] units) =>
        BattleEngine.Run(Input(units) with { Config = Exact });

    private static List<MobilityEvent> Moves(BattleResult result) => result.Events.OfType<MobilityEvent>().ToList();

    private static List<UnitSpec> Ring(HexCell centre, params int[] directions) =>
        directions.Select(d => Dummy(centre.Neighbor(d))).ToList();

    // Follows every spawn, move, jump and death: two units may never share a cell.
    private static void NeverShareACell(BattleResult result)
    {
        var cells = new Dictionary<int, HexCell>();
        foreach (var e in result.Events)
        {
            (int Unit, HexCell Cell)? now = e switch
            {
                SpawnEvent s => (s.UnitId, s.Cell),
                MoveEvent m => (m.UnitId, m.To),
                JumpEvent j => (j.UnitId, j.To),
                MobilityEvent m => (m.UnitId, m.To),
                _ => null,
            };
            if (e is DeathEvent death)
            {
                cells.Remove(death.UnitId);
            }

            if (now is { } at)
            {
                Assert.DoesNotContain(cells, c => c.Key != at.Unit && c.Value == at.Cell);
                cells[at.Unit] = at.Cell;
            }
        }
    }

    [Fact]
    public void A_dodge_comes_before_the_queue_and_leaves_the_big_area_in_time()
    {
        var slam = new SkillDef(
            "slam", "slam", SkillKind.Active, Array.Empty<SkillClassDef>(), 1, SkillCategory.AoeDamage,
            NoteType.Attack, new[] { SkillTag.Physical }, 60000, 2000, true,
            new TargetingDef(10, new ShapeDef(ShapeType.Circle, Radius: 1), Affects.Enemies, true),
            new[] { Damage(100000) });
        var filler = new EquippedSkill(
            new SkillDef(
                "filler", "filler", SkillKind.Active, Array.Empty<SkillClassDef>(), 1, SkillCategory.SingleDamage,
                NoteType.Attack, new[] { SkillTag.Physical }, 0, 0, false,
                new TargetingDef(10, new ShapeDef(ShapeType.Single), Affects.Enemies, false), new[] { Damage(100) }),
            1);
        var result = Run(
            Hero(At(3, 1), Fighter(), filler, Escape(3)),
            Dummy(At(3, 6)) with { Skills = new[] { new EquippedSkill(slam, 1) } });

        // One escape for each slam, the cooldown being as long as the slam's.
        Assert.NotEmpty(Moves(result));
        Assert.DoesNotContain(result.Events.OfType<DamageEvent>(), d => d.SourceId == "slam" && d.TargetId == 1);
        NeverShareACell(result);
    }

    [Fact]
    public void A_surrounded_unit_still_gets_out_when_a_cell_is_in_range()
    {
        var at = At(3, 3);
        var result = Run(Ring(at, 0, 1, 2, 3, 4, 5).Prepend(Hero(at, Fighter(), Escape(2))).ToArray());

        var move = Assert.Single(Moves(result));
        Assert.Equal(2, move.From.DistanceTo(move.To));
        NeverShareACell(result);
    }

    [Fact]
    public void With_no_better_cell_nothing_is_cast()
    {
        var at = At(3, 3);
        // Range 1 and all six neighbors taken.
        var result = Run(Ring(at, 0, 1, 2, 3, 4, 5).Prepend(Hero(at, Fighter(), Escape(1))).ToArray());

        Assert.Empty(Moves(result));
        Assert.DoesNotContain(result.Events.OfType<CastEvent>(), c => c.SkillId == "escape");
    }

    [Fact]
    public void Player_conditions_replace_the_reason_to_escape()
    {
        var at = At(3, 3);
        var two = new SkillConditions { AdjacentEnemiesAtLeast = 2 };
        var units = Ring(at, 0, 3);

        Assert.Empty(Moves(Run(units.Prepend(Hero(at, Fighter(), Escape())).ToArray())).Take(1));
        Assert.NotEmpty(Moves(Run(units.Prepend(Hero(at, Fighter(), Escape(conditions: two))).ToArray())));
        var danger = new SkillConditions { InDangerArea = true };
        Assert.Empty(Moves(Run(units.Prepend(Hero(at, Fighter(), Escape(conditions: danger))).ToArray())));
    }

    [Fact]
    public void A_dash_takes_the_line_with_the_most_enemies_and_stops_on_its_farthest_free_cell()
    {
        var at = At(1, 3);
        var line = new[] { at.Neighbor(0), at.Neighbor(0).Neighbor(0) };
        var dash = Move(
            "dash", MobilityMode.DashLine, MobilityPurpose.Engage, 3, new[] { Damage() }, shape: ShapeType.Line,
            affects: Affects.Enemies);
        UnitSpec[] units =
            { Hero(at, Fighter(), dash), Dummy(line[0]), Dummy(line[1]), Dummy(at.Neighbor(3)) };

        var result = Run(units);

        var move = Assert.Single(Moves(result));
        Assert.Equal(line[1].Neighbor(0), move.To);
        Assert.Equal(new[] { 2, 3 }, result.Events.OfType<DamageEvent>()
            .Where(d => d.SourceId == "dash").Select(d => d.TargetId));
        Assert.Equal(EventLogSerializer.Serialize(result.Events), EventLogSerializer.Serialize(Run(units).Events));
        NeverShareACell(result);
    }

    [Fact]
    public void A_leap_lands_where_the_most_enemies_are_around()
    {
        var at = At(0, 0);
        var cluster = At(2, 3);
        var leap = Move(
            "leap", MobilityMode.LeapToCluster, MobilityPurpose.Engage, 4, new[] { Damage() },
            shape: ShapeType.Circle, affects: Affects.Enemies);

        var result = Run(Ring(cluster, 0, 2, 4).Append(Dummy(At(5, 0))).Prepend(Hero(at, Fighter(), leap)).ToArray());

        Assert.Equal(cluster, Moves(result)[0].To);
        Assert.Equal(3, result.Events.OfType<DamageEvent>().Count(d => d.T == 0 && d.SourceId == "leap"));
        NeverShareACell(result);
    }

    [Fact]
    public void A_rescue_pulls_the_hurt_friend_and_without_one_shields_the_caster()
    {
        var rescue = Move(
            "rescue", MobilityMode.PullAlly, MobilityPurpose.Rescue, 4, new[] { Shield() }, affects: Affects.Allies);
        var at = At(3, 1);
        var friendAt = At(3, 4);

        // A character: a companion is not worth a rescue on its own (task 43c).
        var friend = Friend(friendAt, startHp: 3000) with { Tags = Array.Empty<UnitTag>() };
        var saved = Run(Hero(at, Fighter(), rescue), friend, Dummy(friendAt.Neighbor(1)));

        var move = Moves(saved)[0];
        Assert.Equal((2, friendAt), (move.UnitId, move.From));
        Assert.Equal(1, move.To.DistanceTo(at));
        Assert.Contains(saved.Events.OfType<ShieldGainEvent>(), s => s.TargetId == 2 && s.SourceId == "rescue");
        NeverShareACell(saved);

        var alone = Run(Hero(at, Fighter(), rescue) with { StartHp = 4000 }, Dummy(At(3, 6)));

        Assert.Empty(Moves(alone));
        Assert.Contains(alone.Events.OfType<ShieldGainEvent>(), s => s.TargetId == 1 && s.SourceId == "rescue");
    }

    [Fact]
    public void A_friend_beside_the_caster_comes_along_when_there_is_room()
    {
        var at = At(3, 3);
        var result = Run(
            Ring(at, 1, 2, 3, 4, 5).Prepend(Friend(at.Neighbor(0)))
                .Prepend(Hero(at, Fighter(), Escape(5, carry: 1))).ToArray());

        var moves = Moves(result).Where(m => m.T == 0).ToList();
        Assert.Equal(new[] { 1, 2 }, moves.Select(m => m.UnitId));
        Assert.Equal(1, moves[1].To.DistanceTo(moves[0].To));
        NeverShareACell(result);
    }

    [Fact]
    public void With_no_room_beside_the_landing_cell_the_caster_goes_alone()
    {
        // Every cell is taken but the corner, so the friend has nowhere to land.
        var at = At(3, 3);
        var corner = At(0, 0);
        var taken = new HashSet<HexCell> { at, at.Neighbor(0), corner };
        var board = new Board(Exact.Board.Cols, Exact.Board.Rows);
        var units = board.Cells().Where(c => !taken.Contains(c)).Select(c => Dummy(c))
            .Prepend(Friend(at.Neighbor(0))).Prepend(Hero(at, Fighter(), Escape(9, carry: 1))).ToArray();

        var result = Run(units);

        var move = Moves(result)[0];
        Assert.Equal((1, corner), (move.UnitId, move.To));
        Assert.DoesNotContain(Moves(result), m => m.T == 0 && m.UnitId == 2);
        NeverShareACell(result);
    }
}
