using IdleRpg.Core;
using IdleRpg.Data;
using static IdleRpg.Tests.BattleSetup;

namespace IdleRpg.Tests;

/// <summary>Heroes of a chosen tier, with stand-in skills for classes that have none yet.</summary>
internal static class TierSetup
{
    public const int Huge = 100_000;

    public static readonly GameData Game = GameData.Load(TestPaths.Data);

    public static readonly CombatConfig Exact = Config with
    {
        VarianceMinBp = 10000, VarianceMaxBp = 10000, HitMaxBp = 10000, StatusMaxBp = 10000,
    };

    /// <summary>The class level that reaches each tier, I to V.</summary>
    public static int Levels(int tier) => Game.ClassTiers.TierClassLevels[tier - 1];

    public static SkillDef Stand(
        string id, ClassId classId, NoteType note = NoteType.Attack,
        SkillCategory category = SkillCategory.SingleDamage, SkillTag kind = SkillTag.Physical,
        int cooldownMs = 4000, Affects affects = Affects.Enemies, int range = 10, bool big = false,
        params EffectDef[] effects) =>
        new(
            id, id, SkillKind.Active,
            new[] { new SkillClassDef(classId, 1, Array.Empty<SkillRequirement>()) },
            20, category, note, new[] { kind }, cooldownMs, 0, 0, big,
            new TargetingDef(affects == Affects.Self ? 0 : range, new ShapeDef(ShapeType.Single), affects, false),
            effects);

    public static EffectDef Damage(int bp = 10000, AtkType atk = AtkType.P) =>
        new DamageEffect(atk, new ScaledValue(bp, 0), 1, 0, false, null, false);

    /// <summary>A hero whose attacks are 100, never missing or critting.</summary>
    public static UnitSpec Hero(
        ClassId[] history, string[]? subclasses = null, SkillDef[]? skills = null, HexCell? at = null,
        string[]? uses = null)
    {
        var all = Game.Skills.Concat(skills ?? Array.Empty<SkillDef>()).ToList();
        var factory = new UnitFactory(
            all, Game.ClassStats, Game.ClassTiers, Game.Combat, new BaseStatCalculator(Game.ClassStats));
        var own = (skills ?? Array.Empty<SkillDef>()).Select(s => new SkillLevel(s.Id, 1)).ToList();
        var build = new CharacterBuild(
            "hero", history, own, own.Select(s => new LoadoutEntry(s.SkillId)).ToList())
        {
            Subclasses = subclasses is null
                ? new Dictionary<ClassId, IReadOnlyList<string>>()
                : new Dictionary<ClassId, IReadOnlyList<string>> { [history[0]] = subclasses },
            GaugeUses = uses?.Select(u => new GaugeUseChoice(u)).ToList(),
        };
        var spec = factory.Create(build, at ?? At(3, 3));
        return spec with
        {
            // Stands and fights, so that a test decides where everyone is.
            Behavior = Behavior.Frontline,
            Stats = spec.Stats with
            {
                PAtk = 100, MAtk = 100, AccuracyBp = 10000, CritChanceBp = 0, MaxHp = 1000, Armor = 0,
                MagicResist = 0, EvasionBp = 0, AttackRange = 1,
            },
        };
    }

    public static UnitSpec Hero(
        ClassId classId, int tier, string[]? subclasses = null, SkillDef[]? skills = null, HexCell? at = null) =>
        Hero(Enumerable.Repeat(classId, Levels(tier)).ToArray(), subclasses, skills, at);

    public static UnitSpec Dummy(HexCell cell, int hp = Huge, int atk = 1, int intervalMs = 1_000_000) =>
        Enemy(cell, Stats(hp: hp, atk: atk, range: 20, intervalMs: intervalMs));

    /// <summary>An enemy that starts a big cast at once and is still casting after a while.</summary>
    public static UnitSpec BigCaster(HexCell cell, int castMs = 30_000) =>
        Dummy(cell) with
        {
            Skills = new[]
            {
                new EquippedSkill(
                    Stand("big", ClassId.Fighter, big: true, effects: Damage()) with { CastTimeMs = castMs }, 1),
            },
        };

    /// <summary>The cell in front of the hero.</summary>
    public static HexCell Front(int steps = 1) => At(3, 3).Offset(1, steps);

    public static IReadOnlyList<BattleEvent> Fight(params UnitSpec[] units) =>
        BattleEngine.Run(Input(units) with { Config = Exact }).Events;
}
