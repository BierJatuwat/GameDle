using IdleRpg.Core;
using static IdleRpg.Tests.BattleSetup;

namespace IdleRpg.Tests;

/// <summary>Task 28: what took the place of the effects that gave MP back, on made-up data.</summary>
public class MpReplacementTests
{
    private static readonly CombatConfig Exact = Config with
    {
        VarianceMinBp = 10000, VarianceMaxBp = 10000, HitMaxBp = 10000,
    };

    private static UnitStats Caster(int hp = 10000) =>
        Stats(hp: hp, atk: 100, range: 4, accuracyBp: 10000) with { CritChanceBp = 0 };

    // Reaches everywhere, so it stays put, and hits once.
    private static UnitSpec Dummy(HexCell cell, int atk = 1) =>
        Enemy(cell, Stats(hp: 100000, atk: atk, range: 20, intervalMs: 1_000_000, accuracyBp: 10000)
            with { CritChanceBp = 0 });

    private static EffectDef Damage(int bp = 10000) =>
        new DamageEffect(AtkType.P, new ScaledValue(bp, 0), 1, 0, false, null, false);

    private static EquippedSkill Skill(
        string id, Affects affects, IReadOnlyList<EffectDef> effects, int cooldownMs,
        MobilityDef? mobility = null, int range = 4, params SkillTrait[] traits) =>
        new(
            new SkillDef(
                id, id, SkillKind.Active, Array.Empty<SkillClassDef>(), 1, SkillCategory.SingleDamage,
                NoteType.Attack, new[] { SkillTag.Spell }, cooldownMs, 0, 0, false,
                new TargetingDef(range, new ShapeDef(ShapeType.Single), affects, false), effects)
            {
                Mobility = mobility,
                Traits = traits,
            },
            1);

    private static UnitSpec Hero(UnitStats stats, params EquippedSkill[] skills) =>
        Player(At(3, 3), stats) with { Skills = skills };

    private static BattleResult Run(params UnitSpec[] units) =>
        BattleEngine.Run(Input(units) with { Config = Exact });

    private static List<CastEvent> Casts(BattleResult result, string id) =>
        result.Events.OfType<CastEvent>().Where(c => c.SkillId == id).ToList();

    [Fact]
    public void A_broken_shield_makes_the_next_damaging_spell_stronger_once()
    {
        var shield = Skill(
            "ward", Affects.Self, new EffectDef[] { new ShieldEffect(AtkType.P, new ScaledValue(10000, 0), 60000) },
            600000, traits: new SkillTrait(SkillTrait.NextSpellOnShieldBreak, 2000) { DurationMs = 5000 });
        var bolt = Skill("bolt", Affects.Enemies, new[] { Damage() }, 2000);

        var result = Run(Hero(Caster(), shield, bolt), Dummy(At(3, 3).Neighbor(0), atk: 500));

        var broke = result.Events.ToList().FindIndex(e => e is ShieldBreakEvent { Expired: false });
        var after = result.Events.Skip(broke).OfType<DamageEvent>()
            .Where(d => d.SourceId == "bolt").Select(d => d.Amount).Take(2);
        Assert.Equal(new[] { 120, 100 }, after);
    }

    [Theory]
    [InlineData(10000, 140, 500)]
    [InlineData(3000, 140, 500)]
    [InlineData(2999, 100, 0)]
    public void Hp_buys_damage_unless_the_caster_is_below_the_floor(int startHp, int damage, int paid)
    {
        var bite = Skill(
            "bite", Affects.Enemies, new[] { Damage() }, 600000,
            traits: new SkillTrait(SkillTrait.HpForDamage, 4000) { CostBp = 500, FloorBp = 3000 });

        var result = Run(Hero(Caster(), bite) with { StartHp = startHp }, Dummy(At(3, 3).Neighbor(0)));

        Assert.Equal(damage, result.Events.OfType<DamageEvent>().First(d => d.SourceId == "bite").Amount);
        var taken = (int)result.Events.OfType<DamageEvent>().Where(d => d.TargetId == 1).Sum(d => (long)d.Amount);
        Assert.Equal(startHp - paid - taken, result.Stats[0].HpLeft);
    }

    [Fact]
    public void A_cut_larger_than_what_is_left_only_readies_the_skill()
    {
        var sweep = Skill(
            "sweep", Affects.Enemies, new[] { Damage() }, 3000,
            traits: new SkillTrait(SkillTrait.CooldownCutOnHits, 60000) { Count = 1 });

        var result = Run(Hero(Caster(), sweep), Dummy(At(3, 3).Neighbor(0)));

        var casts = Casts(result, "sweep");
        Assert.InRange(casts[1].T - casts[0].T, 1, 2999);
    }

    [Theory]
    [InlineData(false, 20000)]
    [InlineData(true, 10000)]
    public void Dodging_a_big_attack_halves_the_wait(bool halves, int between)
    {
        var slam = new EquippedSkill(
            new SkillDef(
                "slam", "slam", SkillKind.Active, Array.Empty<SkillClassDef>(), 1, SkillCategory.AoeDamage,
                NoteType.Attack, new[] { SkillTag.Physical }, 10000, 0, 2000, true,
                new TargetingDef(10, new ShapeDef(ShapeType.Circle, Radius: 1), Affects.Enemies, true),
                new[] { Damage(10000) }),
            1);
        var traits = halves
            ? new[] { new SkillTrait(SkillTrait.CooldownLeftOnDodge, 5000) }
            : Array.Empty<SkillTrait>();
        var blink = Skill(
            "blink", Affects.Self, Array.Empty<EffectDef>(), 16000,
            new MobilityDef(MobilityPurpose.Escape, MobilityMode.SafeCell, MobilityStyle.Blink), 3, traits);

        var result = Run(Hero(Caster(), blink), Dummy(At(3, 6)) with { Skills = new[] { slam } });

        var moves = result.Events.OfType<MobilityEvent>().ToList();
        Assert.Equal(between, moves[1].T - moves[0].T);
    }
}
