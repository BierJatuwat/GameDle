using IdleRpg.Core;
using static IdleRpg.Tests.BattleSetup;

namespace IdleRpg.Tests;

/// <summary>Task 25: nobody walks into a big cast, and the player's side keeps off enemy areas.</summary>
public class DangerTests
{
    private static readonly CombatConfig Exact = Config with
    {
        VarianceMinBp = 10000, VarianceMaxBp = 10000, HitMaxBp = 10000,
    };

    private const int WallRow = 4;

    private static UnitStats Body(int range = 1, int hp = 100000) =>
        Stats(hp: hp, atk: 100, range: range, accuracyBp: 10000) with { CritChanceBp = 0, MaxMp = 100 };

    private static EffectDef Damage(int bp = 10000) =>
        new DamageEffect(AtkType.P, new ScaledValue(bp, 0), 1, 0, false, null, false);

    private static EquippedSkill Skill(
        string id, TargetingDef targeting, bool isBig, int castMs, IReadOnlyList<EffectDef> effects,
        int initialCooldownMs = 0) =>
        new(
            new SkillDef(
                id, id, SkillKind.Active, Array.Empty<SkillClassDef>(), 1, SkillCategory.SingleDamage,
                NoteType.Attack, new[] { SkillTag.Physical }, 60000, 0, castMs, isBig, targeting, effects),
            1);

    // A row of cells centred on the target: ground that burns, or a big cast about to land.
    private static EquippedSkill Wall(int width, int lingerMs = 0, int castMs = 0) =>
        Skill(
            "wall",
            new TargetingDef(20, new ShapeDef(ShapeType.Wall, Width: width), Affects.Enemies, true),
            isBig: castMs > 0, castMs,
            lingerMs > 0
                ? new EffectDef[] { new AreaEffect(lingerMs, 1000, new[] { Damage(100) }) }
                : new[] { Damage(100) });

    private static UnitSpec Hero(HexCell cell, int range = 1, params EquippedSkill[] skills) =>
        Player(cell, Body(range)) with { Skills = skills };

    private static UnitSpec Boss(HexCell cell, EquippedSkill skill, int hp = 100000) =>
        Enemy(cell, Body(range: 20, hp: hp) with { PAtk = 1, MAtk = 1, AttackIntervalMs = 1_000_000 }) with
        {
            Skills = new[] { skill },
        };

    private static BattleResult Run(params UnitSpec[] units) =>
        BattleEngine.Run(Input(units) with { Config = Exact });

    // Every place a unit walked or moved itself to, with the time.
    private static List<(int TimeMs, HexCell Cell)> Steps(BattleResult result, int unit) =>
        result.Events.Select(e => e switch
            {
                MoveEvent m when m.UnitId == unit => (e.T, m.To),
                MobilityEvent m when m.UnitId == unit => (e.T, m.To),
                _ => ((int TimeMs, HexCell Cell)?)null,
            })
            .Where(s => s is not null)
            .Select(s => s!.Value)
            .ToList();

    private static int Row(HexCell cell) => Enumerable.Range(0, 8).First(r =>
        Enumerable.Range(0, 7).Any(c => At(c, r) == cell));

    // The hero stands back and the bait draws the wall down its own row.
    private static UnitSpec[] Field(EquippedSkill wall, int heroCol = 3) => new[]
    {
        Hero(At(heroCol, 0)),
        Hero(At(3, WallRow), range: 20),
        Boss(At(3, 7), wall),
    };

