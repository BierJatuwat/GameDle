using System;
using System.Collections.Generic;
using System.Linq;

namespace IdleRpg.Core;

/// <summary>Code is stable; Message is for people.</summary>
public sealed record BuildError(string Code, string Message, string? SkillId = null)
{
    /// <summary>The skills involved, when a rule is about several.</summary>
    public IReadOnlyList<string> Skills { get; init; } = Array.Empty<string>();
}

public static class BuildErrorCodes
{
    public const string EmptyClassHistory = "EMPTY_CLASS_HISTORY";
    public const string UnknownClass = "UNKNOWN_CLASS";
    public const string TotalLevelExceeded = "TOTAL_LEVEL_EXCEEDED";
    public const string InvalidJobLevel = "INVALID_JOB_LEVEL";
    public const string UnknownSkill = "UNKNOWN_SKILL";
    public const string InvalidPoints = "INVALID_POINTS";
    public const string DuplicateSkill = "DUPLICATE_SKILL";
    public const string WrongClassPoints = "WRONG_CLASS_POINTS";
    public const string PointsExceeded = "POINTS_EXCEEDED";
    public const string NotUnlocked = "NOT_UNLOCKED";
    public const string PrereqNotMet = "PREREQ_NOT_MET";
    public const string LowerTierPoints = "LOWER_TIER_POINTS";
    public const string AboveCap = "ABOVE_CAP";
    public const string TooManyActive = "TOO_MANY_ACTIVE";
    public const string RankNotUnlocked = "RANK_NOT_UNLOCKED";
    public const string CapacityExceeded = "CAPACITY_EXCEEDED";
    public const string NotEquippable = "NOT_EQUIPPABLE";
    public const string ElementMissing = "ELEMENT_MISSING";
    public const string AwakeChoiceMissing = "AWAKE_CHOICE_MISSING";
    public const string AwakeChoiceInvalid = "AWAKE_CHOICE_INVALID";
    public const string UnknownCompanion = "UNKNOWN_COMPANION";
    public const string UnknownCompanionSkill = "UNKNOWN_COMPANION_SKILL";
    public const string TooManyCompanionSkills = "TOO_MANY_COMPANION_SKILLS";
    public const string CompanionCellInvalid = "COMPANION_CELL_INVALID";
    public const string StartCellInvalid = "START_CELL_INVALID";
    public const string TooManySecrets = "TOO_MANY_SECRETS";
    public const string SecretNotAllowed = "SECRET_NOT_ALLOWED";
    public const string SubclassNotAvailable = "SUBCLASS_NOT_AVAILABLE";
    public const string TooManyGaugeUses = "TOO_MANY_GAUGE_USES";
    public const string GaugeUseNotAvailable = "GAUGE_USE_NOT_AVAILABLE";
    public const string StatPointsExceeded = "STAT_POINTS_EXCEEDED";
    public const string StatAboveCap = "STAT_ABOVE_CAP";
    public const string StatNegative = "STAT_NEGATIVE";
    public const string CharacterLevelInvalid = "CHARACTER_LEVEL_INVALID";
    public const string UnknownWeapon = "UNKNOWN_WEAPON";
}

/// <summary>The one set of build rules, for the UI and the server alike. Returns every problem.</summary>
public sealed class BuildValidator
{
    private readonly IReadOnlyList<SkillDef> _skills;
    private readonly ClassTiers _tiers;
    private readonly CombatConfig _config;
    private readonly Progression _progression;
    private readonly CompanionRules _companions;

    private readonly StatConfig? _statRules;
    private readonly IReadOnlyList<WeaponDef> _weapons;

    private readonly IReadOnlyList<SkillDef> _itemSkills;

    /// <param name="itemSkills">Lets a skill left over from a removed item be named for what it is.</param>
    /// <param name="statRules">Needed for any build that has a character level above 1 or stat points.</param>
    public BuildValidator(
        IReadOnlyList<SkillDef> skills, ClassTiers tiers, CombatConfig config, CompanionRules? companions = null,
        StatConfig? statRules = null, IReadOnlyList<WeaponDef>? weapons = null,
        IReadOnlyList<SkillDef>? itemSkills = null, bool lowerTiersFirst = true)
    {
        _itemSkills = itemSkills ?? Array.Empty<SkillDef>();
        _weapons = weapons ?? Array.Empty<WeaponDef>();
        _statRules = statRules;
        _companions = companions ?? CompanionRules.None;
        _skills = skills;
        _tiers = tiers;
        _config = config;
        _progression = new Progression(skills, config.Progression, tiers) { LowerTiersFirst = lowerTiersFirst };
    }

