using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.Json;
using IdleRpg.Core;

namespace IdleRpg.Data.Parsing;

internal static class ConfigParser
{
    public static StageConfig? ParseStage(JsonContext context, JsonElement root)
    {
        var o = JsonObject.From(context, root, "", "");
        if (o == null)
        {
            return null;
        }

        var result = new StageConfig(
            o.Int("growthBpPerStage"),
            o.Int("maxEnemiesOnBoard"),
            o.IntList("spawnRows"),
            o.Objects("presets", Preset),
            Child(o, "betweenStages", b => new BetweenStages(
                b.Int("winHealBp"), b.Int("loseStageBack")))!);
        o.Finish();
        return result;
    }

    public static ClassTiers? ParseClassTiers(JsonContext context, JsonElement root)
    {
        var o = JsonObject.From(context, root, "", "");
        if (o == null)
        {
            return null;
        }

        var levels = o.IntList("tierClassLevels");
        var gauges = o.Objects("gauges", g =>
        {
            g.UseOwnId();
            return new GaugeDef(
                g.String("id"), new ClassId(g.String("class")), g.Enum<GaugeCount>("countsOn"), g.IntList("fullAt"),
                g.Objects("uses", u => new GaugeUseDef(
                    u.String("id"), u.Int("minTier"), u.Bool("isBase"), u.String("effect"), u.IntList("valueBp"))
                {
                    Value2Bp = OptionalIntList(u, "value2Bp"),
                    Params = Numbers(u),
                }))
            {
                MaxCharges = OptionalIntList(g, "maxCharges"),
            };
        });
        var passives = o.Objects("passives", p =>
        {
            p.UseOwnId();
            return new TierPassiveDef(p.String("id"), new ClassId(p.String("class")), p.Int("minTier"))
            {
                ValueBp = OptionalIntList(p, "valueBp"),
                Params = Numbers(p),
            };
        });
        o.Finish();
        return new ClassTiers(levels, gauges) { Passives = passives };
    }

    public static CombatConfig? ParseCombat(JsonContext context, JsonElement root)
    {
        var o = JsonObject.From(context, root, "", "");
        if (o == null)
        {
            return null;
        }

        var result = new CombatConfig(
            o.Ms("tickMs"),
            o.Ms("maxDurationMs"),
            Child(o, "board", b => new BoardConfig(b.Int("cols"), b.Int("rows"), b.Int("playerRows")))!,
            o.Int("hitMinBp"),
            o.Int("hitMaxBp"),
            o.Int("statusMinBp"),
            o.Int("statusMaxBp"),
            o.Int("varianceMinBp"),
            o.Int("varianceMaxBp"),
            o.Int("basicAttackBp"),
            o.Ms("actionLockMs"),
            o.Ms("bigCastTimeMs"),
            o.Ms("bigCooldownThresholdMs"),
            o.Int("defaultSlowBp"),
            o.Ms("bossStatusImmunityMs"),
            Child(o, "poison", p => new PoisonConfig(p.Int("totalBp"), p.Ms("durationMs"), p.Int("maxStacks")))!,
            o.Int("treeSynergyBpPerLevel"),
            o.Int("maxActiveSlots"),
            o.Int("maxGaugeUses"),
            o.Ms("overTimeIntervalMs"),
            o.Int("damageModifierMinBp"),
            Child(o, "behavior", b => new BehaviorConfig(
                b.Int("retargetRangeMultiplier"), b.Int("flankerSearchRange"),
                b.Int("guardBackMaxDistance"), b.Ms("retreatCooldownMs"))
            {
                HazardWaitMs = b.Ms("hazardWaitMs"),
            })!,
            o.Int("chainHopRange"),
            Child(o, "skillConditions", s => new SkillConditionConfig(
                s.Int("finisherHpBelowBp"), s.Int("healHpBelowBp"), s.Int("buffEnemyRange"))
            {
                EscapeAdjacentEnemies = s.Int("escapeAdjacentEnemies"),
                EscapeHpBelowBp = s.Int("escapeHpBelowBp"),
                EngageMinHits = s.Int("engageMinHits"),
                RescueHpBelowBp = s.Int("rescueHpBelowBp"),
                AllyHpBelowBp = s.Int("allyHpBelowBp"),
                DamageWindowMs = s.Ms("damageWindowMs"),
            })!,
            o.Int("sleepWakeBonusBp"),
            o.Int("triggerMaxDepth"),
            Child(o, "progression", p => new ProgressionConfig(
                p.Int("maxClassLevel"), p.Int("jobLevelsPerClassLevel"), p.Int("activeCapPerClassLevel"),
                p.IntList("awakeLevels"), p.IntList("subclassTiers"))
            {
                SecretSlotLevels = p.IntList("secretSlotLevels"),
                SecretUnlockGap = p.Int("secretUnlockGap"),
                SecretCap = p.Int("secretCap"),
                Classes = p.StringList("classes").Select(n => new ClassId(n)).ToList(),
                SecretClasses = p.StringList("secretClasses").Select(n => new ClassId(n)).ToList(),
            })!)
        {
            ArmorConstant = o.Int("armorConstant"),
            EvasionCapBp = o.Int("evasionCapBp"),
            InterruptedCooldownBp = o.Int("interruptedCooldownBp"),
            AoeMinTargets = o.Int("aoeMinTargets"),
        };
        o.Finish();
        return result;
    }

