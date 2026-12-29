using System;
using System.Collections.Generic;
using System.Linq;

namespace IdleRpg.Core;

/// <summary>Builds the fight for a stage number and preset (docs/stages/06).</summary>
public sealed class StageFactory
{
    private readonly StageConfig _stages;
    private readonly IReadOnlyList<EnemyDef> _enemies;
    private readonly CommonStats _common;
    private readonly CombatConfig _combat;

    public StageFactory(
        StageConfig stages, IReadOnlyList<EnemyDef> enemies, CommonStats common, CombatConfig combat)
    {
        _stages = stages;
        _enemies = enemies;
        _common = common;
        _combat = combat;
    }

    /// <summary>Compounded growth, rounded down at every stage.</summary>
    public int GrowthBp(int stage)
    {
        if (stage < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(stage), "Stages start at 1.");
        }

        long bp = Bp.One;
        for (var i = 1; i < stage; i++)
        {
            bp = checked(bp * _stages.GrowthBpPerStage) / Bp.One;
        }

        return checked((int)bp);
    }

    /// <summary>The enemy at a level: its own level 1 stats grown as a stage of that number would be.</summary>
    public UnitSpec EnemyAtLevel(string enemyId, int level, int hpScaleBp = Bp.One, int atkScaleBp = Bp.One)
    {
        var def = _enemies.FirstOrDefault(e => e.Id == enemyId)
            ?? throw new ArgumentException($"Unknown enemy '{enemyId}'.", nameof(enemyId));
        var growth = GrowthBp(level);
        return Unit(def, Scale(def.BaseHp, growth, hpScaleBp), Scale(def.BaseAtk, growth, atkScaleBp));
    }

    /// <summary>
    /// The fight against an encounter at a level. Entries without cells stand as counted presets do:
    /// those who fight hand to hand in the front spawn row, the others at the back.
    /// </summary>
    public BattleInput CreateEncounter(Encounter encounter, int level, IReadOnlyList<UnitSpec> players, ulong seed)
    {
        var rng = new Pcg32(seed);
        var waves = encounter.Waves.Select(w => (w.EnterWhenLeft, Units: Wave(w, level, rng))).ToList();
        var first = waves.Count > 0 ? waves[0].Units : new List<UnitSpec>();
        var cap = _stages.MaxEnemiesOnBoard;
        return new BattleInput(
            _combat, players.Concat(first.Take(cap)).ToList(), first.Skip(cap).ToList(), _stages.SpawnRows, cap, seed)
        {
            Waves = waves.Skip(1).Select(w => new BattleWave(w.EnterWhenLeft, w.Units)).ToList(),
        };
    }

    /// <summary>A level kept within what content may ask for.</summary>
    public static int ClampLevel(int level) => Math.Max(1, Math.Min(ContentValidator.MaxLevel, level));

    private List<UnitSpec> Wave(EncounterWave wave, int level, Pcg32 rng)
    {
        var front = Columns(rng);
        var back = Columns(rng);
        var named = wave.Enemies.SelectMany(e => e.Cells).ToList();
        var units = new List<UnitSpec>();
        foreach (var entry in wave.Enemies)
        {
            var at = ClampLevel(level + entry.LevelOffset);
            for (var i = 0; i < entry.Count; i++)
            {
                var unit = EnemyAtLevel(entry.Enemy, at, entry.HpScaleBp, entry.AtkScaleBp);
                if (i < entry.Cells.Count)
                {
                    unit = unit with { StartCell = entry.Cells[i] };
                }
                else
                {
                    var melee = unit.Stats.AttackRange <= 1;
                    var columns = melee ? front : back;
                    var row = _stages.SpawnRows[melee ? 0 : _stages.SpawnRows.Count - 1];
                    while (columns.Count > 0)
                    {
                        var cell = HexCell.FromOffset(columns.Dequeue(), row);
                        if (!named.Contains(cell))
                        {
                            unit = unit with { StartCell = cell };
                            break;
                        }
                    }
                }

                units.Add(unit);
            }
        }

        return units;
    }

    public BattleInput Create(int stage, string presetId, IReadOnlyList<UnitSpec> players, ulong seed)
    {
        var preset = _stages.Presets.FirstOrDefault(p => p.Id == presetId)
            ?? throw new ArgumentException($"Unknown preset '{presetId}'.", nameof(presetId));
        var growth = GrowthBp(stage);
        var rng = new Pcg32(seed);

        var enemies = new List<UnitSpec>();
        if (preset.Composition[0].Count > 0)
        {
            enemies = Formation(preset, growth, rng);
        }
        else
        {
            for (var i = 0; i < preset.Count; i++)
            {
                var enemy = Enemy(Pick(preset, rng), preset, growth);
                enemies.Add(i == 0 && preset.StartCol is { } col && preset.StartRow is { } row
                    ? enemy with { StartCell = HexCell.FromOffset(col, row) }
                    : enemy);
            }
        }

        var cap = _stages.MaxEnemiesOnBoard;
        return new BattleInput(
            _combat, players.Concat(enemies.Take(cap)).ToList(), enemies.Skip(cap).ToList(),
            _stages.SpawnRows, cap, seed);
    }

    // Exactly the counted enemies, in the order listed: those who fight hand to hand in the front
    // spawn row and those who reach farther in the back row, on columns drawn from the seed.
    private List<UnitSpec> Formation(StagePreset preset, int growthBp, Pcg32 rng)
    {
        var front = Columns(rng);
        var back = Columns(rng);
        var units = new List<UnitSpec>();
        foreach (var entry in preset.Composition)
        {
            var def = _enemies.First(e => e.Id == entry.EnemyId);
            for (var i = 0; i < entry.Count; i++)
            {
                var melee = def.AttackRange <= 1;
                var columns = melee ? front : back;
                var row = _stages.SpawnRows[melee ? 0 : _stages.SpawnRows.Count - 1];
                var unit = Enemy(def, preset, growthBp);

                // A row with no column left lets the engine place the rest.
                if (columns.Count > 0)
                {
                    unit = unit with { StartCell = HexCell.FromOffset(columns.Dequeue(), row) };
                }

                units.Add(unit);
            }
        }

        return units;
    }

    private Queue<int> Columns(Pcg32 rng)
    {
        var columns = Enumerable.Range(0, _combat.Board.Cols).ToArray();
        for (var i = columns.Length - 1; i > 0; i--)
        {
            var j = rng.NextInt(0, i);
            (columns[i], columns[j]) = (columns[j], columns[i]);
        }

        return new Queue<int>(columns);
    }

    private EnemyDef Pick(StagePreset preset, Pcg32 rng)
    {
        var entry = preset.Composition[0];
        if (preset.Composition.Count > 1)
        {
            var roll = rng.NextInt(1, preset.Composition.Sum(c => c.Weight));
            foreach (var candidate in preset.Composition)
            {
                entry = candidate;
                roll -= candidate.Weight;
                if (roll <= 0)
                {
                    break;
                }
            }
        }

        return _enemies.First(e => e.Id == entry.EnemyId);
    }

    // Stats the enemy data does not name are the same as a character's.
    private UnitSpec Enemy(EnemyDef def, StagePreset preset, int growthBp) =>
        Unit(def, Scale(preset.Hp, growthBp, def.HpScaleBp), Scale(preset.Atk, growthBp, def.AtkScaleBp));

    private UnitSpec Unit(EnemyDef def, int hp, int pAtk)
    {
        var stats = new UnitStats(
            hp, pAtk, 0, _common.AccuracyBp, def.EvasionBp, def.Armor, def.MagicResist, _common.CritChanceBp,
            _common.CritDamageBp, def.AttackRange, _common.AttackIntervalMs,
            (int)Bp.Mul(_common.MoveMsPerHex, def.MoveMsScaleBp),
            StatusPowerBp: _common.StatusPowerBp, StatusResistBp: _common.StatusResistBp);
        return new UnitSpec(Side.Enemy, def.Id, stats, def.Behavior, AtkType.P, def.Tags)
        {
            Skills = def.Skills.Select(Skill).ToList(),
        };
    }

    private static int Scale(int value, int growthBp, int scaleBp) =>
        (int)Math.Max(1, Math.Min(int.MaxValue, Bp.Mul(Bp.Mul(value, growthBp), scaleBp)));

    private static EquippedSkill Skill(EnemySkillDef skill) =>
        new EquippedSkill(
            new SkillDef(
                skill.Id, skill.Id, SkillKind.Active, Array.Empty<SkillClassDef>(), 1, skill.Category, null,
                skill.Tags, skill.CooldownMs, skill.CastTimeMs, skill.IsBig,
                skill.Targeting, skill.Effects),
            1,
            skill.AllyHpBelowBp is { } below ? new SkillConditions { AllyHpBelowBp = below } : null,
            skill.InitialCooldownMs);
}
