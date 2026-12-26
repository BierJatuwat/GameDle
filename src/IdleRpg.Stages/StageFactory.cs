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

    public BattleInput Create(int stage, string presetId, IReadOnlyList<UnitSpec> players, ulong seed)
    {
        var preset = _stages.Presets.FirstOrDefault(p => p.Id == presetId)
            ?? throw new ArgumentException($"Unknown preset '{presetId}'.", nameof(presetId));
        var growth = GrowthBp(stage);
        var rng = new Pcg32(seed);

        var enemies = new List<UnitSpec>();
        for (var i = 0; i < preset.Count; i++)
        {
            var enemy = Enemy(Pick(preset, rng), preset, growth);
            enemies.Add(i == 0 && preset.StartCol is { } col && preset.StartRow is { } row
                ? enemy with { StartCell = HexCell.FromOffset(col, row) }
                : enemy);
        }

        var cap = _stages.MaxEnemiesOnBoard;
        return new BattleInput(
            _combat, players.Concat(enemies.Take(cap)).ToList(), enemies.Skip(cap).ToList(),
            _stages.SpawnRows, cap, seed);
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
    private UnitSpec Enemy(EnemyDef def, StagePreset preset, int growthBp)
    {
        var hp = Scale(preset.Hp, growthBp, def.HpScaleBp);
        var pAtk = Scale(preset.Atk, growthBp, def.AtkScaleBp);
        var stats = new UnitStats(
            hp, pAtk, 0, _common.AccuracyBp, def.EvasionBp, def.Armor, def.MagicResist, _common.CritChanceBp,
            _common.CritDamageBp, def.AttackRange, _common.AttackIntervalMs, _common.MoveMsPerHex,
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
                skill.Id, skill.Id, SkillKind.Active, Array.Empty<SkillClassDef>(), 1, null, null,
                new[] { SkillTag.Physical }, skill.CooldownMs, 0, skill.CastTimeMs, skill.IsBig,
                skill.Targeting, skill.Effects),
            1, InitialCooldownMs: skill.InitialCooldownMs);
}
