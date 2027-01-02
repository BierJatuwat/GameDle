using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using IdleRpg.Core;

namespace IdleRpg.Data.Parsing;

internal static class SkillParser
{
    public static IReadOnlyList<SkillDef> ParseSkills(JsonContext context, JsonElement root) =>
        JsonObject.RootList(context, root, Skill).AsReadOnly();

    public static TargetingDef? Targeting(JsonObject owner)
    {
        var o = owner.Object("targeting");
        if (o == null)
        {
            return null;
        }

        ShapeDef shape = new ShapeDef(ShapeType.Single);
        var s = o.Object("shape");
        if (s != null)
        {
            var type = s.Enum<ShapeType>("type");
            shape = new ShapeDef(
                type,
                Radius: type == ShapeType.Circle ? s.Int("radius") : 0,
                Depth: type == ShapeType.Cone ? s.Int("depth") : 0,
                Length: type == ShapeType.Line ? s.Int("length") : 0,
                Width: type == ShapeType.Wall ? s.Int("width") : 0,
                Count: type == ShapeType.Chain ? s.Int("count") : 0);
            s.Finish();
        }

        var result = new TargetingDef(
            o.Int("range"), shape, o.Enum<Affects>("affects"), o.OptionalBool("lockCellAtCastStart"),
            o.Has("requiresTag") ? o.Enum<UnitTag>("requiresTag") : (UnitTag?)null);
        o.Finish();
        return result;
    }

    private static OffHandDef? OffHand(JsonObject owner)
    {
        if (!owner.Has("offHand") || owner.Object("offHand") is not { } o)
        {
            return null;
        }

        var allowed = new OffHandDef(o.StringList("main"), o.StringList("weapons"), Scaled(o, "scaleBp")!);
        if (o.Has("mastery") && o.Object("mastery") is { } m)
        {
            allowed = allowed with
            {
                Mastery = new OffHandMastery(
                    m.Int("skillLevel"), m.Int("classLevel"), m.StringList("main"), m.StringList("weapons"),
                    m.OptionalInt("capacity")),
            };
            m.Finish();
        }

        o.Finish();
        return allowed;
    }

