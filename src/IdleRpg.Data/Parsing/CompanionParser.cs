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

    private static CompanionDef Type(JsonObject o) =>
        new CompanionDef(
            o.String("id"),
            o.String("name"),
            o.Enum<Behavior>("behavior"),
            o.Int("hpBp"),
            o.Int("atkBp"),
            o.Int("armorBp"),
            o.Int("magicResistBp"),
            o.Int("attackRange"),
            o.Objects("skills", Skill))
        {
            Attack = o.Has("attack") ? o.Enum<AtkType>("attack") : AtkType.P,
        };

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
