using System;
using System.Collections.Generic;
using System.Linq;

namespace IdleRpg.Core;

public sealed record Learnable(string SkillId, ClassId From);

/// <summary>Pure questions about what a build has and may do (docs/character/03).</summary>
public sealed class Progression
{
    private readonly IReadOnlyList<SkillDef> _skills;
    private readonly ProgressionConfig _config;
    private readonly ClassTiers _tiers;

    public Progression(IReadOnlyList<SkillDef> skills, ProgressionConfig config, ClassTiers tiers)
    {
        _skills = skills;
        _config = config;
        _tiers = tiers;
    }

    public static int ClassLevel(CharacterBuild build, ClassId classId) =>
        build.ClassLevels.Count(c => c == classId);

    /// <summary>Points earned from one class, spent or not.</summary>
    public int PointsFor(CharacterBuild build, ClassId classId)
    {
        var level = ClassLevel(build, classId);
        if (level == 0)
        {
            return 0;
        }

        var current = build.ClassLevels[build.ClassLevels.Count - 1] == classId;
        return current
            ? _config.JobLevelsPerClassLevel * (level - 1) + build.CurrentJobLevel
            : _config.JobLevelsPerClassLevel * level;
    }

    public int Tier(CharacterBuild build, ClassId classId) => _tiers.TierFor(ClassLevel(build, classId));

    /// <summary>The highest level the skill may have; 0 if no class of the build unlocks it.</summary>
    public int Cap(CharacterBuild build, SkillDef skill)
    {
        var steps = skill.Classes.Sum(c => Math.Max(0, ClassLevel(build, c.Class) - c.UnlockLevel + 1));
        var secret = IsSecret(build, skill) ? Math.Min(skill.MaxLevel, _config.SecretCap) : 0;
        if (steps == 0)
        {
            return secret;
        }

        return skill.Kind == SkillKind.Passive
            ? skill.MaxLevel
            : Math.Max(secret, Math.Min(skill.MaxLevel, _config.ActiveCapPerClassLevel * steps));
    }

    public int SecretSlots(CharacterBuild build) =>
        _config.SecretClasses.Sum(c => _config.SecretSlotLevels.Count(l => ClassLevel(build, c) >= l));

    /// <summary>Whether a class of the build may take the skill as a Magical Secret.</summary>
    public bool CanBeSecret(CharacterBuild build, SkillDef skill) => SecretPayers(build, skill).Any();

    /// <summary>The classes of the build whose points would buy the skill as a secret.</summary>
    public IEnumerable<ClassId> SecretPayers(CharacterBuild build, SkillDef skill) =>
        skill.Kind != SkillKind.Active
            ? Enumerable.Empty<ClassId>()
            : _config.SecretClasses.Where(by => skill.Classes.All(c => c.Class != by)
                && skill.Classes.Any(c => c.UnlockLevel <= ClassLevel(build, by) - _config.SecretUnlockGap));

    /// <summary>A legal pick among the build's Magical Secrets.</summary>
    public bool IsSecret(CharacterBuild build, SkillDef skill) =>
        build.MagicalSecrets.Take(SecretSlots(build)).Contains(skill.Id) && CanBeSecret(build, skill);

    public static bool Unlocked(CharacterBuild build, SkillClassDef tree) =>
        ClassLevel(build, tree.Class) >= tree.UnlockLevel;

    public bool PrerequisitesMet(CharacterBuild build, SkillClassDef tree) =>
        tree.Requires.All(r => Matching(tree.Class, r).Any(id => build.LevelOf(id) >= r.Level));

    /// <summary>Skills that could take one more point right now, with the class that would pay.</summary>
    public IReadOnlyList<Learnable> LearnableNow(CharacterBuild build)
    {
        var free = build.ClassLevels.Distinct().ToDictionary(
            c => c,
            c => PointsFor(build, c) - (build.SpentPoints?.Where(p => p.From == c).Sum(p => p.Points) ?? 0));
        return _skills
            .Where(s => build.LevelOf(s.Id) < Cap(build, s))
            .SelectMany(s => s.Classes
                .Where(t => Unlocked(build, t) && free[t.Class] > 0 && PrerequisitesMet(build, t))
                .Select(t => new Learnable(s.Id, t.Class))
                .Concat(IsSecret(build, s)
                    ? SecretPayers(build, s).Where(c => free[c] > 0).Select(c => new Learnable(s.Id, c))
                    : Array.Empty<Learnable>()))
            .ToList();
    }

    /// <summary>
    /// The bonus from the skill's direct prerequisites (docs/character/03 section 5); a shared skill takes the
    /// best of its trees.
    /// </summary>
    public int SynergyBp(CharacterBuild build, SkillDef skill, int bpPerLevel)
    {
        var levels = skill.Classes
            .Where(t => ClassLevel(build, t.Class) > 0)
            .Select(t => t.Requires.Sum(r => Matching(t.Class, r).Select(build.LevelOf).DefaultIfEmpty(0).Max()))
            .DefaultIfEmpty(0)
            .Max();
        return levels * bpPerLevel;
    }

    private IEnumerable<string> Matching(ClassId classId, SkillRequirement requirement) =>
        requirement.SkillId is { } id
            ? new[] { id }
            : _skills
                .Where(s => s.Classes.Any(c => c.Class == classId && c.UnlockLevel == requirement.AnyOfUnlockLevel))
                .Select(s => s.Id);
}
