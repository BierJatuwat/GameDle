using System.Globalization;
using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Web;

/// <summary>
/// Says in words what any item effect does. Base values, rows, powers and set bonuses all come through
/// here, so a new item needs no text of its own.
/// </summary>
public sealed class ItemText
{
    private readonly GameData _data;

    public ItemText(GameData data) => _data = data;

    /// <summary>onWeapon says the effect is a weapon's, whose swings are the only ones it answers.</summary>
    public string Describe(ItemEffect effect, bool onWeapon = false) =>
        (effect is ItemTrigger t ? Trigger(t, onWeapon) : What(effect)) + When(effect.While);

    /// <summary>A row before it is rolled: what it gives at its lowest and at its highest.</summary>
    public string Range(ItemRowDef row, bool onWeapon = false)
    {
        var low = Describe(row.Effect with { Value = ItemValues.RowValue(_data.Items.Rolls, row, 0) }, onWeapon);
        var high = Describe(
            row.Effect with { Value = ItemValues.RowValue(_data.Items.Rolls, row, ItemInstance.Positions - 1) }, onWeapon);
        return low == high ? low : $"{low} ถึง {high}";
    }

    private string What(ItemEffect effect) => effect switch
    {
        StatBonus s => $"{s.Stat.ToString().ToUpperInvariant()} {Signed(s.Value)}",
        FlatBonus f => $"{Name(f.Stat)} {Amount(f.Stat, f.Value)}",
        ModifierBonus m => $"{Name(m.Stat)} {(m.Value >= 0 ? "+" : "")}{Percent(m.Value)}{Only(m.Filter)}",
        CapacityGrant c => $"ความจุ {Signed(c.Value)}",
        SkillLevelBonus l => $"{Picked(l.Skills)}{(l.Skills.SkillId is null ? "ที่เรียนแล้ว" : "")} {Signed(l.Value)} เลเวล",
        SkillGrant g => $"ใช้สกิล {g.Skill.Name} ได้: {SkillText.Describe(g.Skill, 1)}",
        ItemTrigger t => Trigger(t, false),
        SkillPatchBonus p => $"{Picked(p.Skills)}: {Patch(p.Patch)}",
        StatConvert c => $"{Name(c.Attack)} คิดจาก {c.From.ToString().ToUpperInvariant()} แทนค่าเดิม",
        RuleGrant r => Rule(r),
        _ => effect.Type,
    };

    private string Trigger(ItemTrigger item, bool onWeapon)
    {
        var t = item.Trigger;
        var basic = t.On == "hit" && t.Filter is { } f && f.All.Count == 1 && f.All[0] == "source:basic"
            && f.Any.Count == 0 && f.None.Count == 0;
        var head = new List<string>
        {
            basic
                ? "เมื่อตีปกติโดน" + (onWeapon ? "ด้วยอาวุธนี้" : "")
                : $"เมื่อ{_data.Combat.Events.Events.FirstOrDefault(e => e.Id == t.On)?.Name ?? t.On}{Only(t.Filter)}",
        };
        if (t.Every > 1)
        {
            head.Add($"ครั้งที่ {t.Every}");
        }

        if (item.Value > 0)
        {
            head.Add($"โอกาส {Percent(item.Value)}");
        }

        if (t.InternalCooldownMs > 0)
        {
            head.Add($"เว้น {Seconds(t.InternalCooldownMs)}");
        }

        return $"{string.Join(" ", head)}: {string.Join(", ", t.Effects.Select(Done))}";
    }

    private string Done(EffectDef effect) => effect switch
    {
        CastSkillEffect c => $"ปล่อย {c.Skill.Name} Lv {c.Level}",
        NextActionEffect n => "ครั้งถัดไป" + Only(n.Filter)
            + (n.DamageScaleBp != Bp.One && n.DamageScaleBp > 0 ? $" แรง {Percent(n.DamageScaleBp)}" : "")
            + (n.Copies > 1 ? $" ออก {n.Copies} ครั้ง" : "")
            + (n.NoCooldown ? " ไม่ติด cooldown" : ""),
        _ => SkillText.Effect(effect, 1),
    };

    private static string Patch(AwakePatch patch)
    {
        var parts = new List<string>();
        if (patch.Copies is { } copies)
        {
            parts.Add($"ออก {copies.Count} ลูก ลูกละ {Percent(copies.DamageScaleBp)}"
                + (copies.RepeatTargets ? "" : " ตัวละลูกเดียว"));
        }

        if (patch.DamageScaleBp is { } damage)
        {
            parts.Add($"ดาเมจ {Percent(damage)} ของเดิม");
        }

        if (patch.HealScaleBp is { } heal)
        {
            parts.Add($"ฮีล {Percent(heal)} ของเดิม");
        }

        if (patch.ShieldScaleBp is { } shield)
        {
            parts.Add($"โล่ {Percent(shield)} ของเดิม");
        }

        if (patch.CooldownScaleBp is { } cooldown)
        {
            parts.Add($"cooldown {Percent(cooldown)} ของเดิม");
        }

        if (patch.Hits is { } hits)
        {
            parts.Add($"ตี {hits} ครั้ง");
        }

        parts.AddRange(patch.Effects.Select(e => "เพิ่ม " + SkillText.Effect(e, 1)));
        parts.AddRange(patch.SelfEffects.Select(e => "ตัวเองได้ " + SkillText.Effect(e, 1)));
        parts.AddRange(patch.Traits.Select(SkillText.Trait));
        return parts.Count == 0 ? "เปลี่ยนรูปแบบ" : string.Join(", ", parts);
    }