    /// <param name="equipment">What the worn items come to; the items themselves are checked by Wearing.</param>
    public IReadOnlyList<BuildError> Validate(CharacterBuild build, EquipmentEffects? equipment = null)
    {
        var worn = equipment ?? EquipmentEffects.None;
        var errors = new List<BuildError>();
        void Add(string code, string message, string? skill = null) =>
            errors.Add(new BuildError(code, message, skill));

        var rules = _config.Progression;
        var named = build.ClassLevels
            .Concat((build.SpentPoints ?? Array.Empty<SpentPoint>()).Select(p => p.From))
            .Concat(build.Subclasses.Keys);
        foreach (var unknown in named.Where(c => !rules.Classes.Contains(c)).Distinct())
        {
            Add(BuildErrorCodes.UnknownClass, $"there is no class '{unknown}'");
        }

        if (build.ClassLevels.Count == 0)
        {
            Add(BuildErrorCodes.EmptyClassHistory, "a character needs at least one class level");
        }
        else if (build.ClassLevels.Count > rules.MaxClassLevel)
        {
            Add(BuildErrorCodes.TotalLevelExceeded,
                $"{build.ClassLevels.Count} class levels, the most is {rules.MaxClassLevel}");
        }

        if (build.CurrentJobLevel < 1 || build.CurrentJobLevel > rules.JobLevelsPerClassLevel)
        {
            Add(BuildErrorCodes.InvalidJobLevel, $"job level must be from 1 to {rules.JobLevelsPerClassLevel}");
        }

        Stats(build, Add);
        Points(build, Add);
        Secrets(build, Add);
        Skills(build, Add);
        Loadout(build, worn, Add);
        Weapon(build, Add);
        Capacity(build, worn, errors);
        Subclasses(build, Add);
        Gauges(build, Add);
        Companion(build, Add);
        if (build.StartCell is { } start && !OnPlayerSide(start))
        {
            Add(BuildErrorCodes.StartCellInvalid, "a character starts on the player's side of the board");
        }

        return errors;
    }

    private void Stats(CharacterBuild build, Action<string, string, string?> add)
    {
        // Character level also sets the capacity pool, so it is allowed without stat rules; only points
        // need them. The upper bound is part of those rules.
        if (build.CharacterLevel < 1 || build.CharacterLevel > (_statRules?.MaxCharacterLevel ?? int.MaxValue))
        {
            add(BuildErrorCodes.CharacterLevelInvalid,
                $"character level must be from 1 to {_statRules?.MaxCharacterLevel}", null);
        }

        if (build.Stats == StatAllocation.None)
        {
            return;
        }

        var rules = _statRules
            ?? throw new InvalidOperationException("This build has stats, and no stat rules were given.");

        foreach (StatId stat in Enum.GetValues(typeof(StatId)))
        {
            var value = build.Stats.Of(stat);
            if (value < 0)
            {
                add(BuildErrorCodes.StatNegative, $"{stat} is below 0", null);
            }
            else if (value > rules.StatCap)
            {
                add(BuildErrorCodes.StatAboveCap, $"{stat} is {value}, the most is {rules.StatCap}", null);
            }
        }

        var spent = StatRules.Spent(rules, build.Stats);
        var budget = StatRules.Budget(rules, build.CharacterLevel);
        if (spent > budget)
        {
            add(BuildErrorCodes.StatPointsExceeded, $"{spent} stat points spent, the level gives {budget}", null);
        }
    }

