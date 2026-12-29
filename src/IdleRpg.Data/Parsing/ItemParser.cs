using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using IdleRpg.Core;

namespace IdleRpg.Data.Parsing;

/// <summary>Items, their rows, sets and the tables that say how they come out.</summary>
internal static class ItemParser
{
    private const int FullChanceBp = Bp.One;

    public static ItemCatalog Parse(
        JsonContext context, JsonElement root, IReadOnlyList<WeaponDef> weapons)
    {
        var catalog = ItemCatalog.Empty with { Weapons = weapons };
        var top = JsonObject.From(context, root, "", "");
        if (top == null)
        {
            return catalog;
        }

        catalog = catalog with
        {
            Slots = top.Objects("slots", o =>
            {
                o.UseOwnId();
                var slot = new SlotDef(o.String("id"), o.String("name"), o.Int("positions"))
                {
                    HoldsWeapon = o.OptionalBool("holdsWeapon"),
                    TakenByTwoHanded = o.OptionalBool("takenByTwoHanded"),
                    TakesSecondWeapon = o.OptionalBool("takesSecondWeapon"),
                };
                if (slot.Positions < 1)
                {
                    o.Error("positions", "must be 1 or more");
                }

                return slot;
            }),
            Kinds = top.Objects("kinds", o =>
            {
                o.UseOwnId();
                var roll = o.String("roll");
                if (roll is not ("rolled" or "all"))
                {
                    o.Error("roll", "must be rolled or all");
                }

                return new ItemKindDef(
                    o.String("id"), o.String("name"), o.Int("rows"), roll == "rolled",
                    o.OptionalBool("allowsProcTriggers"));
            }),
            Tiers = top.Objects("tiers", o => new ItemTierDef(o.Int("rows"), o.Int("chanceBp"))),
            Groups = top.Objects("groups", o =>
            {
                o.UseOwnId();
                var group = new RowGroupDef(o.String("id"), o.String("name"), o.Int("weight"));
                if (group.Weight < 1)
                {
                    o.Error("weight", "must be 1 or more");
                }

                return group;
            }),
            Rolls = Rolls(top, out var twoHanded),
            TwoHanded = twoHanded,
            Items = top.Objects("items", Item),
            Sets = top.Objects("sets", Set),
        };
        top.Finish();
        return catalog;
    }

    private static ItemRollRules Rolls(JsonObject top, out IReadOnlyList<TwoHandedRule> twoHanded)
    {
        twoHanded = Array.Empty<TwoHandedRule>();
        var o = top.Object("rolls");
        if (o == null)
        {
            return ItemCatalog.Empty.Rolls;
        }

        twoHanded = o.Objects("twoHanded", t =>
        {
            var type = t.String("type");
            if (!Types.Contains(type))
            {
                t.Error("type", $"unknown item effect '{type}'");
            }

            return new TwoHandedRule(type, t.OptionalInt("scaleBp", Bp.One), t.OptionalInt("add"));
        });
        var rules = new ItemRollRules(o.Int("baseSpreadBp"), o.Int("topFrom"));
        if (rules.BaseSpreadBp < 0 || rules.BaseSpreadBp >= Bp.One)
        {
            o.Error("baseSpreadBp", "must be from 0 to 9999");
        }

        if (rules.TopFrom < 1 || rules.TopFrom > ItemInstance.Positions)
        {
            o.Error("topFrom", $"must be from 1 to {ItemInstance.Positions}");
        }

        o.Finish();
        return rules;
    }

    private static readonly string[] Types =
    {
        "stat", "flat", "modifier", "capacity", "skillLevel", "grantSkill", "trigger", "skillPatch", "convert",
        "rule",
    };

