using IdleRpg.Core;
using static IdleRpg.Tests.BattleSetup;

namespace IdleRpg.Tests;

/// <summary>Task 27: what the forms of a skill need from the engine, on made-up data.</summary>
public class WeaponFormTests
{
    private static readonly CombatConfig Exact = Config with
    {
        VarianceMinBp = 10000, VarianceMaxBp = 10000, HitMaxBp = 10000,
    };

    private static UnitStats Archer(int mp = 100, int crit = 0) =>
        Stats(hp: 100000, atk: 100, range: 4, accuracyBp: 10000) with { CritChanceBp = crit, MaxMp = mp };

    // Never attacks to speak of and reaches everywhere, so it stays put.
    private static UnitSpec Dummy(HexCell cell, int hp = 100000) =>
        Enemy(cell, Stats(hp: hp, atk: 1, range: 20, intervalMs: 1_000_000));

    private static EffectDef Damage(int bp = 10000) =>
        new DamageEffect(AtkType.P, new ScaledValue(bp, 0), 1, 0, false, null, false);

    private static EquippedSkill Skill(
        string id, int range, ShapeDef shape, IReadOnlyList<EffectDef> effects, MobilityDef? mobility = null,
        int cooldownMs = 600000, int mp = 10, int castMs = 0, params SkillTrait[] traits) =>
        new(
            new SkillDef(
                id, id, SkillKind.Active, Array.Empty<SkillClassDef>(), 1, SkillCategory.SingleDamage,
                NoteType.Attack, new[] { SkillTag.Physical }, cooldownMs, mp, castMs, false,
                new TargetingDef(range, shape, Affects.Enemies, false), effects)
            {
                Mobility = mobility,
                Traits = traits,
            },
            1);

    private static EquippedSkill Charge() => Skill(
        "charge", 4, new ShapeDef(ShapeType.Line, Length: 4), new[] { Damage() },
        new MobilityDef(MobilityPurpose.Engage, MobilityMode.ShootThenRetreat, MobilityStyle.Dash) { Retreat = 2 });

    private static EquippedSkill Leap() => Skill(
        "leap", 4, new ShapeDef(ShapeType.Circle, Radius: 1), new[] { Damage() },
        new MobilityDef(MobilityPurpose.Engage, MobilityMode.RetreatThenShoot, MobilityStyle.Leap) { Retreat = 3 });

    private static UnitSpec Hero(HexCell cell, UnitStats stats, params EquippedSkill[] skills) =>
        Player(cell, stats) with { Skills = skills };

    private static BattleResult Run(params UnitSpec[] units) =>
        BattleEngine.Run(Input(units) with { Config = Exact });

    private static int IndexOf<T>(BattleResult result, Func<T, bool>? match = null)
        where T : BattleEvent =>
        result.Events.ToList().FindIndex(e => e is T found && (match is null || match(found)));

    private static List<DamageEvent> Hits(BattleResult result, string source) =>
        result.Events.OfType<DamageEvent>().Where(d => d.SourceId == source).ToList();

    [Fact]
    public void Shooting_then_retreating_hits_first_and_steps_away()
    {
        var at = At(3, 3);
        var result = Run(Hero(at, Archer(), Charge()), Dummy(at.Neighbor(0)));

        var move = result.Events.OfType<MobilityEvent>().First();
        Assert.True(IndexOf<DamageEvent>(result, d => d.SourceId == "charge")
            < IndexOf<MobilityEvent>(result));
        Assert.InRange(move.From.DistanceTo(move.To), 1, 2);
        Assert.True(move.To.DistanceTo(at.Neighbor(0)) > 1);
    }