    private void Points(CharacterBuild build, Action<string, string, string?> add)
    {
        if (build.SpentPoints is not { } spent)
        {
            foreach (var repeated in build.SkillLevels.GroupBy(s => s.SkillId).Where(g => g.Count() > 1))
            {
                add(BuildErrorCodes.DuplicateSkill, $"'{repeated.Key}' is listed twice", repeated.Key);
            }

            return;
        }

        foreach (var point in spent)
        {
            if (point.Points < 0)
            {
                add(BuildErrorCodes.InvalidPoints, $"'{point.SkillId}' has negative points", point.SkillId);
            }

            var skill = Find(point.SkillId);
            if (skill is null)
            {
                continue;
            }

            var tree = skill.Classes.FirstOrDefault(c => c.Class == point.From);
            if (tree is null && _progression.IsSecret(build, skill)
                && _progression.SecretPayers(build, skill).Contains(point.From))
            {
                // A Magical Secret is paid with the taking class's points and skips the other class's tree.
                continue;
            }

            if (tree is null)
            {
                add(BuildErrorCodes.WrongClassPoints, $"'{skill.Id}' is not a skill of {point.From}", skill.Id);
            }
            else if (!Progression.Unlocked(build, tree))
            {
                add(BuildErrorCodes.NotUnlocked,
                    $"'{skill.Id}' needs {point.From} level {tree.UnlockLevel}", skill.Id);
            }
            else if (!_progression.PrerequisitesMet(build, tree))
            {
                add(BuildErrorCodes.PrereqNotMet,
                    $"'{skill.Id}' is missing a prerequisite in the {point.From} tree", skill.Id);
            }
        }

        // Once for each skill and class that holds points in a tier not yet paid for below it.
        foreach (var held in spent.Where(p => p.Points > 0).Select(p => (p.SkillId, p.From)).Distinct())
        {
            if (Find(held.SkillId) is not { } skill)
            {
                continue;
            }

            // A point that may not be there at all has been said so above; its tier is not the trouble.
            var tree = skill.Classes.FirstOrDefault(c => c.Class == held.From);
            var allowed = tree is null
                ? _progression.IsSecret(build, skill) && _progression.SecretPayers(build, skill).Contains(held.From)
                : Progression.Unlocked(build, tree);
            if (!allowed)
            {
                continue;
            }

            var shortfall = _progression.LowerTierShortfall(build, skill, held.From);
            if (shortfall > 0)
            {
                add(BuildErrorCodes.LowerTierPoints,
                    $"'{skill.Id}' is tier {_progression.SkillTier(skill, held.From)} of {held.From}: {shortfall} more {held.From} points are needed in lower tiers",
                    skill.Id);
            }
        }

        foreach (var group in spent.GroupBy(p => p.From).OrderBy(g => _config.Progression.OrderOf(g.Key)))
        {
            var used = group.Sum(p => p.Points);
            var earned = _progression.PointsFor(build, group.Key);
            if (used > earned)
            {
                add(BuildErrorCodes.PointsExceeded, $"{used} {group.Key} points spent, {earned} earned", null);
            }
        }
    }

    private void Skills(CharacterBuild build, Action<string, string, string?> add)
    {
        foreach (var id in build.LearnedSkillIds())
        {
            var skill = Find(id);
            if (skill is null)
            {
                add(BuildErrorCodes.UnknownSkill, $"there is no skill '{id}'", id);
                continue;
            }

            var level = build.LevelOf(id);
            if (level < 0)
            {
                add(BuildErrorCodes.InvalidPoints, $"'{id}' has a negative level", id);
            }

            if (level < 1)
            {
                continue;
            }

            // With points the unlock rules are per spending class; without, any tree may satisfy them.
            var open = skill.Classes.Where(c => Progression.Unlocked(build, c)).ToList();
            if (build.SpentPoints is null && !_progression.IsSecret(build, skill))
            {
                if (open.Count == 0)
                {
                    add(BuildErrorCodes.NotUnlocked, $"no class level here unlocks '{id}'", id);
                }
                else if (!open.Any(t => _progression.PrerequisitesMet(build, t)))
                {
                    add(BuildErrorCodes.PrereqNotMet, $"'{id}' is missing a prerequisite", id);
                }
            }

            var cap = _progression.Cap(build, skill);
            if (level > skill.MaxLevel || (cap > 0 && level > cap))
            {
                add(BuildErrorCodes.AboveCap, $"'{id}' is level {level}, the cap is {cap}", id);
            }

            if (skill.Effects.Any(e => e is ModifierEffect { Choice: "element" })
                && !(build.Element is { } element
                    && _config.Tags.Tags.Any(t => t.Axis == "element" && t.Selectable && t.Id == element)))
            {
                add(BuildErrorCodes.ElementMissing, $"'{id}' needs an element", id);
            }

            // Only a skill equipped high enough to use the choice needs it made.
            var choice = skill.Awakes.FirstOrDefault(a => a.Choices.Count > 0);
            if (choice is { DefaultsToFirst: false } && EquippedRank(build, id, level) >= choice.Tier && !build.AwakeChoices.ContainsKey(id))
            {
                add(BuildErrorCodes.AwakeChoiceMissing, $"'{id}' needs its tier {choice.Tier} awake chosen", id);
            }
        }

        foreach (var chosen in build.AwakeChoices.OrderBy(c => c.Key, StringComparer.Ordinal))
        {
            var choices = Find(chosen.Key)?.Awakes.FirstOrDefault(a => a.Choices.Count > 0)?.Choices.Count ?? 0;
            if (choices > 0 && (chosen.Value < 0 || chosen.Value >= choices))
            {
                add(BuildErrorCodes.AwakeChoiceInvalid,
                    $"'{chosen.Key}' has no awake choice {chosen.Value}", chosen.Key);
            }
        }
    }