    private static ItemDef Item(JsonObject o)
    {
        o.UseOwnId();
        var requires = new Dictionary<StatId, int>();
        if (o.Has("requires") && o.Object("requires") is { } wanted)
        {
            foreach (var name in wanted.FieldNames())
            {
                if (Enum.TryParse<StatId>(name, true, out var stat))
                {
                    requires[stat] = wanted.Int(name);
                }
                else
                {
                    wanted.Error(name, $"unknown stat '{name}'");
                }
            }
        }

        return new ItemDef(
            o.String("id"), o.String("name"), o.String("description"), o.String("kind"), o.String("slot"),
            Effects(o, "base"),
            o.Objects("rows", Row),
            Effects(o, "powers"))
        {
            Weapon = o.OptionalString("weapon"),
            Tags = o.Has("tags") ? o.StringList("tags") : Array.Empty<string>(),
            Set = o.OptionalString("set"),
            Requires = requires,
        };
    }

    private static ItemRowDef Row(JsonObject o)
    {
        o.UseOwnId();
        var id = o.String("id");
        // The loader puts the item's id in front to tell the balance rows apart.
        var row = new ItemRowDef(
            id.Substring(id.IndexOf('/') + 1), o.String("group"), ItemTriggerOrEffect(o.Object("effect")),
            o.OptionalInt("min"), o.OptionalInt("max"), o.OptionalInt("step"));
        if (row.Max < row.Min || (row.Max > row.Min && (row.Step < 1 || (row.Max - row.Min) % row.Step != 0)))
        {
            o.Error("step", "max must be min plus a whole number of steps");
        }

        return row;
    }

    private static ItemSetDef Set(JsonObject o)
    {
        o.UseOwnId();
        return new ItemSetDef(
            o.String("id"), o.String("name"), o.StringList("pieces"),
            o.Objects("bonuses", b => new SetBonusDef(b.Int("count"), Effects(b, "effects"))));
    }

    public static IReadOnlyList<ItemEffect> Effects(JsonObject owner, string field) =>
        owner.Has(field)
            ? owner.Objects(field, o => Effect(o)!)
            : (IReadOnlyList<ItemEffect>)Array.Empty<ItemEffect>();

    private static ItemEffect ItemTriggerOrEffect(JsonObject? o)
    {
        if (o == null)
        {
            return new CapacityGrant();
        }

        var effect = Effect(o);
        o.Finish();
        return effect;
    }

    public static ItemEffect Effect(JsonObject o)
    {
        var type = o.String("type");
        var value = o.OptionalInt("value");
        ItemEffect effect;
        switch (type)
        {
            case "stat":
                effect = new StatBonus(o.Enum<StatId>("stat"));
                break;
            case "flat":
                effect = new FlatBonus(Known(o, "stat", ItemStats.Flats));
                break;
            case "modifier":
                var modifier = new ModifierBonus(Known(o, "stat", ItemStats.Modifiers))
                {
                    Filter = o.Has("filter") ? EffectParser.Filter(o.Object("filter")!) : null,
                };
                if (modifier.Filter != null && !ItemStats.Filtered.Contains(modifier.Stat))
                {
                    o.Error("filter", $"'{modifier.Stat}' takes no filter");
                }

                effect = modifier;
                break;
            case "capacity":
                effect = new CapacityGrant();
                break;
            case "skillLevel":
                effect = new SkillLevelBonus(Selector(o));
                break;
            case "grantSkill":
                effect = new SkillGrant(Skill(o));
                break;
            case "trigger":
                effect = new ItemTrigger(Trigger(o));
                value = o.OptionalInt("chanceBp", value);
                if (value < 0 || value >= FullChanceBp)
                {
                    o.Error("chanceBp", "must be from 1 to 9999, or left out for always");
                }

                break;
            case "skillPatch":
                var patch = o.Object("patch");
                var made = new AwakePatch();
                if (patch != null)
                {
                    made = SkillParser.Patch(patch);
                    patch.Finish();
                }

                effect = new SkillPatchBonus(Selector(o), made);
                break;
            case "convert":
                var attack = Known(o, "attack", new[] { ItemStats.PAtk, ItemStats.MAtk });
                effect = new StatConvert(attack, o.Enum<StatId>("from"));
                break;
            case "rule":
                var name = o.String("rule");
                var given = o.Has("params") ? EffectParser.Params(o) : new Dictionary<string, string>();
                var rule = o.Context.Rules.FirstOrDefault(r => r.Name == name);
                if (rule == null)
                {
                    o.Error("rule", $"unknown rule '{name}'");
                }
                else if (!rule.Params.OrderBy(p => p, StringComparer.Ordinal)
                    .SequenceEqual(given.Keys.OrderBy(p => p, StringComparer.Ordinal)))
                {
                    o.Error("params", $"rule '{name}' takes: {string.Join(", ", rule.Params)}");
                }

                effect = new RuleGrant(name, given);
                break;
            default:
                o.Error("type", $"unknown item effect '{type}'");
                o.FieldNames();
                return new CapacityGrant();
        }

        if (o.Has("while"))
        {
            var condition = While(o);
            if (effect is not (FlatBonus or ModifierBonus or ItemTrigger or RuleGrant))
            {
                o.Error("while", $"'{type}' is worked out before the fight and takes no while");
            }
            else if (effect is FlatBonus flat && !ItemStats.ConditionalFlats.Contains(flat.Stat))
            {
                o.Error("while", $"'{flat.Stat}' is fixed at the start of a fight");
            }
            else if (effect is RuleGrant)
            {
                o.Error("while", "a rule takes no while");
            }

            effect = effect with { While = condition };
        }

        return effect with { Value = value };
    }