    [Fact]
    public void Retreating_then_shooting_moves_before_it_hits()
    {
        var at = At(3, 3);
        var result = Run(Hero(at, Archer(), Leap()), Dummy(at.Neighbor(0)));

        var move = result.Events.OfType<MobilityEvent>().First();
        Assert.True(IndexOf<MobilityEvent>(result) < IndexOf<DamageEvent>(result, d => d.SourceId == "leap"));
        Assert.True(move.To.DistanceTo(at.Neighbor(0)) > 1);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void With_nowhere_better_to_go_it_shoots_from_where_it_is(bool after)
    {
        var at = At(3, 3);
        // Every cell it could step back to is taken.
        var crowd = new Board(8, 7).Cells().Where(c => c != at && c.DistanceTo(at) <= 3).Select(c => Dummy(c));
        var result = Run(crowd.Prepend(Hero(at, Archer(), after ? Charge() : Leap())).ToArray());

        Assert.NotEmpty(Hits(result, after ? "charge" : "leap"));
        Assert.Empty(result.Events.OfType<MobilityEvent>());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_retreat_never_ends_under_a_coming_blow(bool after)
    {
        var at = At(3, 3);
        var slam = Skill(
            "slam", 10, new ShapeDef(ShapeType.Circle, Radius: 1), new[] { Damage(1) }, mp: 0, castMs: 5000);
        var big = slam.Def with { IsBig = true, Targeting = slam.Def.Targeting! with { LockCellAtCastStart = true } };
        // The hero is busy while the blow is being aimed, then moves.
        var wait = Skill("wait", 4, new ShapeDef(ShapeType.Single), new[] { Damage(1) }, mp: 0, castMs: 500);
        var result = Run(
            Hero(at, Archer(), wait, after ? Charge() : Leap()),
            Dummy(at.Neighbor(0)) with { Skills = new[] { new EquippedSkill(big, 1) } });

        var move = result.Events.OfType<MobilityEvent>().First();
        Assert.True(move.To.DistanceTo(at) > 1);
    }

    [Fact]
    public void Emerging_behind_a_target_keeps_the_distance_asked_for()
    {
        var at = At(2, 3);
        var target = At(4, 3);
        var step = Skill(
            "step", 12, new ShapeDef(ShapeType.Single),
            new[] { new DisplaceEffect(DisplaceMode.EmergeBehind, 4) { MinDistance = 3 }, Damage() });
        var result = Run(Hero(at, Archer(), step), Dummy(target));

        var jump = Assert.Single(result.Events.OfType<JumpEvent>());
        Assert.InRange(jump.To.DistanceTo(target), 3, 4);
        Assert.NotEmpty(Hits(result, "step"));
    }

    [Fact]
    public void A_rooted_unit_cannot_walk_but_still_attacks()
    {
        var pin = Skill(
            "pin", 12, new ShapeDef(ShapeType.Single),
            new[] { new StatusEffect(StatusId.Root, 5000, 0, new ScaledValue(10000, 0)) });
        var walker = Enemy(At(6, 3), Stats(hp: 100000, atk: 1, range: 1, moveMs: 500));
        var result = Run(Hero(At(1, 3), Archer(), pin), walker);

        Assert.DoesNotContain(result.Events.OfType<MoveEvent>(), m => m.UnitId == 2 && m.T < 5000);
    }

    [Theory]
    [InlineData(2, 10 * 5000 / 10000)]
    [InlineData(3, 0)]
    public void Enough_targets_give_part_of_the_mp_back(int needed, int back)
    {
        var at = At(3, 3);
        var burst = Skill(
            "burst", 0, new ShapeDef(ShapeType.Circle, Radius: 1), new[] { Damage() }, mp: 10,
            traits: new SkillTrait(SkillTrait.RefundMpOnHits, 5000) { Count = needed });
        var result = Run(Hero(at, Archer(), burst), Dummy(at.Neighbor(0)), Dummy(at.Neighbor(3)));

        var gained = result.Events.OfType<MpChangeEvent>().Where(e => e.UnitId == 1).ToList();
        Assert.Equal(back > 0 ? 90 + back : 90, gained[back > 0 ? 1 : 0].Mp);
    }

    [Fact]
    public void The_nearest_of_a_line_and_a_marked_target_take_more()
    {
        var at = At(1, 3);
        var line = Skill(
            "line", 4, new ShapeDef(ShapeType.Line, Length: 4), new[] { Damage() },
            traits: new SkillTrait(SkillTrait.FirstHitBonus, 5000));
        var result = Run(Hero(at, Archer(), line), Dummy(at.Neighbor(0).Neighbor(0)), Dummy(at.Neighbor(0)));

        var amounts = Hits(result, "line").OrderBy(h => h.TargetId).Select(h => h.Amount).ToArray();
        Assert.True(amounts[1] > amounts[0]);

        var slow = new StatusEffect(StatusId.Slow, 9000, 3000, new ScaledValue(10000, 0));
        var mark = Skill("mark", 4, new ShapeDef(ShapeType.Single), new EffectDef[] { slow }, mp: 0);
        var strike = Skill(
            "strike", 4, new ShapeDef(ShapeType.Single), new[] { Damage() },
            traits: new SkillTrait(SkillTrait.BonusVsStatused, 3000));
        var plain = Hits(Run(Hero(at, Archer(), strike), Dummy(at.Neighbor(0))), "strike")[0].Amount;
        var marked = Hits(Run(Hero(at, Archer(), mark, strike), Dummy(at.Neighbor(0))), "strike")[0].Amount;
        Assert.True(marked > plain);
    }

    [Theory]
    [InlineData(SkillTrait.CooldownCutOnCrit, 100000)]
    [InlineData(SkillTrait.ResetCooldownOnKill, 0)]
    public void A_critical_hit_or_a_kill_brings_the_skill_back_sooner(string trait, int targetHp)
    {
        var at = At(3, 3);
        var kill = trait == SkillTrait.ResetCooldownOnKill;
        var shot = Skill(
            "shot", 8, new ShapeDef(ShapeType.Single), new[] { Damage() }, cooldownMs: 3000, mp: 0,
            traits: new SkillTrait(trait, 1000));
        var result = Run(
            Hero(at, Archer(crit: kill ? 0 : 10000), shot),
            Dummy(At(5, 3), kill ? 10 : targetHp), Dummy(At(6, 3), kill ? 10 : targetHp));

        var casts = result.Events.OfType<CastEvent>().Where(e => e.SkillId == "shot").ToList();
        Assert.True(casts[1].T - casts[0].T < 3000);
    }
}
