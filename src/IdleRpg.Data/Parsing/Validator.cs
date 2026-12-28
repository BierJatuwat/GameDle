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
