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

    private static SkillDef Skill(JsonObject o)
    {
        var id = o.String("id");
        var name = o.String("name");
        var kind = o.Enum<SkillKind>("kind");
        var classes = o.Objects("classes", Class);
        if (o.Has("classes") && classes.Count == 0)
        {
            o.Error("classes", "needs at least one class");
        }

        foreach (var repeated in classes.GroupBy(c => c.Class).Where(g => g.Count() > 1))
        {
            o.Error("classes", $"class {repeated.Key} is listed twice");
        }

        var maxLevel = o.Int("maxLevel");
        var effects = o.Objects("effects", EffectParser.Parse);
        IReadOnlyList<SkillTag> tags = o.Has("tags") ? o.EnumList<SkillTag>("tags") : Array.Empty<SkillTag>();

        if (kind == SkillKind.Passive)
        {
            return new SkillDef(
                id, name, kind, classes, maxLevel, null, null, tags, 0, 0, 0, false, null, effects);
        }

        if (tags.Count(t => t == SkillTag.Spell || t == SkillTag.Physical) != 1)
        {
            o.Error("tags", "an active skill needs exactly one of spell or physical");
        }

        return new SkillDef(
            id, name, kind, classes, maxLevel,
            o.Enum<SkillCategory>("category"),
            o.Enum<NoteType>("noteType"),
            tags,
            o.Ms("cooldownMs"),
            o.Int("mpCost"),
            o.OptionalMs("castTimeMs"),
            o.Bool("isBig"),
            Targeting(o),
            effects);
    }

    private static SkillClassDef Class(JsonObject o) =>
        new SkillClassDef(o.Enum<ClassId>("class"), o.Int("unlockLevel"), o.Objects("requires", Requirement));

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