    public static SkillConditions While(JsonObject owner)
    {
        var o = owner.Object("while");
        if (o == null)
        {
            return new SkillConditions();
        }

        var condition = new SkillConditions
        {
            SelfHpBelowBp = o.Has("selfHpBelowBp") ? o.Int("selfHpBelowBp") : (int?)null,
            AdjacentEnemiesAtLeast = o.Has("adjacentEnemiesAtLeast") ? o.Int("adjacentEnemiesAtLeast") : (int?)null,
            InDangerArea = o.OptionalBool("inDangerArea"),
        };
        if (condition == new SkillConditions())
        {
            o.Error("", "needs selfHpBelowBp, adjacentEnemiesAtLeast or inDangerArea");
        }

        o.Finish();
        return condition;
    }

    private static TriggerEffect Trigger(JsonObject o) =>
        new TriggerEffect(
            o.String("on"),
            o.Objects("effects", EffectParser.Parse),
            null,
            o.OptionalMs("internalCooldownMs"))
        {
            Filter = o.Has("filter") ? EffectParser.Filter(o.Object("filter")!) : null,
            View = o.OptionalString("view"),
            Every = o.OptionalInt("every"),
            OncePerAction = !o.Has("oncePerAction") || o.Bool("oncePerAction"),
            IgnoresProc = !o.OptionalBool("allowProc"),
        };

    private static SkillSelector Selector(JsonObject o)
    {
        var skill = o.OptionalString("skill");
        var tags = o.Has("tags") ? EffectParser.Filter(o.Object("tags")!) : null;
        if ((skill == null) == (tags == null))
        {
            o.Error("skill", "exactly one of skill or tags is required");
        }
        else if (skill != null && o.Context.Skills(skill) == null)
        {
            o.Error("skill", $"unknown skill '{skill}'");
        }

        return new SkillSelector(skill, tags);
    }

    private static SkillDef Skill(JsonObject o)
    {
        var id = o.String("skill");
        var skill = o.Context.ItemSkills(id);
        if (skill == null)
        {
            o.Error("skill", $"'{id}' is not an item skill");
        }

        return skill ?? Missing;
    }

    private static readonly SkillDef Missing = new SkillDef(
        "", "", SkillKind.Passive, Array.Empty<SkillClassDef>(), 1, null, null, Array.Empty<string>(), 0, 0, false,
        null, Array.Empty<EffectDef>());

    private static string Known(JsonObject o, string field, IReadOnlyList<string> known)
    {
        var text = o.String(field);
        if (o.Has(field) && !known.Contains(text))
        {
            o.Error(field, $"unknown value '{text}'");
        }

        return text;
    }
}
