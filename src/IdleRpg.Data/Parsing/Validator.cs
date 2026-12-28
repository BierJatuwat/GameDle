using System;
using System.Collections.Generic;
using System.Linq;
using IdleRpg.Core;

namespace IdleRpg.Data.Parsing;

/// <summary>Checks that need more than one object: duplicates, references and tree cycles.</summary>
internal static class Validator
{
    public static void ValidateWeapons(IReadOnlyList<WeaponDef>? weapons, List<DataError> errors)
    {
        if (weapons != null)
        {
            Duplicates("weapons.json", weapons.Select(w => w.Id), errors);
        }
    }

    /// <summary>A form belongs to a group some weapon is in, and every change of aim covers it.</summary>
    public static void ValidateForms(
        IReadOnlyList<SkillDef>? skills, IReadOnlyList<WeaponDef>? weapons, List<DataError> errors)
    {
        if (skills == null || weapons == null)
        {
            return;
        }

        const string file = "skills";
        var groups = weapons.Select(w => w.Group).Append(WeaponGroups.Melee).ToList();
        foreach (var skill in skills)
        {
            foreach (var form in skill.Forms)
            {
                if (!groups.Contains(form.Group))
                {
                    errors.Add(new DataError(file, skill.Id, "forms", $"no weapon is in the group '{form.Group}'"));
                }

                if (form.Mobility != null && skill.Mobility == null)
                {
                    errors.Add(new DataError(file, skill.Id, "forms", "only a mobility skill has a form that moves"));
                }
            }

            foreach (var repeated in skill.Forms.GroupBy(f => f.Group).Where(g => g.Count() > 1))
            {
                errors.Add(new DataError(file, skill.Id, "forms", $"group '{repeated.Key}' is listed twice"));
            }

            foreach (var patch in skill.Awakes.SelectMany(a => a.Patch == null ? a.Choices : new[] { a.Patch }))
            {
                var covered = patch.FormTargeting.Select(f => f.Group).ToList();
                foreach (var group in covered.Where(g => skill.Forms.All(f => f.Group != g)))
                {
                    errors.Add(new DataError(file, skill.Id, "awakes", $"the skill has no '{group}' form"));
                }

                // A form that aims its own way needs to be told how an awake re-aims it.
                if (patch.Targeting != null)
                {
                    foreach (var form in skill.Forms.Where(f => f.Targeting != null && !covered.Contains(f.Group)))
                    {
                        errors.Add(new DataError(
                            file, skill.Id, "awakes", $"a change of aim needs one for the '{form.Group}' form"));
                    }
                }
            }
        }
    }

