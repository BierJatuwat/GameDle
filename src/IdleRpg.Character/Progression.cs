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

    /// <summary>
    /// Off only for a fixed set of test fights that was drawn before the rule that lower tiers are paid
    /// for first, so that those fights stay the same.
    /// </summary>
    public bool LowerTiersFirst { get; init; } = true;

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

    /// <summary>
    /// The tier of a skill for the class that pays for it: the class level that opens it in that tree. A
    /// Magical Secret has no tree there, so it is the lowest level of the class that could take it.
    /// </summary>
    public int SkillTier(SkillDef skill, ClassId from) =>
        skill.Classes.FirstOrDefault(c => c.Class == from)?.UnlockLevel
        ?? skill.Classes.Select(c => c.UnlockLevel).DefaultIfEmpty(1).Min() + _config.SecretUnlockGap;

    /// <summary>Points a class has put into tiers below this one.</summary>
    public int PointsBelow(CharacterBuild build, ClassId from, int tier) =>
        build.SpentPoints?
            .Where(p => p.From == from && p.Points > 0
                && _skills.FirstOrDefault(s => s.Id == p.SkillId) is { } skill && SkillTier(skill, from) < tier)
            .Sum(p => p.Points) ?? 0;

    /// <summary>
    /// What a tier asks for in the tiers below it: a full class level of points for each of them
    /// (docs/character/03 section 3).
    /// </summary>
    public int PointsNeededBelow(int tier) => LowerTiersFirst ? _config.JobLevelsPerClassLevel * (tier - 1) : 0;

    /// <summary>Points still missing below the skill's tier before this class may have points in it.</summary>
    public int LowerTierShortfall(CharacterBuild build, SkillDef skill, ClassId from)
    {
        var tier = SkillTier(skill, from);
        return Math.Max(0, PointsNeededBelow(tier) - PointsBelow(build, from, tier));
    }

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
                .Where(t => Unlocked(build, t) && free[t.Class] > 0 && PrerequisitesMet(build, t)
                    && LowerTierShortfall(build, s, t.Class) == 0)
                .Select(t => new Learnable(s.Id, t.Class))
                .Concat(IsSecret(build, s)
                    ? SecretPayers(build, s).Where(c => free[c] > 0 && LowerTierShortfall(build, s, c) == 0)
                        .Select(c => new Learnable(s.Id, c))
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