    [Fact]
    public void After_dodging_a_big_cast_a_unit_does_not_walk_back_in()
    {
        var slam = Skill(
            "slam",
            new TargetingDef(10, new ShapeDef(ShapeType.Circle, Radius: 1), Affects.Enemies, true),
            isBig: true, castMs: 3000, new[] { Damage(100000) });
        var tumble = Skill(
            "tumble", new TargetingDef(2, new ShapeDef(ShapeType.Single), Affects.Self, false),
            isBig: false, castMs: 0, Array.Empty<EffectDef>());
        tumble = tumble with
        {
            Def = tumble.Def with
            {
                Category = SkillCategory.Mobility,
                Mobility = new MobilityDef(MobilityPurpose.Escape, MobilityMode.SafeCell, MobilityStyle.Roll, 0),
            },
        };

        var result = Run(Hero(At(3, 3), skills: tumble), Boss(At(3, 6), slam));

        var cast = result.Events.OfType<CastStartEvent>().First(e => e.SkillId == "slam");
        Assert.DoesNotContain(result.Events.OfType<DamageEvent>(), d => d.SourceId == "slam" && d.TargetId == 1);
        // It still goes to the boss once the slam has landed.
        Assert.Contains(Steps(result, 1), s => s.TimeMs >= cast.T + 3000);
        Assert.Contains(result.Events.OfType<BasicAttackEvent>(), a => a.UnitId == 1);
    }

    [Fact]
    public void A_lingering_area_is_walked_round_when_there_is_a_way()
    {
        var result = Run(Field(Wall(width: 5, lingerMs: 30000)));

        var steps = Steps(result, 1);
        Assert.Contains(steps, s => Row(s.Cell) > WallRow);
        Assert.DoesNotContain(result.Events.OfType<DamageEvent>(), d => d.SourceId == "wall" && d.TargetId == 1);
    }

    [Fact]
    public void A_unit_standing_in_a_lingering_area_walks_out()
    {
        var result = Run(Field(Wall(width: 7, lingerMs: 30000)));

        var steps = Steps(result, 2).Where(s => s.TimeMs < 30000).ToList();
        Assert.Single(steps);
        Assert.NotEqual(WallRow, Row(steps[0].Cell));
        Assert.DoesNotContain(result.Events.OfType<DamageEvent>(), d => d.SourceId == "wall" && d.TargetId == 2);
    }

    [Fact]
    public void With_no_way_round_it_waits_and_then_walks_through()
    {
        var result = Run(Field(Wall(width: 7, lingerMs: 30000)));

        var steps = Steps(result, 1);
        var first = steps.First(s => Row(s.Cell) >= WallRow);
        Assert.True(first.TimeMs >= Config.Behavior.HazardWaitMs, $"entered at {first.TimeMs}");
        Assert.True(first.TimeMs < 30000, "waited for the area to end");
        Assert.Contains(result.Events.OfType<BasicAttackEvent>(), a => a.UnitId == 1);
    }

    [Fact]
    public void A_big_cast_is_never_walked_into_and_an_interrupted_one_frees_the_ground()
    {
        // The bait wears the caster down long before the cast lands, a second enemy stands beyond the row.
        var result = Run(
            Hero(At(3, 0)),
            Hero(At(3, WallRow), range: 20),
            Boss(At(3, 7), Wall(width: 7, castMs: 60000), hp: 300),
            Enemy(At(6, 7), Body(range: 20) with { PAtk = 1, MAtk = 1, AttackIntervalMs = 1_000_000 }));

        var death = result.Events.OfType<DeathEvent>().First(d => d.UnitId == 3);
        var first = Steps(result, 1).First(s => Row(s.Cell) >= WallRow);
        Assert.True(first.TimeMs >= death.T, $"entered at {first.TimeMs}, caster died at {death.T}");
        Assert.True(first.TimeMs < death.T + 2000, $"entered only at {first.TimeMs}");
        // Standing in it with no dodge skill: it stays.
        Assert.DoesNotContain(Steps(result, 2), s => s.TimeMs < death.T);
    }

    [Fact]
    public void Enemies_still_walk_into_the_players_areas()
    {
        var result = Run(
            Hero(At(3, 0), range: 20, Wall(width: 7, lingerMs: 30000)),
            Enemy(At(3, WallRow), Body()));

        Assert.NotEmpty(Steps(result, 2));
        Assert.Contains(result.Events.OfType<DamageEvent>(), d => d.SourceId == "wall" && d.TargetId == 2);
    }
}
