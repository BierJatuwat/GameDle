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

    public static void ValidateCompanions(CompanionRules? rules, int maxCharacterLevel, List<DataError> errors)
    {
        const string file = "companions.json";
        foreach (var type in rules?.Types ?? (IReadOnlyList<CompanionDef>)Array.Empty<CompanionDef>())
        {
            var last = 0;
            foreach (var point in type.AtkByLevel)
            {
                if (point.Level < 1 || point.Level > maxCharacterLevel)
                {
                    errors.Add(new DataError(file, type.Id, "atkByLevel",
                        $"level {point.Level} must be from 1 to {maxCharacterLevel}"));
                }
                else if (point.Level <= last)
                {
                    errors.Add(new DataError(file, type.Id, "atkByLevel",
                        $"level {point.Level} must come after level {last}"));
                }

                if (point.Bp < 0)
                {
                    errors.Add(new DataError(file, type.Id, "atkByLevel", "bp must not be below 0"));
                }

                last = Math.Max(last, point.Level);
            }
        }
    }

    public static void ValidateItems(
        ItemCatalog catalog, IReadOnlyList<SkillDef> itemSkills, IReadOnlyList<SkillDef> skills, TagRegistry tags,
        EventRegistry events, List<DataError> errors)
    {
        void Add(string file, string id, string field, string message) =>
            errors.Add(new DataError(file, id, field, message));

        Duplicates("items.json", catalog.Items.Select(i => i.Id), errors);
        Duplicates("sets.json", catalog.Sets.Select(s => s.Id), errors);
        Duplicates("slots.json", catalog.Slots.Select(s => s.Id), errors);
        Duplicates("kinds.json", catalog.Kinds.Select(k => k.Id), errors);
        Duplicates("groups.json", catalog.Groups.Select(g => g.Id), errors);
        Duplicates("items/skills.json", skills.Concat(itemSkills).Select(s => s.Id), errors);
        Duplicates("tiers.json", catalog.Tiers.Select(t => "tier" + t.Rows), errors);
        Duplicates("rolls.json", catalog.TwoHanded.Select(t => t.Type), errors);

        if (catalog.Tiers.Count > 0 && catalog.Tiers.Sum(t => t.ChanceBp) != Bp.One)
        {
            Add("tiers.json", "", "chanceBp", "the chances must add up to 10000");
        }

        if (catalog.Slots.Count(s => s.HoldsWeapon) > 1 || catalog.Slots.Any(s => s.HoldsWeapon && s.Positions != 1))
        {
            Add("slots.json", "", "holdsWeapon", "one slot of one position holds the weapon");
        }

        void Effects(string file, string id, IEnumerable<ItemEffect> effects, bool allowsProc)
        {
            foreach (var effect in effects)
            {
                var filter = effect switch
                {
                    ModifierBonus m => m.Filter,
                    SkillLevelBonus l => l.Skills.Tags,
                    SkillPatchBonus p => p.Skills.Tags,
                    _ => null,
                };
                if (filter != null)
                {
                    Compile(file, id, filter);
                }

                if (effect is ItemTrigger { Trigger: var trigger })
                {
                    Trigger(file, id, trigger);
                    if (!trigger.IgnoresProc && !allowsProc)
                    {
                        Add(file, id, "allowProc", "this kind of item may not answer procs");
                    }
                }
                else if (effect is SkillPatchBonus patch)
                {
                    foreach (var inner in Deep(patch.Patch.Effects.Concat(patch.Patch.SelfEffects)))
                    {
                        if (inner is TriggerEffect t)
                        {
                            Trigger(file, id, t);
                        }
                    }
                }
            }
        }

        void Trigger(string file, string id, TriggerEffect trigger)
        {
            CheckTrigger(tags, events, file, id, trigger, errors);
            foreach (var inner in Deep(trigger.Effects))
            {
                if (inner is DamageEffect { Element: { } element }
                    && (tags.Written(element) is var i && (i < 0 || tags.Tags[i].Axis != "element")))
                {
                    Add(file, id, "element", $"unknown element '{element}'");
                }

                if (inner is NextActionEffect { Filter: { } wanted })
                {
                    Compile(file, id, wanted);
                }

                if (inner is CustomEffect custom)
                {
                    Add(file, id, "handler", $"an item's custom effect is written as a rule, not '{custom.Handler}'");
                }
            }
        }

        void Compile(string file, string id, TagFilterDef filter)
        {
            try
            {
                tags.Compile(filter);
            }
            catch (ArgumentException e)
            {
                Add(file, id, "filter", e.Message);
            }
        }

        foreach (var skill in itemSkills)
        {
            foreach (var tag in skill.Tags.Where(t => tags.Written(t) < 0))
            {
                Add("items/skills.json", skill.Id, "tags", $"unknown tag '{tag}'");
            }
        }

        foreach (var item in catalog.Items)
        {
            const string File = "items.json";
            var kind = catalog.Kinds.FirstOrDefault(k => k.Id == item.Kind);
            var slot = catalog.Slots.FirstOrDefault(s => s.Id == item.Slot);
            if (kind == null)
            {
                Add(File, item.Id, "kind", $"unknown kind '{item.Kind}'");
            }
            else if (item.Rows.Count != kind.Rows)
            {
                Add(File, item.Id, "rows", $"a {kind.Id} item lists {kind.Rows} rows, not {item.Rows.Count}");
            }
            else if (kind.RollByTier && catalog.Tiers.Any(t => t.Rows > item.Rows.Count))
            {
                Add(File, item.Id, "rows", "fewer rows than the highest tier draws");
            }

            if (slot == null)
            {
                Add(File, item.Id, "slot", $"unknown slot '{item.Slot}'");
            }
            else if (slot.HoldsWeapon != (item.Weapon != null))
            {
                Add(File, item.Id, "weapon", "a weapon id goes with the weapon slot, and that slot needs one");
            }

            if (item.Weapon != null && catalog.Weapons.All(w => w.Id != item.Weapon))
            {
                Add(File, item.Id, "weapon", $"unknown weapon '{item.Weapon}'");
            }

            foreach (var tag in item.Tags.Where(t => tags.Written(t) < 0))
            {
                Add(File, item.Id, "tags", $"unknown tag '{tag}'");
            }

            if (item.Base.Count == 0)
            {
                Add(File, item.Id, "base", "needs at least one base value");
            }

            if (item.Requires.Values.Any(v => v < 0))
            {
                Add(File, item.Id, "requires", "cannot be below 0");
            }

            Duplicates(File, item.Rows.Select(r => item.Id + "/" + r.Id), errors);
            foreach (var row in item.Rows.Where(r => catalog.Groups.All(g => g.Id != r.Group)))
            {
                Add(File, item.Id, "group", $"unknown row group '{row.Group}'");
            }

            Effects(
                File, item.Id, item.Base.Concat(item.Rows.Select(r => r.Effect)).Concat(item.Powers),
                kind?.AllowsProcTriggers ?? false);
            if (item.Set is { } set && !catalog.Sets.Any(s => s.Id == set && s.Pieces.Contains(item.Id)))
            {
                Add(File, item.Id, "set", $"set '{set}' does not list this item");
            }
        }

        foreach (var set in catalog.Sets)
        {
            const string File = "sets.json";
            var size = 0;
            foreach (var piece in set.Pieces)
            {
                var item = catalog.Find(piece);
                if (item == null || item.Set != set.Id)
                {
                    Add(File, set.Id, "pieces", $"'{piece}' is not an item of this set");
                    continue;
                }

                size += catalog.Weapons.Any(w => w.Id == item.Weapon && w.TwoHanded) ? 2 : 1;
            }

            if (size < 2 || size > 8 || set.Pieces.Distinct().Count() != set.Pieces.Count)
            {
                Add(File, set.Id, "pieces", "a set is from 2 to 8 different pieces");
            }

            if (set.Bonuses.Count == 0 || set.Bonuses.Any(b => b.Count < 2 || b.Count > size)
                || set.Bonuses.Select(b => b.Count).Distinct().Count() != set.Bonuses.Count)
            {
                Add(File, set.Id, "bonuses", "each bonus needs its own count from 2 to the size of the set");
            }

            Effects(File, set.Id, set.Bonuses.SelectMany(b => b.Effects), false);
        }
    }

    public static void Validate(
        IReadOnlyList<SkillDef>? skills, IReadOnlyList<EnemyDef>? enemies, StageConfig? stage,
        List<DataError> errors, IReadOnlyList<ClassId>? classes = null)
    {
        if (skills != null)
        {
            Duplicates("skills.json", skills.Select(s => s.Id), errors);
            foreach (var classId in classes ?? skills.SelectMany(s => s.Classes).Select(c => c.Class).Distinct().ToList())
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

    /// <summary>Whatever names a class has to name one of the class data.</summary>
    public static void ValidateClasses(
        IReadOnlyList<ClassId>? classes, IReadOnlyList<SkillDef>? skills, ClassTiers? tiers,
        ProgressionConfig? progression, List<DataError> errors)
    {
        if (classes == null)
        {
            return;
        }

        void Named(string file, string id, ClassId named)
        {
            if (!classes.Contains(named))
            {
                errors.Add(new DataError(
                    file, id, "class", $"unknown value '{named}', expected one of: {string.Join(", ", classes)}"));
            }
        }

        foreach (var skill in skills ?? Array.Empty<SkillDef>())
        {
            foreach (var entry in skill.Classes)
            {
                Named("skills.json", skill.Id, entry.Class);
            }
        }

        foreach (var gauge in tiers?.Gauges ?? Array.Empty<GaugeDef>())
        {
            Named("class-tiers.json", gauge.Id, gauge.Class);
        }

        foreach (var passive in tiers?.Passives ?? Array.Empty<TierPassiveDef>())
        {
            Named("class-tiers.json", passive.Id, passive.Class);
        }

        if (classes.Distinct().Count() != classes.Count)
        {
            errors.Add(new DataError("progression.json", "", "classes", "a class is listed twice"));
        }

        foreach (var named in progression?.SecretClasses ?? Array.Empty<ClassId>())
        {
            Named("progression.json", "secretClasses", named);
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
