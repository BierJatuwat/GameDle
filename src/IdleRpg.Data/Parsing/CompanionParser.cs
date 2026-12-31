using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using IdleRpg.Core;

namespace IdleRpg.Data.Parsing;

internal static class CompanionParser
{
    public static CompanionRules? Parse(JsonContext context, JsonElement root)
    {
        var o = JsonObject.From(context, root, "", "");
        if (o == null)
        {
            return null;
        }

        var rules = new CompanionRules(o.Ms("returnMs"), o.Int("maxSkills"), o.Objects("types", Type));
        o.Finish();
        var ids = rules.Types.Select(t => t.Id)
            .Concat(rules.Types.SelectMany(t => t.Skills.Select(s => s.Id)));
        foreach (var repeated in ids.GroupBy(i => i).Where(g => g.Count() > 1))
        {
            context.Error(repeated.Key, "id", "used more than once");
        }

        return rules;
    }

    private static CompanionDef Type(JsonObject o)
    {
        var id = o.String("id");
        var name = o.String("name");
        var behavior = o.Enum<Behavior>("behavior");
        var hp = o.Int("hpBp");

        // One share for every level, or points it grows through: never both.
        var grows = o.Has("atkByLevel");
        if (grows && o.Has("atkBp"))
        {
            o.Error("atkBp", "exactly one of atkBp or atkByLevel is required");
        }

        IReadOnlyList<LevelBp> points = grows ? o.Objects("atkByLevel", Point) : Array.Empty<LevelBp>();
        if (grows && points.Count == 0)
        {
            o.Error("atkByLevel", "needs at least one point");
        }

        var atk = !grows || o.Has("atkBp") ? o.Int("atkBp") : points.Count > 0 ? points[points.Count - 1].Bp : 0;
        return new CompanionDef(
            id, name, behavior, hp, atk,
            o.Int("armorBp"),
            o.Int("magicResistBp"),
            o.Int("attackRange"),
            o.Objects("skills", Skill))
        {
            Attack = o.Has("attack") ? o.Enum<AtkType>("attack") : AtkType.P,
            AtkByLevel = points,
        };
    }

    private static LevelBp Point(JsonObject o) => new LevelBp(o.Int("level"), o.Int("bp"));

    private static CompanionSkillDef Skill(JsonObject o)
    {
        var id = o.String("id");
        o.Id = o.Id + "/" + id;
        return new CompanionSkillDef(
            id,
            o.String("name"),
            o.Has("category") ? o.Enum<SkillCategory>("category") : (SkillCategory?)null,
            o.Ms("cooldownMs"),
            SkillParser.Targeting(o)!,
            o.Objects("effects", EffectParser.Parse))
        {
            Tags = o.Has("tags") ? o.StringList("tags") : new[] { "physical" },
        };
    }
}