    public static ClassBaseStats? ParseClassStats(
        JsonContext context, JsonElement root, IReadOnlyList<ClassId> listed)
    {
        var o = JsonObject.From(context, root, "", "");
        if (o == null)
        {
            return null;
        }

        var common = Child(o, "common", c => new CommonStats(
            c.Int("accuracyBp"), c.Int("critChanceBp"), c.Int("critDamageBp"), c.Int("statusPowerBp"),
            c.Int("statusResistBp"), c.Ms("attackIntervalMs"), c.Ms("moveMsPerHex")));

        var classes = new Dictionary<ClassId, ClassStats>();
        var all = o.Object("classes");
        if (all != null)
        {
            // Every class the progression lists has to be here; anything else is reported as unknown.
            foreach (var id in listed)
            {
                all.Id = id.Name;
                var stats = Child(all, id.Name, Class);
                if (stats != null)
                {
                    classes[id] = stats;
                }
            }

            all.Id = "";
            all.Finish();
        }

        o.Finish();
        return new ClassBaseStats(common!, new ReadOnlyDictionary<ClassId, ClassStats>(classes))
        {
            Order = listed,
        };
    }

    public static CapacityConfig? ParseCapacity(JsonContext context, JsonElement root)
    {
        var o = JsonObject.From(context, root, "", "");
        if (o == null)
        {
            return null;
        }

        var result = new CapacityConfig(
            o.Int("base"), o.Int("perCharacterLevelBp"), o.Int("discountCapBp"), o.Int("statDiscountFromUnlock"),
            o.Int("strDiscountBp"), o.Int("intPoolBp"));
        o.Finish();
        return result;
    }

    public static StatConfig? ParseStats(JsonContext context, JsonElement root)
    {
        var o = JsonObject.From(context, root, "", "");
        if (o == null)
        {
            return null;
        }

        var pointsPerLevel = o.Int("pointsPerLevel");
        var maxLevel = o.Int("maxCharacterLevel");
        var cap = o.Int("statCap");
        var bracket = o.Int("bracketSize");
        var costs = o.IntList("bracketCosts");
        var result = new StatConfig(
            pointsPerLevel, maxLevel, cap, bracket, costs,
            Child(o, "str", s => new StrEffect(s.Int("pAtkBp"), s.Int("hpBp")))!,
            Child(o, "agi", s => new AgiEffect(
                s.Int("attackSpeedBp"), s.Int("evasionBp"), s.Int("cooldownSpeedBp")))!,
            Child(o, "vit", s => new VitEffect(
                s.Int("hpBp"), s.Int("armorCenti"), s.Int("magicResistCenti"), s.Int("statusResistBp")))!,
            Child(o, "int", s => new IntEffect(s.Int("mAtkBp")))!,
            Child(o, "dex", s => new DexEffect(
                s.Int("accuracyBp"), s.Int("statusPowerBp"), s.Int("varianceMinBp")))!,
            Child(o, "luk", s => new LukEffect(
                s.Int("critChanceBp"), s.Int("critDamageBp"), s.Int("dropChanceBp")))!);
        o.Finish();

        // Every stat point up to the cap needs a price.
        if (bracket < 1 || (long)costs.Count * bracket < cap)
        {
            context.Error("stats", "bracketCosts", "does not price every point up to statCap");
        }

        return result;
    }

    private static IReadOnlyList<int> OptionalIntList(JsonObject o, string field) =>
        o.Has(field) ? o.IntList(field) : Array.Empty<int>();

    private static IReadOnlyDictionary<string, int> Numbers(JsonObject owner)
    {
        var values = new Dictionary<string, int>(StringComparer.Ordinal);
        if (owner.Has("params") && owner.Object("params") is { } all)
        {
            foreach (var name in all.FieldNames())
            {
                values[name] = all.Int(name);
            }
        }

        return new ReadOnlyDictionary<string, int>(values);
    }

    private static ClassStats Class(JsonObject o) =>
        new ClassStats(
            Child(o, "base", b => new BaseStatBlock(
                b.Int("maxHp"), b.Int("pAtk"), b.Int("mAtk"),
                b.Int("evasionBp"), b.Int("armor"), b.Int("magicResist"), b.Int("attackRange")))!,
            Child(o, "perLevel", p => new PerLevelStats(
                p.Int("maxHp"), p.Int("pAtk"), p.Int("mAtk")))!,
            o.Enum<AtkType>("basicAttackAtk"),
            o.Enum<Behavior>("defaultBehavior"));

    private static StagePreset Preset(JsonObject o)
    {
        o.UseOwnId();
        var placed = o.Has("startCol") || o.Has("startRow");
        return new StagePreset(
            o.String("id"), o.Int("count"), o.Int("hp"), o.Int("atk"),
            o.Objects("composition", c => c.Has("count")
                ? new CompositionEntry(c.String("enemy"), 0) { Count = c.Int("count") }
                : new CompositionEntry(c.String("enemy"), c.Int("weight"))),
            placed ? o.Int("startCol") : (int?)null,
            placed ? o.Int("startRow") : (int?)null);
    }

    private static T? Child<T>(JsonObject owner, string field, Func<JsonObject, T> parse) where T : class
    {
        var child = owner.Object(field);
        if (child == null)
        {
            return null;
        }

        var result = parse(child);
        child.Finish();
        return result;
    }
}