    private static SkillDef Skill(JsonObject o)
    {
        var id = o.String("id");
        var name = o.String("name");
        var kind = o.Enum<SkillKind>("kind");
        var classes = o.Objects("classes", Class);
        if (o.Has("classes") && classes.Count == 0 && !o.Context.Classless)
        {
            o.Error("classes", "needs at least one class");
        }

        foreach (var repeated in classes.GroupBy(c => c.Class).Where(g => g.Count() > 1))
        {
            o.Error("classes", $"class {repeated.Key} is listed twice");
        }

        var maxLevel = o.Int("maxLevel");
        var effects = o.Objects("effects", EffectParser.Parse);
        var tags = o.Has("tags") ? o.StringList("tags") : Array.Empty<string>();
        var weaponAttack = o.Has("weaponAttack") ? o.String("weaponAttack") : null;
        // A tag as well, so that items and rules can pick these skills out.
        if (weaponAttack != null && weaponAttack != "none")
        {
            tags = tags.Concat(new[] { "weaponSkill" }).ToList();
        }

        var capacity = o.Int("capacity");
        var capacityPerRank = o.Int("capacityPerRank");

        if (kind == SkillKind.Passive)
        {
            return new SkillDef(
                id, name, kind, classes, maxLevel, null, null, tags, 0, 0, false, null, effects)
            {
                Capacity = capacity,
                CapacityPerRank = capacityPerRank,
                CapacityDiscountBp = o.Has("capacityDiscount") ? Scaled(o, "capacityDiscount") : null,
                CapacityBonus = o.Has("capacityBonus") ? Scaled(o, "capacityBonus") : null,
                OffHand = OffHand(o),
            };
        }

        if (tags.Count(t => t is "spell" or "physical") != 1)
        {
            o.Error("tags", "an active skill needs exactly one of spell or physical");
        }

        var awakes = o.Has("awakes") ? o.Objects("awakes", Awake) : (IReadOnlyList<AwakeDef>)Array.Empty<AwakeDef>();
        for (var i = 0; i < awakes.Count; i++)
        {
            if (awakes[i].Tier != i + 1)
            {
                o.Error("awakes", "tiers must be listed as 1, 2, 3");
            }
        }

        var category = o.Enum<SkillCategory>("category");
        var mobility = o.Has("mobility") ? Mobility(o) : null;
        if ((category == SkillCategory.Mobility) != (mobility != null))
        {
            o.Error("mobility", "goes with the mobility category, and that category needs it");
        }

        return new SkillDef(
            id, name, kind, classes, maxLevel,
            category,
            o.Enum<NoteType>("noteType"),
            tags,
            o.Ms("cooldownMs"),
            o.OptionalMs("castTimeMs"),
            o.Bool("isBig"),
            Targeting(o),
            effects)
        {
            Capacity = capacity,
            CapacityPerRank = capacityPerRank,
            Mobility = mobility,
            Purpose = o.Has("purpose") ? o.Enum<BuffPurpose>("purpose") : (BuffPurpose?)null,
            UsesWeaponRange = o.OptionalBool("usesWeaponRange"),
            WeaponAttack = weaponAttack,
            ExtraTargets = o.Has("extraTargets") ? Extra(o) : null,
            Awakes = awakes,
            Forms = o.Has("forms") ? o.Objects("forms", Form) : (IReadOnlyList<SkillForm>)Array.Empty<SkillForm>(),
            Traits = o.Has("traits") ? o.Objects("traits", Trait) : (IReadOnlyList<SkillTrait>)Array.Empty<SkillTrait>(),
            CooldownStepEvery = o.OptionalInt("cooldownStepEvery"),
            CooldownStepMs = o.OptionalMs("cooldownStepMs"),
        };
    }

    private static SkillForm Form(JsonObject o) =>
        new SkillForm(o.String("group"), o.String("name"))
        {
            Targeting = o.Has("targeting") ? Targeting(o) : null,
            DamageScaleBp = o.Has("damageScaleBp") ? o.Int("damageScaleBp") : (int?)null,
            Effects = o.Has("effects")
                ? o.Objects("effects", EffectParser.Parse)
                : (IReadOnlyList<EffectDef>)Array.Empty<EffectDef>(),
            DropDisplace = o.OptionalBool("dropDisplace"),
            Mobility = o.Has("mobility") ? Mobility(o) : null,
        };

    private static FormTargeting FormAim(JsonObject o) =>
        new FormTargeting(o.String("group"), Targeting(o)!);

    private static MobilityDef? Mobility(JsonObject owner)
    {
        var o = owner.Object("mobility");
        if (o == null)
        {
            return null;
        }

        var value = new MobilityDef(
            o.Enum<MobilityPurpose>("purpose"), o.Enum<MobilityMode>("mode"), o.Enum<MobilityStyle>("style"),
            o.OptionalInt("carry"))
        {
            Retreat = o.OptionalInt("retreat"),
        };
        o.Finish();
        return value;
    }

    private static ExtraTargetsDef? Extra(JsonObject owner)
    {
        var o = owner.Object("extraTargets");
        if (o == null)
        {
            return null;
        }

        var value = new ExtraTargetsDef(o.Int("perRank"), o.Int("radius"));
        o.Finish();
        return value;
    }

    private static ScaledValue? Scaled(JsonObject owner, string name)
    {
        var o = owner.Object(name);
        if (o == null)
        {
            return null;
        }

        var value = new ScaledValue(o.Int("base"), o.Int("perLevel"));
        o.Finish();
        return value;
    }

