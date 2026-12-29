using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using IdleRpg.Core;

namespace IdleRpg.Data.Parsing;

internal static class EffectParser
{
    public static EffectDef Parse(JsonObject o)
    {
        var type = o.String("type");
        switch (type)
        {
            case "damage":
                return new DamageEffect(
                    o.Enum<AtkType>("atk"),
                    Scaled(o),
                    o.OptionalInt("hits", 1),
                    o.OptionalInt("hitsPerLevel"),
                    o.OptionalBool("neverMiss"),
                    o.Has("bonusVs") ? BonusVs(o) : null,
                    o.OptionalBool("retarget"))
                {
                    Element = o.OptionalString("element"),
                };
            case "heal":
                return new HealEffect(AtkOrMaxHp(o), Scaled(o));
            case "shield":
                return new ShieldEffect(AtkOrMaxHp(o), Scaled(o), o.Ms("durationMs"));
            case "overTime":
                var kind = o.Enum<OverTimeKind>("kind");
                return new OverTimeEffect(
                    kind,
                    o.Has("statusId") ? o.Enum<StatusId>("statusId") : (StatusId?)null,
                    kind == OverTimeKind.Heal ? AtkOrMaxHp(o) : o.Enum<AtkType>("atk"),
                    Scaled(o, "totalBase", "totalPerLevel"),
                    o.Ms("durationMs"));
            case "status":
                return new StatusEffect(
                    o.Enum<StatusId>("statusId"),
                    o.Ms("durationMs"),
                    o.OptionalInt("valueBp"),
                    Scaled(o, "chanceBase", "chancePerLevel"))
                {
                    ValuePerLevelBp = o.OptionalInt("valuePerLevelBp"),
                };
            case "nextHit":
                return new NextHitEffect(Scaled(o), o.OptionalBool("crit"));
            case "modifier":
                return new ModifierEffect(
                    o.String("stat"),
                    Scaled(o),
                    o.NullableMs("durationMs"),
                    o.Enum<Affects>("target"),
                    o.OptionalString("choice"))
                {
                    Filter = o.Has("filter") ? Filter(o.Object("filter")!) : null,
                    While = o.Has("while") ? ItemParser.While(o) : null,
                };
            case "displace":
                var mode = o.Enum<DisplaceMode>("mode");
                var needsDistance = mode != DisplaceMode.JumpBehind && mode != DisplaceMode.JumpToFarthest
                    && mode != DisplaceMode.JumpToRearmost;
                return new DisplaceEffect(mode, needsDistance ? o.Int("distance") : o.OptionalInt("distance"))
                {
                    MinDistance = mode == DisplaceMode.EmergeBehind ? o.Int("minDistance") : 0,
                };
            case "area":
                return new AreaEffect(o.Ms("durationMs"), o.Ms("intervalMs"), o.Objects("effects", Parse));
            case "summon":
                return new SummonEffect(
                    o.String("unitId"), o.Int("count"), o.Ms("durationMs"), o.String("statsFrom"))
                {
                    Total = o.Has("totalBase") ? Scaled(o, "totalBase", "totalPerLevel") : new ScaledValue(0, 0),
                    IntervalMs = o.OptionalInt("intervalMs", 1000),
                    Range = o.OptionalInt("range", 1),
                    HpShareBp = o.OptionalInt("hpShareBp"),
                    OncePerEnemy = o.OptionalBool("oncePerEnemy"),
                    Moves = o.OptionalBool("moves"),
                };
            case "trigger":
                return new TriggerEffect(
                    o.String("on"),
                    o.Objects("effects", Parse),
                    o.Has("durationMs") ? o.NullableMs("durationMs") : null,
                    o.OptionalMs("internalCooldownMs"))
                {
                    Filter = o.Has("filter") ? Filter(o.Object("filter")!) : null,
                    View = o.Has("view") ? o.String("view") : null,
                    ChanceBp = o.OptionalInt("chanceBp"),
                    Every = o.OptionalInt("every"),
                    OncePerAction = o.OptionalBool("oncePerAction"),
                    While = o.Has("while") ? ItemParser.While(o) : null,
                };
            case "castSkill":
                var id = o.String("skill");
                var level = o.Int("level");
                var cast = o.Context.Skills(id);
                if (cast == null || cast.Kind != SkillKind.Active)
                {
                    o.Error("skill", $"'{id}' is not an active skill");
                }
                else if (cast.Category == SkillCategory.Mobility)
                {
                    o.Error("skill", $"'{id}' is a mobility skill and cannot be cast by an effect");
                }

                if (level < 1)
                {
                    o.Error("level", "must be 1 or more");
                }

                if (cast == null)
                {
                    return new CustomEffect("", new ReadOnlyDictionary<string, string>(new Dictionary<string, string>()));
                }

                return new CastSkillEffect(cast, level);
            case "next":
                return new NextActionEffect(
                    o.OptionalInt("damageScaleBp", Bp.One), o.OptionalInt("copies", 1), o.OptionalBool("noCooldown"))
                {
                    Filter = o.Has("filter") ? Filter(o.Object("filter")!) : null,
                };
            case "custom":
                return new CustomEffect(o.String("handler"), Params(o));
            default:
                if (o.Has("type"))
                {
                    o.Error("type", $"unknown effect type '{type}'");
                }

                // Other fields cannot be judged without a type.
                o.FieldNames();
                return new CustomEffect("", new ReadOnlyDictionary<string, string>(new Dictionary<string, string>()));
        }
    }

    private static ScaledValue Scaled(JsonObject o, string baseField = "base", string perLevelField = "perLevel")
    {
        var stepped = o.Has("stepEvery") || o.Has("stepValue");
        var stepEvery = stepped ? o.Int("stepEvery") : 0;
        if (stepped && o.Has("stepEvery") && stepEvery <= 0)
        {
            o.Error("stepEvery", "must be greater than 0");
        }

        return new ScaledValue(
            o.Int(baseField),
            stepped ? o.OptionalInt(perLevelField) : o.Int(perLevelField),
            stepEvery,
            stepped ? o.Int("stepValue") : 0);
    }

    private static AtkType? AtkOrMaxHp(JsonObject o)
    {
        var ofMaxHp = o.OptionalBool("ofMaxHp");
        var hasAtk = o.Has("atk");
        if (ofMaxHp == hasAtk)
        {
            o.Error("atk", "exactly one of atk or ofMaxHp is required");
        }

        return hasAtk ? o.Enum<AtkType>("atk") : (AtkType?)null;
    }

    private static BonusVsDef? BonusVs(JsonObject o)
    {
        var bonus = o.Object("bonusVs");
        if (bonus == null)
        {
            return null;
        }

        var result = new BonusVsDef(bonus.Enum<UnitTag>("tag"), bonus.Int("bonusBp"));
        bonus.Finish();
        return result;
    }

    public static TagFilterDef Filter(JsonObject o)
    {
        var found = new TagFilterDef(
            o.Has("all") ? o.StringList("all") : Array.Empty<string>(),
            o.Has("any") ? o.StringList("any") : Array.Empty<string>(),
            o.Has("none") ? o.StringList("none") : Array.Empty<string>());
        o.Finish();
        return found;
    }

    public static IReadOnlyDictionary<string, string> Params(JsonObject o)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var parameters = o.Object("params");
        if (parameters != null)
        {
            foreach (var name in parameters.FieldNames())
            {
                values[name] = parameters.RawText(name);
            }
        }

        return new ReadOnlyDictionary<string, string>(values);
    }
}