    /// <summary>Every tag a skill writes down exists, and the registry covers weapons and statuses.</summary>
    public static void ValidateTags(
        TagRegistry? tags, IReadOnlyList<SkillDef>? skills, IReadOnlyList<WeaponDef>? weapons, List<DataError> errors,
        IReadOnlyList<EnemyDef>? enemies = null, CompanionRules? companions = null, EventRegistry? events = null)
    {
        if (tags == null)
        {
            return;
        }

        var written = (skills ?? Array.Empty<SkillDef>())
            .Select(s => (File: "skills.json", s.Id, s.Tags))
            .Concat((enemies ?? Array.Empty<EnemyDef>())
                .SelectMany(e => e.Skills.Select(k => (File: "enemies.json", Id: e.Id + "/" + k.Id, k.Tags))))
            .Concat((companions?.Types ?? Array.Empty<CompanionDef>())
                .SelectMany(c => c.Skills.Select(k => (File: "companions.json", Id: c.Id + "/" + k.Id, k.Tags))));
        foreach (var (file, id, list) in written)
        {
            foreach (var tag in list.Where(t => tags.Written(t) < 0))
            {
                errors.Add(new DataError(file, id, "tags", tags.Written(tag) == -2
                    ? $"'{tag}' is in two axes; write axis:id"
                    : $"unknown tag '{tag}'"));
            }
        }

        var effects = (skills ?? Array.Empty<SkillDef>())
            .Select(s => (File: "skills.json", s.Id, All: s.Effects.Concat(AwakeEffects(s))))
            .Concat((enemies ?? Array.Empty<EnemyDef>())
                .SelectMany(e => e.Skills.Select(k =>
                    (File: "enemies.json", Id: e.Id + "/" + k.Id, All: k.Effects.AsEnumerable()))))
            .Concat((companions?.Types ?? Array.Empty<CompanionDef>())
                .SelectMany(c => c.Skills.Select(k =>
                    (File: "companions.json", Id: c.Id + "/" + k.Id, All: k.Effects.AsEnumerable()))));
        foreach (var (file, id, all) in effects)
        {
            foreach (var effect in Deep(all))
            {
                if (effect is DamageEffect { Element: { } element })
                {
                    var index = tags.Written(element);
                    if (index < 0 || tags.Tags[index].Axis != "element")
                    {
                        errors.Add(new DataError(file, id, "element", $"unknown element '{element}'"));
                    }
                }

                if (effect is TriggerEffect trigger)
                {
                    CheckTrigger(tags, events ?? EventRegistry.None, file, id, trigger, errors);
                }
            }
        }

        foreach (var weapon in weapons ?? Array.Empty<WeaponDef>())
        {
            if (tags.IndexOf("weapon", weapon.Group) < 0)
            {
                errors.Add(new DataError("weapons.json", weapon.Id, "group", $"no weapon tag '{weapon.Group}'"));
            }
        }

        foreach (StatusId status in Enum.GetValues(typeof(StatusId)))
        {
            var name = status.ToString();
            var id = char.ToLowerInvariant(name[0]) + name.Substring(1);
            var index = tags.IndexOf("status", id);
            if (index < 0 || tags.Tags[index].In.Count == 0)
            {
                errors.Add(new DataError("tags.json", id, "in", "every status needs a tag inside a status group"));
            }
        }
    }

    private static IEnumerable<EffectDef> AwakeEffects(SkillDef skill) =>
        skill.Awakes
            .SelectMany(a => new[] { a.Patch }.Concat(a.Choices))
            .SelectMany(p => p is null ? Enumerable.Empty<EffectDef>() : p.Effects.Concat(p.SelfEffects));

    // Every effect, however deep it sits.
    private static IEnumerable<EffectDef> Deep(IEnumerable<EffectDef> effects) => effects.SelectMany(e => e switch
    {
        AreaEffect a => Deep(a.Effects).Prepend(e),
        TriggerEffect t => Deep(t.Effects).Prepend(e),
        _ => new[] { e },
    });

    private static void CheckTrigger(
        TagRegistry tags, EventRegistry events, string file, string id, TriggerEffect trigger, List<DataError> errors)
    {
        if (!events.Has(trigger.On))
        {
            errors.Add(new DataError(file, id, "on", $"unknown event '{trigger.On}'"));
        }

        if (trigger.View is { } view && view is not (EventDef.Doer or EventDef.Receiver or EventDef.Any))
        {
            errors.Add(new DataError(file, id, "view", "must be doer, receiver or any"));
        }

        if (trigger.Filter is { } filter)
        {
            try
            {
                tags.Compile(filter);
            }
            catch (ArgumentException e)
            {
                errors.Add(new DataError(file, id, "filter", e.Message));
            }
        }
    }

    public static void ValidateTiers(ClassTiers? tiers, List<DataError> errors)
    {
        if (tiers == null)
        {
            return;
        }

        const string file = "class-tiers.json";
        var count = tiers.TierClassLevels.Count;
        Duplicates(file, tiers.Gauges.Select(g => g.Id), errors);
        Duplicates(file, tiers.Gauges.SelectMany(g => g.Uses).Select(u => u.Id), errors);
        foreach (var gauge in tiers.Gauges)
        {
            if (gauge.FullAt.Count != count || gauge.FullAt.Any(v => v <= 0))
            {
                errors.Add(new DataError(file, gauge.Id, "fullAt", $"needs {count} values above 0"));
            }

            foreach (var use in gauge.Uses)
            {
                if (use.ValueBp.Count != count)
                {
                    errors.Add(new DataError(file, use.Id, "valueBp", $"needs {count} values"));
                }

                if (use.MinTier < 1 || use.MinTier > count)
                {
                    errors.Add(new DataError(file, use.Id, "minTier", $"must be from 1 to {count}"));
                }

                if (!GaugeEffects.Names.Contains(use.Effect))
                {
                    errors.Add(new DataError(file, use.Id, "effect", $"unknown gauge effect '{use.Effect}'"));
                }
            }
        }
    }