    private static AwakeDef Awake(JsonObject o)
    {
        var tier = o.Int("tier");
        return o.Has("choices")
            ? new AwakeDef(tier, null, o.Objects("choices", Patch))
            {
                DefaultsToFirst = o.OptionalBool("defaultsToFirst"),
            }
            : new AwakeDef(tier, Patch(o), Array.Empty<AwakePatch>());
    }

    public static AwakePatch Patch(JsonObject o)
    {
        IReadOnlyList<EffectDef> Effects(string field) =>
            o.Has(field) ? o.Objects(field, EffectParser.Parse) : (IReadOnlyList<EffectDef>)Array.Empty<EffectDef>();

        return new AwakePatch
        {
            Effects = Effects("effects"),
            SelfEffects = Effects("selfEffects"),
            Traits = o.Has("traits") ? o.Objects("traits", Trait) : (IReadOnlyList<SkillTrait>)Array.Empty<SkillTrait>(),
            Targeting = o.Has("targeting") ? Targeting(o) : null,
            FormTargeting = o.Has("forms")
                ? o.Objects("forms", FormAim)
                : (IReadOnlyList<FormTargeting>)Array.Empty<FormTargeting>(),
            Category = o.Has("category") ? o.Enum<SkillCategory>("category") : (SkillCategory?)null,
            Hits = o.Has("hits") ? o.Int("hits") : (int?)null,
            DamageScaleBp = o.Has("damageScaleBp") ? o.Int("damageScaleBp") : (int?)null,
            HealScaleBp = o.Has("healScaleBp") ? o.Int("healScaleBp") : (int?)null,
            ShieldScaleBp = o.Has("shieldScaleBp") ? o.Int("shieldScaleBp") : (int?)null,
            OverTimeScaleBp = o.Has("overTimeScaleBp") ? o.Int("overTimeScaleBp") : (int?)null,
            ModifierScaleBp = o.Has("modifierScaleBp") ? o.Int("modifierScaleBp") : (int?)null,
            StatusDurationMs = o.Has("statusDurationMs") ? o.Ms("statusDurationMs") : (int?)null,
            CooldownScaleBp = o.Has("cooldownScaleBp") ? o.Int("cooldownScaleBp") : (int?)null,
            Copies = o.Has("copies") ? Copies(o) : null,
        };
    }

    private static CopiesDef? Copies(JsonObject owner)
    {
        var o = owner.Object("copies");
        if (o == null)
        {
            return null;
        }

        var value = new CopiesDef(o.Int("count"), o.Int("damageScaleBp"), o.OptionalBool("repeatTargets"));
        if (value.Count < 2)
        {
            o.Error("count", "must be 2 or more");
        }

        o.Finish();
        return value;
    }

    private static SkillTrait Trait(JsonObject o)
    {
        var name = o.String("name");
        if (o.Has("name") && !SkillTrait.Known.Contains(name))
        {
            o.Error("name", $"unknown trait '{name}'");
        }

        return new SkillTrait(name, o.OptionalInt("value"), o.OptionalInt("radius"))
        {
            Count = o.OptionalInt("count"),
            DurationMs = o.OptionalMs("durationMs"),
            CostBp = o.OptionalInt("costBp"),
            FloorBp = o.OptionalInt("floorBp"),
        };
    }

    private static SkillClassDef Class(JsonObject o) =>
        new SkillClassDef(new ClassId(o.String("class")), o.Int("unlockLevel"), o.Objects("requires", Requirement));

    private static SkillRequirement Requirement(JsonObject o)
    {
        var skill = o.OptionalString("skill");
        var anyOf = o.Has("anyOfUnlockLevel") ? o.Int("anyOfUnlockLevel") : (int?)null;
        if ((skill == null) == (anyOf == null))
        {
            o.Error("skill", "exactly one of skill or anyOfUnlockLevel is required");
        }

        return new SkillRequirement(skill, anyOf, o.Int("level"));
    }
}