    private static string Rule(RuleGrant rule) => rule.Rule switch
    {
        ItemRules.BurnStacks => $"ไหม้ซ้อนได้ {rule.Params.GetValueOrDefault("stacks")} ชั้น",
        ItemRules.DetonateBurn => "สกิลไฟที่โดนตัวที่ไหม้อยู่ ระเบิดดาเมจไหม้ที่เหลือทันที",
        _ => $"กติกา {rule.Rule} {string.Join(" ", rule.Params.Select(p => $"{p.Key}={p.Value}"))}".TrimEnd(),
    };

    private string Picked(SkillSelector selector) =>
        selector.SkillId is { } id
            ? _data.Skills.Concat(_data.ItemSkills).FirstOrDefault(s => s.Id == id)?.Name ?? id
            : $"สกิล{Tags(selector.Tags!)}ทั้งหมด";

    private string Only(TagFilterDef? filter) => filter is null ? "" : $" (เฉพาะ{Tags(filter)})";

    public string TagName(string written)
    {
        var registry = _data.Combat.Tags;
        return registry.Resolve(written) is var at && at >= 0 ? registry.Tags[at].Name : written;
    }

    private string Tags(TagFilterDef filter)
    {
        string Named(string written) => TagName(written);
        var parts = new List<string>();
        if (filter.All.Count > 0)
        {
            parts.Add(string.Join(" และ ", filter.All.Select(Named)));
        }

        if (filter.Any.Count > 0)
        {
            parts.Add(string.Join(" หรือ ", filter.Any.Select(Named)));
        }

        if (filter.None.Count > 0)
        {
            parts.Add("ไม่ใช่" + string.Join(" หรือ ", filter.None.Select(Named)));
        }

        return string.Join(" ", parts);
    }

    private static string When(SkillConditions? when)
    {
        if (when is null)
        {
            return "";
        }

        var parts = new List<string>();
        if (when.SelfHpBelowBp is { } hp)
        {
            parts.Add($"HP ต่ำกว่า {Percent(hp)}");
        }

        if (when.AdjacentEnemiesAtLeast is { } near)
        {
            parts.Add($"มีศัตรูติดตัว {near} ตัวขึ้นไป");
        }

        if (when.InDangerArea)
        {
            parts.Add("ยืนในพื้นที่อันตราย");
        }

        return parts.Count == 0 ? "" : $" (ตอน{string.Join(" และ ", parts)})";
    }

    private static string Name(string stat) => stat switch
    {
        "maxHp" => "HP", "pAtk" => "P.atk", "mAtk" => "M.atk", "armor" => "เกราะ", "magicResist" => "ต้านเวท",
        "attackRange" => "ระยะตี", "attackIntervalMs" => "เวลาต่อการตี", "moveMsPerHex" => "เวลาเดินต่อช่อง",
        "accuracyBp" => "ความแม่น", "evasionBp" => "หลบ", "critChanceBp" => "โอกาสคริ",
        "critDamageBp" => "ดาเมจคริ", "statusPowerBp" => "ติดสถานะ", "statusResistBp" => "ต้านสถานะ",
        "healPowerBp" => "พลังฮีล", "cooldownSpeedBp" => "ความเร็ว cooldown",
        "damageDealtBp" => "ดาเมจที่ทำ", "damageTakenBp" => "ดาเมจที่รับ", "pAtkBp" => "P.atk", "mAtkBp" => "M.atk",
        "armorBp" => "เกราะ", "magicResistBp" => "ต้านเวท", "maxHpBp" => "HP สูงสุด",
        "attackSpeedBp" => "ความเร็วตี", "reflectBp" => "สะท้อนดาเมจ", "shieldTakenBp" => "โล่ที่ได้รับ",
        "statusDurationBp" => "เวลาของสถานะที่ทำให้ติด", "healTakenBp" => "การฮีลที่ได้รับ",
        "buffDurationBp" => "เวลาของบัฟที่ใช้",
        _ => stat,
    };

    private static string Amount(string stat, int value) =>
        stat.EndsWith("Bp", StringComparison.Ordinal) ? (value >= 0 ? "+" : "") + Percent(value)
        : stat.EndsWith("Ms", StringComparison.Ordinal) || stat.EndsWith("MsPerHex", StringComparison.Ordinal)
            ? Signed(value) + " ms"
            : Signed(value);

    private static string Signed(int value) => (value >= 0 ? "+" : "") + value.ToString(CultureInfo.InvariantCulture);

    private static string Percent(long bp) => (bp / 100m).ToString("0.##", CultureInfo.InvariantCulture) + "%";

    private static string Seconds(int ms) => (ms / 1000m).ToString("0.##", CultureInfo.InvariantCulture) + " วิ";
}