    public static void Validate(
        IReadOnlyList<SkillDef>? skills, IReadOnlyList<EnemyDef>? enemies, StageConfig? stage,
        List<DataError> errors)
    {
        if (skills != null)
        {
            Duplicates("skills.json", skills.Select(s => s.Id), errors);
            foreach (ClassId classId in Enum.GetValues(typeof(ClassId)))
            {
                Tree(classId, skills, errors);
            }
        }

        if (enemies != null)
        {
            Duplicates("enemies.json", enemies.Select(e => e.Id), errors);
            foreach (var enemy in enemies)
            {
                Duplicates("enemies.json", enemy.Skills.Select(s => enemy.Id + "/" + s.Id), errors);
            }
        }

        if (stage != null)
        {
            Duplicates("stage-config.json", stage.Presets.Select(p => p.Id), errors);
            foreach (var preset in stage.Presets.Where(p => p.Composition.Any(c => c.Count != 0)))
            {
                if (preset.Composition.Any(c => c.Count < 1) || preset.Composition.Sum(c => c.Count) != preset.Count)
                {
                    errors.Add(new DataError(
                        "stage-config.json", preset.Id, "composition.count",
                        $"every entry needs a count and they must add up to {preset.Count}"));
                }
            }
            if (enemies != null)
            {
                var known = new HashSet<string>(enemies.Select(e => e.Id), StringComparer.Ordinal);
                foreach (var preset in stage.Presets)
                {
                    foreach (var entry in preset.Composition.Where(c => !known.Contains(c.EnemyId)))
                    {
                        errors.Add(new DataError(
                            "stage-config.json", preset.Id, "composition.enemy", $"unknown enemy '{entry.EnemyId}'"));
                    }
                }
            }
        }
    }

    private static void Duplicates(string file, IEnumerable<string> ids, List<DataError> errors)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in ids)
        {
            if (!seen.Add(id))
            {
                errors.Add(new DataError(file, id, "id", "duplicate id"));
            }
        }
    }

    private static void Tree(ClassId classId, IReadOnlyList<SkillDef> skills, List<DataError> errors)
    {
        var nodes = new List<(string Id, SkillClassDef Entry)>();
        var byId = new Dictionary<string, SkillClassDef>(StringComparer.Ordinal);
        foreach (var skill in skills)
        {
            var entry = skill.Classes.FirstOrDefault(c => c.Class == classId);
            if (entry != null && !byId.ContainsKey(skill.Id))
            {
                byId.Add(skill.Id, entry);
                nodes.Add((skill.Id, entry));
            }
        }

        foreach (var (id, entry) in nodes)
        {
            foreach (var requirement in entry.Requires)
            {
                if (requirement.SkillId != null && !byId.ContainsKey(requirement.SkillId))
                {
                    errors.Add(new DataError(
                        "skills.json", id, "requires",
                        $"'{requirement.SkillId}' is not a skill of class {classId}"));
                }
                else if (requirement.AnyOfUnlockLevel is int level
                    && !nodes.Any(n => n.Id != id && n.Entry.UnlockLevel == level))
                {
                    errors.Add(new DataError(
                        "skills.json", id, "requires",
                        $"class {classId} has no skill with unlockLevel {level}"));
                }
            }
        }

        var finished = new HashSet<string>(StringComparer.Ordinal);
        var path = new List<string>();
        foreach (var (id, _) in nodes)
        {
            Visit(id);
        }

        void Visit(string id)
        {
            if (finished.Contains(id))
            {
                return;
            }

            var start = path.IndexOf(id);
            if (start >= 0)
            {
                var cycle = string.Join(" -> ", path.Skip(start).Concat(new[] { id }));
                errors.Add(new DataError("skills.json", id, "requires", $"cycle in {classId} tree: {cycle}"));
                return;
            }

            path.Add(id);
            foreach (var requirement in byId[id].Requires)
            {
                if (requirement.SkillId != null && byId.ContainsKey(requirement.SkillId))
                {
                    Visit(requirement.SkillId);
                }
            }

            path.RemoveAt(path.Count - 1);
            finished.Add(id);
        }
    }
}
