using System;
using System.Collections.Generic;
using System.Linq;

namespace IdleRpg.Core;

public sealed record SkillLevel(string SkillId, int Level);

/// <summary>An active skill in priority order. Null Conditions means the category default.</summary>
public sealed record LoadoutEntry(string SkillId, SkillConditions? Conditions = null);

/// <summary>A gauge use the player opened. Null Condition means "whenever the gauge is full".</summary>
public sealed record GaugeUseChoice(string UseId, SkillConditions? Condition = null);

/// <summary>Everything the player decides about a character before a fight.</summary>
public sealed record CharacterBuild(
    string Name,
    IReadOnlyList<ClassId> ClassLevels,
    IReadOnlyList<SkillLevel> SkillLevels,
    IReadOnlyList<LoadoutEntry> Loadout)
{
    /// <summary>Null takes the first class's default.</summary>
    public Behavior? Behavior { get; init; }

    public SkillTag? Element { get; init; }

    /// <summary>In priority order; null opens each class's base mechanic.</summary>
    public IReadOnlyList<GaugeUseChoice>? GaugeUses { get; init; }
}

/// <summary>Turns a build into a unit for a fight, rejecting builds the rules do not allow.</summary>
public sealed class UnitFactory
{
    private static readonly SkillTag[] Elements =
    {
        SkillTag.Fire, SkillTag.Cold, SkillTag.Lightning, SkillTag.Radiant, SkillTag.Necrotic,
        SkillTag.Thunder, SkillTag.Force, SkillTag.Psychic, SkillTag.Poison,
    };

    private readonly IReadOnlyList<SkillDef> _skills;
    private readonly ClassBaseStats _classes;
    private readonly ClassTiers _tiers;
    private readonly CombatConfig _config;
    private readonly IUnitStatCalculator _stats;

    public UnitFactory(
        IReadOnlyList<SkillDef> skills, ClassBaseStats classes, ClassTiers tiers, CombatConfig config,
        IUnitStatCalculator stats)
    {
        _skills = skills;
        _classes = classes;
        _tiers = tiers;
        _config = config;
        _stats = stats;
    }

    public UnitSpec Create(CharacterBuild build, HexCell startCell)
    {
        var stats = _stats.Calculate(build.ClassLevels);
        var first = _classes.Classes[build.ClassLevels[0]];
        return new UnitSpec(
            Side.Player, build.Name, stats, build.Behavior ?? first.DefaultBehavior, first.BasicAttackAtk,
            Array.Empty<UnitTag>(), startCell)
        {
            Skills = Skills(build),
            Gauges = Gauges(build),
        };
    }

    private IReadOnlyList<EquippedSkill> Skills(CharacterBuild build)
    {
        foreach (var learned in build.SkillLevels)
        {
            var skill = Find(learned.SkillId);
            Require(build.SkillLevels.Count(s => s.SkillId == skill.Id) == 1, $"'{skill.Id}' is listed twice");
            Require(learned.Level >= 0 && learned.Level <= skill.MaxLevel, $"'{skill.Id}' level {learned.Level}");
            Require(
                learned.Level == 0 || skill.Classes.Any(c => Unlocked(build, c)),
                $"'{skill.Id}' is not unlocked by these classes and prerequisites");
        }

        Require(build.Loadout.Count <= _config.MaxActiveSlots, "too many active skills");
        var equipped = new List<EquippedSkill>();
        foreach (var entry in build.Loadout)
        {
            var skill = Find(entry.SkillId);
            var level = LevelOf(build, skill.Id);
            Require(skill.Kind == SkillKind.Active && level >= 1, $"'{skill.Id}' cannot be equipped");
            Require(equipped.All(e => e.Def.Id != skill.Id), $"'{skill.Id}' is equipped twice");
            equipped.Add(new EquippedSkill(skill, level, entry.Conditions));
        }

        // Every learned passive is always on, in data order.
        foreach (var skill in _skills.Where(s => s.Kind == SkillKind.Passive))
        {
            var level = LevelOf(build, skill.Id);
            if (level < 1)
            {
                continue;
            }

            var needsElement = skill.Effects.Any(e => e is ModifierEffect { Choice: "element" });
            Require(
                !needsElement || (build.Element is { } element && Elements.Contains(element)),
                $"'{skill.Id}' needs an element");
            equipped.Add(new EquippedSkill(skill, level) { Element = needsElement ? build.Element : null });
        }

        return equipped;
    }

    private IReadOnlyList<EquippedGauge> Gauges(CharacterBuild build)
    {
        var owned = new List<(GaugeDef Def, int Tier)>();
        foreach (var classId in build.ClassLevels.Distinct())
        {
            var tier = _tiers.TierFor(build.ClassLevels.Count(c => c == classId));
            owned.AddRange(_tiers.Gauges.Where(g => g.Class == classId && tier > 0).Select(g => (g, tier)));
        }

        var choices = build.GaugeUses
            ?? owned.SelectMany(g => g.Def.Uses.Where(u => u.IsBase))
                .Select(u => new GaugeUseChoice(u.Id))
                .Take(_config.MaxGaugeUses)
                .ToList();
        Require(choices.Count <= _config.MaxGaugeUses, "too many gauge uses");
        foreach (var choice in choices)
        {
            Require(
                owned.Any(g => g.Def.Uses.Any(u => u.Id == choice.UseId && u.MinTier <= g.Tier)),
                $"gauge use '{choice.UseId}' is not available");
        }

        return owned
            .Select(g => new EquippedGauge(
                g.Def, g.Tier, choices.Where(c => g.Def.Uses.Any(u => u.Id == c.UseId)).ToList()))
            .ToList();
    }

    private SkillDef Find(string id)
    {
        var skill = _skills.FirstOrDefault(s => s.Id == id);
        Require(skill is not null, $"unknown skill '{id}'");
        return skill!;
    }

    private static int LevelOf(CharacterBuild build, string skillId) =>
        build.SkillLevels.FirstOrDefault(s => s.SkillId == skillId)?.Level ?? 0;

    private bool Unlocked(CharacterBuild build, SkillClassDef tree) =>
        build.ClassLevels.Count(c => c == tree.Class) >= tree.UnlockLevel
        && tree.Requires.All(r => r.SkillId is { } id
            ? LevelOf(build, id) >= r.Level
            : _skills.Any(s => s.Classes.Any(c => c.Class == tree.Class && c.UnlockLevel == r.AnyOfUnlockLevel)
                && LevelOf(build, s.Id) >= r.Level));

    private static void Require(bool condition, string problem)
    {
        if (!condition)
        {
            throw new ArgumentException("Invalid build: " + problem + ".");
        }
    }
}
