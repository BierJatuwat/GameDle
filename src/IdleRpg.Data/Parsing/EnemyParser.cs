using System.Collections.Generic;
using System.Text.Json;
using IdleRpg.Core;

namespace IdleRpg.Data.Parsing;

internal static class EnemyParser
{
    public static IReadOnlyList<EnemyDef> ParseEnemies(JsonContext context, JsonElement root) =>
        JsonObject.RootList(context, root, Enemy).AsReadOnly();

    private static EnemyDef Enemy(JsonObject o) =>
        new EnemyDef(
            o.String("id"),
            o.String("name"),
            o.EnumList<UnitTag>("tags"),
            o.Int("hpScaleBp"),
            o.Int("atkScaleBp"),
            o.Int("attackRange"),
            o.Int("armor"),
            o.Int("magicResist"),
            o.Int("evasionBp"),
            o.Enum<Behavior>("behavior"),
            o.Objects("skills", Skill))
        {
            MoveMsScaleBp = o.OptionalInt("moveMsScaleBp", 10000),
            BaseHp = o.Int("baseHp"),
            BaseAtk = o.Int("baseAtk"),
            About = o.OptionalString("about") ?? "",
        };

    private static EnemySkillDef Skill(JsonObject o)
    {
        // Name the enemy skill in errors as enemy/skill.
        var id = o.String("id");
        o.Id = o.Id + "/" + id;
        return new EnemySkillDef(
            id,
            o.Ms("cooldownMs"),
            o.OptionalMs("initialCooldownMs"),
            o.OptionalMs("castTimeMs"),
            o.Bool("isBig"),
            SkillParser.Targeting(o)!,
            o.Objects("effects", EffectParser.Parse))
        {
            Category = o.Has("category") ? o.Enum<SkillCategory>("category") : (SkillCategory?)null,
            AllyHpBelowBp = o.Has("allyHpBelowBp") ? o.Int("allyHpBelowBp") : (int?)null,
            Tags = o.Has("tags") ? o.StringList("tags") : new[] { "physical" },
        };
    }
}