    private void Capacity(CharacterBuild build, EquipmentEffects worn, List<BuildError> errors)
    {
        var use = CapacityRules.Use(
            _config.Capacity, _skills, _config.Progression.AwakeLevels, build, worn, _config.Tags);
        if (use.Used > use.Pool)
        {
            errors.Add(new BuildError(
                BuildErrorCodes.CapacityExceeded, $"{use.Used} capacity used, the character has {use.Pool}")
            {
                Skills = use.Lines.Select(l => l.SkillId).ToList(),
            });
        }
    }

    // -1 when the skill is not equipped.
    private int EquippedRank(CharacterBuild build, string id, int level)
    {
        var entry = build.Loadout.FirstOrDefault(l => l.SkillId == id);
        return entry is null ? -1 : entry.Rank ?? Awakening.UnlockedRank(level, _config.Progression.AwakeLevels);
    }

    private void Secrets(CharacterBuild build, Action<string, string, string?> add)
    {
        var slots = _progression.SecretSlots(build);
        if (build.MagicalSecrets.Count > slots)
        {
            add(BuildErrorCodes.TooManySecrets,
                $"{build.MagicalSecrets.Count} magical secrets, {slots} open", null);
        }

        foreach (var repeated in build.MagicalSecrets.GroupBy(s => s).Where(g => g.Count() > 1))
        {
            add(BuildErrorCodes.DuplicateSkill, $"'{repeated.Key}' is taken twice", repeated.Key);
        }

        foreach (var id in build.MagicalSecrets.Distinct())
        {
            var skill = Find(id);
            if (skill is null)
            {
                add(BuildErrorCodes.UnknownSkill, $"there is no skill '{id}'", id);
            }
            else if (slots > 0 && !_progression.CanBeSecret(build, skill))
            {
                add(BuildErrorCodes.SecretNotAllowed, $"'{id}' cannot be a magical secret at this class level", id);
            }
        }
    }

    private void Loadout(CharacterBuild build, EquipmentEffects worn, Action<string, string, string?> add)
    {
        var granted = EquipmentRules.Granted(worn);
        if (build.Loadout.Count > _config.MaxActiveSlots)
        {
            add(BuildErrorCodes.TooManyActive,
                $"{build.Loadout.Count} active skills, the most is {_config.MaxActiveSlots}", null);
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in build.Loadout)
        {
            var skill = Find(entry.SkillId) ?? granted.FirstOrDefault(s => s.Id == entry.SkillId);
            var lent = skill != null && (granted.Any(s => s.Id == skill.Id)
                || EquipmentRules.LevelBonus(_config.Tags, worn, build, skill) > 0);
            if (skill is null)
            {
                if (_itemSkills.Any(s => s.Id == entry.SkillId))
                {
                    add(BuildErrorCodes.NotEquippable, $"'{entry.SkillId}' needs its item worn", entry.SkillId);
                }
                else
                {
                    add(BuildErrorCodes.UnknownSkill, $"there is no skill '{entry.SkillId}'", entry.SkillId);
                }
            }
            else if (!seen.Add(skill.Id))
            {
                add(BuildErrorCodes.DuplicateSkill, $"'{skill.Id}' is equipped twice", skill.Id);
            }
            else if (skill.Kind != SkillKind.Active || (build.LevelOf(skill.Id) < 1 && !lent))
            {
                add(BuildErrorCodes.NotEquippable, $"'{skill.Id}' is not a learned active skill", skill.Id);
            }
            else if (entry.Rank is { } rank
                && (rank < 0 || rank > Awakening.UnlockedRank(
                    build.LevelOf(skill.Id), _config.Progression.AwakeLevels)))
            {
                add(BuildErrorCodes.RankNotUnlocked, $"'{skill.Id}' has not opened rank {rank}", skill.Id);
            }
        }
    }

    private void Weapon(CharacterBuild build, Action<string, string, string?> add)
    {
        var weapon = WeaponRules.Held(_weapons, build);
        if (build.Weapon is { } id && (weapon is null || weapon.ItemOnly))
        {
            add(BuildErrorCodes.UnknownWeapon, $"there is no weapon '{id}'", null);
            return;
        }
    }

    private void Subclasses(CharacterBuild build, Action<string, string, string?> add)
    {
        foreach (var picked in build.Subclasses.OrderBy(s => _config.Progression.OrderOf(s.Key)))
        {
            var tier = _progression.Tier(build, picked.Key);
            var allowed = _config.Progression.SubclassTiers.Count(t => tier >= t);
            if (picked.Value.Count > allowed || picked.Value.Distinct().Count() != picked.Value.Count)
            {
                add(BuildErrorCodes.SubclassNotAvailable,
                    $"{picked.Key} allows {allowed} different subclasses, {picked.Value.Count} chosen", null);
            }
        }
    }

    private void Gauges(CharacterBuild build, Action<string, string, string?> add)
    {
        if (build.GaugeUses is not { } choices)
        {
            return;
        }

        if (choices.Count > _config.MaxGaugeUses)
        {
            add(BuildErrorCodes.TooManyGaugeUses, $"the most is {_config.MaxGaugeUses} gauge uses", null);
        }

        foreach (var choice in choices)
        {
            // A subclass's use also needs that subclass chosen.
            var open = _tiers.Gauges.Any(g =>
                g.Uses.Any(u => u.Id == choice.UseId && u.MinTier <= _progression.Tier(build, g.Class)
                    && (u.IsBase || (build.Subclasses.TryGetValue(g.Class, out var picked) && picked.Contains(u.Id)))));
            if (!open)
            {
                add(BuildErrorCodes.GaugeUseNotAvailable, $"gauge use '{choice.UseId}' is not available", null);
            }
        }
    }

    private void Companion(CharacterBuild build, Action<string, string, string?> add)
    {
        if (build.Companion is not { } choice)
        {
            return;
        }

        var type = _companions.Types.FirstOrDefault(t => t.Id == choice.Type);
        if (type is null)
        {
            add(BuildErrorCodes.UnknownCompanion, $"there is no companion '{choice.Type}'", null);
            return;
        }

        if (choice.Skills.Count > _companions.MaxSkills)
        {
            add(BuildErrorCodes.TooManyCompanionSkills, $"a companion takes {_companions.MaxSkills} skills", null);
        }

        foreach (var repeated in choice.Skills.GroupBy(s => s).Where(g => g.Count() > 1))
        {
            add(BuildErrorCodes.DuplicateSkill, $"'{repeated.Key}' is equipped twice", repeated.Key);
        }

        foreach (var id in choice.Skills.Distinct().Where(id => type.Skills.All(s => s.Id != id)))
        {
            add(BuildErrorCodes.UnknownCompanionSkill, $"'{id}' is not a skill of {type.Id}", id);
        }

        if (choice.StartCell is { } cell && !OnPlayerSide(cell))
        {
            add(BuildErrorCodes.CompanionCellInvalid, "a companion starts on the player's side of the board", null);
        }
        else if (choice.StartCell is { } taken && taken == build.StartCell)
        {
            add(BuildErrorCodes.CompanionCellInvalid, "the companion and the character share a cell", null);
        }
    }

    private bool OnPlayerSide(HexCell cell) =>
        cell.Col >= 0 && cell.Col < _config.Board.Cols && cell.Row >= 0 && cell.Row < _config.Board.PlayerRows;

    private SkillDef? Find(string id) => _skills.FirstOrDefault(s => s.Id == id);
}
