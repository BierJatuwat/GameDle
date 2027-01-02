using System.Globalization;
using IdleRpg.Core;

namespace IdleRpg.Web;

/// <summary>Says in words what a skill's data does at one level. Every number comes from the data.</summary>
public static class SkillText
{
    /// <summary>What a passive for two weapons allows, with the names of the weapons.</summary>
    public static string OffHand(OffHandDef def, int level, IReadOnlyList<WeaponDef> weapons)
    {
        string Names(IReadOnlyList<string> ids) =>
            string.Join(" หรือ ", ids.Select(id => weapons.FirstOrDefault(x => x.Id == id)?.Name ?? id));
        var further = def.Mastery is { } m
            ? $" · สกิลเลเวล {m.SkillLevel} และคลาสเลเวล {m.ClassLevel}: ถือ{Names(m.Weapons)}ในมือรองได้ เมื่อมือหลักถือ{Names(m.Main)}"
                + (m.Capacity > 0 ? $" (ความจุ +{m.Capacity} ระหว่างถือคู่)" : string.Empty)
            : string.Empty;
        return $"ถือ{Names(def.Weapons)}ในมือรองได้ เมื่อมือหลักถือ{Names(def.Main)}"
            + $" · มือรองตีตามทุกครั้ง แรง {def.ScaleBp.At(level) / 100}% (ใช้หลายตัวคิดค่าที่สูงกว่า)" + further;
    }

    public static string Describe(SkillDef skill, int level)
    {
        var parts = new List<string>();
        if (skill.Targeting is { } targeting)
        {
            parts.Add(Target(targeting));
            if (skill.ExtraTargets is { } extra)
            {
                parts.Add($"ทุกขั้น upcast เพิ่ม {extra.PerRank} เป้า (ใกล้เป้าหลักสุดในระยะ {extra.Radius})");
            }
        }

        if (skill.Kind == SkillKind.Active)
        {
            var use = new List<string> { $"cooldown {Seconds(skill.CooldownAt(level))}" };
            if (skill.CastTimeMs > 0)
            {
                use.Add($"ร่าย {Seconds(skill.CastTimeMs)}");
            }

            parts.Add(string.Join(", ", use));
        }

        if (skill.Mobility is { } mobility)
        {
            parts.Add(Mobility(mobility));
        }

        if (skill.CapacityBonus is { } pool)
        {
            parts.Add($"ความจุรวม +{pool.At(level)}");
        }

        parts.AddRange(skill.Effects.Select(e => Effect(e, level)));
        parts.AddRange(skill.SelfEffects.Select(e => "ตัวเอง: " + Effect(e, level)));
        parts.AddRange(skill.Traits.Select(Trait));
        return string.Join(" · ", parts);
    }

    private static string Mobility(MobilityDef m)
    {
        var how = m.Mode switch
        {
            MobilityMode.SafeCell => (m.Style == MobilityStyle.Roll ? "กลิ้ง" : "วาร์ป") + "ไปช่องที่ปลอดภัย",
            MobilityMode.DashLine => "พุ่งเป็นเส้นตรงผ่านศัตรู",
            MobilityMode.LeapToCluster => "กระโดดไปจุดที่ศัตรูรอบมากสุด",
            MobilityMode.ShootThenRetreat => $"ยิงแล้วถอยได้ถึง {m.Retreat} ช่อง",
            MobilityMode.RetreatThenShoot => $"ถอยได้ถึง {m.Retreat} ช่องแล้วยิง",
            _ => "ดึงเพื่อนมาข้างตัว ถ้าไม่มีใครใช้กับตัวเอง",
        };
        var when = m.Purpose switch
        {
            MobilityPurpose.Escape => "ใช้หนี",
            MobilityPurpose.Engage => "ใช้เข้าหา",
            _ => "ใช้ช่วยเพื่อน",
        };
        return $"{when}: {how}" + (m.Carry > 0 ? $" พาเพื่อนที่ติดตัวไป {m.Carry} คน" : "");
    }

    private static string Percent(long bp) => (bp / 100m).ToString("0.##", CultureInfo.InvariantCulture) + "%";

    private static string Signed(long bp) => (bp >= 0 ? "+" : "") + Percent(bp);

    private static string Seconds(int ms) => (ms / 1000m).ToString("0.##", CultureInfo.InvariantCulture) + " วิ";

    private static string Atk(AtkType? atk) => atk switch
    {
        AtkType.P => "P.atk",
        AtkType.M => "M.atk",
        AtkType.Max => "atk ที่สูงกว่า",
        _ => "HP สูงสุด",
    };

    private static string Target(TargetingDef t)
    {
        var who = t.Affects switch
        {
            Affects.Enemies => "ศัตรู",
            Affects.Allies => "พวกเดียวกัน",
            Affects.Self => "ตัวเอง",
            Affects.Summons => "ตัวอัญเชิญ",
            _ => "เจ้าของ",
        };
        var shape = t.Shape.Type switch
        {
            ShapeType.Circle => $" วง {t.Shape.Radius}",
            ShapeType.Cone => $" กรวยลึก {t.Shape.Depth}",
            ShapeType.Line => $" เส้นยาว {t.Shape.Length}",
            ShapeType.Wall => $" กำแพงกว้าง {t.Shape.Width}",
            ShapeType.Chain => $" ต่อเนื่อง {t.Shape.Count} เป้า",
            _ => "",
        };
        // An area centred on the caster has no range worth saying.
        return t.Affects == Affects.Self || t.Range == 0 ? who + shape : $"{who}{shape} ระยะ {t.Range}";
    }

    internal static string Effect(EffectDef effect, int level) => effect switch
    {
        DamageEffect d => $"ดาเมจ {Percent(d.Value.At(level))} ของ {Atk(d.Atk)}"
            + (d.Hits + d.HitsPerLevel * (level - 1) > 1 ? $" × {d.Hits + d.HitsPerLevel * (level - 1)} ครั้ง" : "")
            + (d.NeverMiss ? " ไม่พลาด" : "")
            + (d.BonusVs is { } bonus ? $" (+{Percent(bonus.BonusBp)} ต่อ {bonus.Tag})" : ""),
        HealEffect h => $"ฮีล {Percent(h.Value.At(level))} ของ {Atk(h.Atk)}",
        ShieldEffect s => $"โล่ {Percent(s.Value.At(level))} ของ {Atk(s.Atk)} นาน {Seconds(s.DurationMs)}",
        OverTimeEffect o => $"{(o.Kind == OverTimeKind.Heal ? "ฮีล" : "ดาเมจ")}ต่อเนื่องรวม {Percent(o.Total.At(level))}"
            + $" ของ {Atk(o.Atk)} ใน {Seconds(o.DurationMs)}" + (o.Status is { } st ? $" ({Status(st)})" : ""),
        StatusEffect s => $"{Status(s.Status)} {Seconds(s.DurationMs)} โอกาส {Percent(Math.Min(10000, s.ChanceBp.At(level)))}"
            + (s.ValueBp > 0 ? $" แรง {Percent(s.ValueBp + s.ValuePerLevelBp * (level - 1))}" : ""),
        NextHitEffect n => $"ฮิตถัดไป {Percent(n.DamageBp.At(level))}" + (n.Crit ? " ติดคริแน่นอน" : ""),
        ModifierEffect m => Modifier(m, level),
        DisplaceEffect d => d.Mode switch
        {
            DisplaceMode.Push => $"ผลัก {d.Distance} ช่อง",
            DisplaceMode.Pull => $"ดึง {d.Distance} ช่อง",
            DisplaceMode.JumpBehind => "กระโดดไปหลังเป้า",
            DisplaceMode.EmergeBehind => $"โผล่หลังเป้าห่าง {d.MinDistance}–{d.Distance} ช่อง",
            _ => "กระโดดไปหาเป้าไกลสุด",
        },
        AreaEffect a => $"พื้นที่ค้าง {Seconds(a.DurationMs)} ทุก {Seconds(a.IntervalMs)}: "
            + string.Join(", ", a.Effects.Select(e => Effect(e, level))),
        SummonEffect s => $"อัญเชิญ {s.UnitId} {s.Count} ตัว นาน {Seconds(s.DurationMs)}"
            + (s.Total.At(level) > 0 ? $" ดาเมจรวม {Percent(s.Total.At(level))}" : "")
            + (s.HpShareBp > 0 ? $" HP {Percent(s.HpShareBp)}" : ""),
        TriggerEffect t => (t.On switch { "attacked" => "เมื่อถูกโจมตี", "hit" => "เมื่อตีโดน", "meleeEvade" => "เมื่อศัตรูประชิดตีพลาด", _ => t.On })
            + (t.DurationMs is { } ms ? $" (นาน {Seconds(ms)})" : "") + ": "
            + string.Join(", ", t.Effects.Select(e => Effect(e, level))),
        CustomEffect c => Custom(c, level),
        _ => effect.GetType().Name,
    };

    private static string Status(StatusId status) => status switch
    {
        StatusId.Stun => "มึน", StatusId.Knockdown => "ล้ม", StatusId.Hold => "ตรึง", StatusId.Sleep => "หลับ",
        StatusId.Daze => "เหม่อ", StatusId.Dance => "เต้น", StatusId.Blind => "บอด", StatusId.Slow => "ช้า",
        StatusId.Taunt => "ยั่ว", StatusId.Stealth => "ซ่อน", StatusId.Poison => "พิษ", StatusId.Bleed => "เลือด",
        StatusId.Burn => "ไหม้", StatusId.Phantasm => "หลอน", StatusId.Curse => "สาป",
        StatusId.DeathMark => "หมายหัว", StatusId.Root => "ตรึง", _ => "เปิดช่อง",
    };

    private static string Modifier(ModifierEffect m, int level)
    {
        var value = m.Value.At(level);
        var name = m.Stat switch
        {
            "armorBp" => "เกราะ", "magicResistBp" => "ต้านเวท", "pAtkBp" => "P.atk", "mAtkBp" => "M.atk",
            "damageTakenBp" => "ดาเมจที่รับ", "maxHpBp" => "HP สูงสุด",
            "elementDamageBp" => "ดาเมจธาตุที่เลือก", "attackSpeedBp" => "ความเร็วตี", "skillSpeedBp" => "ความเร็วสกิล",
            "critChanceBp" => "โอกาสคริ", "critDamageBp" => "ดาเมจคริ",
            "statusResistBp" => "ต้านสถานะ", "freeAttackBp" => "โอกาสตีฟรี", "reflectBp" => "สะท้อนดาเมจ",
            "undyingBp" => "ไม่ตาย", "momentumFullAt" => "ค่าเต็มของ Momentum", "healTakenBp" => "การฮีลที่ได้รับ",
            "damageDealtBp" => "ดาเมจที่ทำ", "sneakBonusBp" => "โบนัส Sneak Attack", "evasionBp" => "หลบ",
            "firstHitTakenBp" => "ดาเมจจากฮิตแรก", "areaTakenBp" => "ดาเมจพื้นที่ที่รับ",
            "hitFloorBp" => "โอกาสตีโดนขั้นต่ำ", "cloneBp" => "เงาตีซ้ำ", "sureStrikeBp" => "ตีโดนและคริแน่นอน",
            "accuracyBp" => "ความแม่น", "metamagicAllBp" => "Metamagic ทุกอย่างพร้อมกัน (Quickened ยังต้องรอคูลดาวน์ของตัวเอง)", "healPowerBp" => "พลังฮีล",
            "overhealCapBp" => "ฮีลล้นเป็นโล่สูงสุด", "deathWardBp" => "กันตายหนึ่งครั้ง", "hitTakenBp" => "โอกาสโดนตี",
            "critTakenBp" => "โอกาสโดนคริ", "inspireBonusBp" => "ดาเมจของ Inspiration",
            "crossAtkBp" => "นับ atk ข้ามชนิด", "encoreBp" => "โอกาสไม่ติด cooldown", "allSongsBp" => "ร้องทุกเพลง",
            "echoBp" => "ทำซ้ำสกิลก่อนหน้า", _ => m.Stat,
        };
        var amount = m.Stat == "momentumFullAt" ? value.ToString(CultureInfo.InvariantCulture) : Signed(value);
        var who = m.Target == Affects.Self ? "" : m.Target == Affects.Enemies ? "ศัตรู: " : "พวกเดียวกัน: ";
        return $"{who}{name} {amount}" + (m.DurationMs is { } ms ? $" นาน {Seconds(ms)}" : "");
    }

    private static string Custom(CustomEffect c, int level)
    {
        int P(string name) => c.Params.TryGetValue(name, out var text)
            ? int.Parse(text, CultureInfo.InvariantCulture)
            : 0;
        long Scaled(string basis, string per) => P(basis) + (long)P(per) * (level - 1);
        return c.Handler switch
        {
            "intercept" => $"กระโดดขวางศัตรูที่เข้าหาเพื่อนในรัศมี {P("radius")} ทุก {Seconds(P("cooldownMs"))}",
            "lowHpRegen" => $"HP ต่ำกว่า {Percent(P("hpBelowBp"))} ฟื้น {Percent(Scaled("base", "perLevel"))} ของ HP สูงสุดเป็นระยะ",
            "randomHits" => $"ปา {P("hits")} ครั้งใส่ศัตรูสุ่ม ครั้งละ {Percent(Scaled("base", "perLevel"))}",
            "rupture" => $"ระเบิดพิษทั้งหมด ชั้นละ {Percent(Scaled("base", "perLevel"))}",
            "plague" => $"ตายติดพิษแล้วลามในรัศมี {P("radius")} แรง {Percent(Scaled("base", "perLevel"))}",
            "timeStop" => $"หยุดเวลา {Seconds(P("durationMs"))} (บอส {Seconds(P("bossDurationMs"))})",
            "guide" => $"เป้าถูกชี้นำ: ฮิตถัดไป {P("hits")} ครั้งแรงขึ้น {Percent(P("bp"))}",
            "revivify" => $"ชุบคนตายกลับมาด้วย HP {Percent(Scaled("hpBp", "perLevelBp"))} ครั้งเดียวต่อไฟต์",
            "cutMaxHp" => $"ลด HP สูงสุดของเป้า {Percent(P("bp"))}",
            "massHeal" => "ฮีลเต็มหลอดให้พวกเดียวกัน",
            "resetCooldowns" => "รีเซ็ต cooldown",
            "shieldPerHit" => $"ได้โล่ {Percent(P("bp"))} ต่อเป้าที่โดน นาน {Seconds(P("durationMs"))}",
            "hpShieldPerHit" => $"ได้โล่ {Percent(P("bp"))} ของ HP ต่อเป้าที่โดน นาน {Seconds(P("durationMs"))}",
            "grandFinale" => $"ใช้ชาร์จทั้งหมด ดาเมจ {Percent(Scaled("base", "perLevel"))} +{Percent(P("perCharge"))} ต่อชาร์จ",
            "randomStatus" => "ติดสถานะสุ่ม: ช้า บอด หรือมึน",
            "powerStun" => $"มึน {Seconds(P("durationMs"))} แน่นอนถ้า HP ต่ำกว่า {Percent(P("thresholdBp"))} ไม่งั้นโอกาส {Percent(P("chanceBp"))}",
            "wordKill" => $"ฆ่าถ้า HP ต่ำกว่า {Percent(P("thresholdBp"))} บอสรับ {Percent(Scaled("bossBp", "bossPerLevelBp"))}",
            "guardOwner" => "กระโดดไปขวางศัตรูที่ติดเจ้าของ",
            "takeHit" => $"รับดาเมจแทนเจ้าของ {Percent(P("shareBp"))} นาน {Seconds(P("durationMs"))}",
            "cutCooldowns" => $"cooldown ที่เหลือของทุกสกิลของเจ้าของลด {Seconds(P("ms"))}",
            "cleanseStatus" => $"ล้างสถานะ {P("count")} อย่าง",
            "stackingStrike" => $"กัดเป้าเดียว {Percent(P("bp"))} แรงขึ้น {Percent(P("stepBp"))} ต่อครั้งที่กัดเป้าเดิมติดกัน สูงสุด {P("maxStacks")} ชั้น",
            "rend" => $"เป้าโดนดาเมจจากเจ้าของแรงขึ้น {Percent(P("bp"))} นาน {Seconds(P("durationMs"))}",
            "hunt" => $"กระโจนใส่ศัตรู HP ต่ำสุดใน {P("range")} ช่อง ดาเมจ {Percent(P("bp"))} ถ้าฆ่าได้ cooldown เหลือไม่เกิน {Seconds(P("killCooldownMs"))}",
            _ => c.Handler,
        };
    }

    internal static string Trait(SkillTrait t) => t.Name switch
    {
        "resetCooldownOnCrit" => "ติดคริแล้วรีเซ็ต cooldown",
        "gaugePerTarget" => "นับ gauge ต่อเป้า",
        "interruptsBig" => "ขัดการร่ายท่าใหญ่",
        "cleanse" => $"ล้างสถานะ {t.Value}",
        "splashHealBp" => $"ฮีลคนข้างๆ {Percent(t.Value)}",
        "piercesShields" => "ทะลุโล่",
        "spreadHits" => "กระจายฮิตหลายเป้า",
        "spellCount" => $"นับเป็นเวท {t.Value} ครั้ง",
        "sleepWakeBonusBp" => $"ปลุกด้วยดาเมจ +{Percent(t.Value)}",
        "sleepDrainBp" => $"คนหลับเสีย HP {Percent(t.Value)}",
        "nextSpellOnShieldBreakBp" => $"โล่แตกแล้วเวทดาเมจครั้งถัดไปภายใน {Seconds(t.DurationMs)} แรงขึ้น {Percent(t.Value)}",
        "explodeOnShieldBreak" => $"โล่แตกแล้วระเบิด {Percent(t.Value)} รัศมี {t.Radius}",
        "explodeOnBurningDeath" => $"ตายขณะไหม้แล้วระเบิด {Percent(t.Value)} รัศมี {t.Radius}",
        "doubleBelowHp" => $"เป้า HP ต่ำกว่า {Percent(t.Value)} ดาเมจสองเท่า",
        "resetAndDashOnKill" => "ฆ่าได้แล้วรีเซ็ตและพุ่งต่อ",
        "cooldownCutOnSneak" => $"ได้ Sneak Attack แล้ว cooldown ลด {Seconds(t.Value)}",
        "armorPierceBp" => $"ทะลุเกราะ {Percent(t.Value)}",
        "strikeNextOnKill" => "ฆ่าได้แล้วแทงเป้าถัดไป",
        "overTimeCanCrit" => "ดาเมจต่อเนื่องติดคริได้",
        "poisonMaxStacks" => $"พิษซ้อนได้ {t.Value} ชั้น",
        "poisonPersists" => "พิษไม่หมดเวลา",
        "poisonAroundSelf" => $"ปล่อยพิษ {t.Value} ชั้นรอบตัว รัศมี {t.Radius}",
        "startHidden" => "เริ่มไฟต์แบบซ่อนตัว",
        "critBeforeMs" => $"ใน {Seconds(t.Value)} แรกติดคริแน่นอน",
        "stealthOnKillMs" => $"ฆ่าได้แล้วซ่อน {Seconds(t.Value)}",
        "targetsFarthest" => "เลือกเป้าไกลสุด",
        "raiseOnKillMs" => $"ฆ่าได้แล้วชุบเป็นพวก {Seconds(t.Value)}",
        "centers" => $"ตก {t.Value} จุด",
        "driftsForward" => "พื้นที่ลอยไปข้างหน้า",
        "strikesOnEntry" => "โดนทันทีเมื่อเดินเข้า",
        "guideHits" => $"ชี้นำ {t.Value} ฮิต",
        "guideRadiantBp" => $"ดาเมจ radiant ต่อเป้าที่ชี้นำ +{Percent(t.Value)}",
        "lifestealBp" => $"ดูด HP {Percent(t.Value)}",
        "hpForDamageBp" => $"เสีย HP {Percent(t.CostBp)} ของสูงสุด แลกดาเมจ +{Percent(t.Value)} (HP ต่ำกว่า {Percent(t.FloorBp)} ไม่เสียและไม่แรงขึ้น)",
        "cleanseTarget" => $"ล้างสถานะเป้า {t.Value}",
        "overhealScaleBp" => $"ฮีลล้นนับ {Percent(t.Value)}",
        "smiteAfterHealBp" => $"หลังฮีลตีแรงขึ้น {Percent(t.Value)}",
        "castAtStart" => "ใช้ทันทีตอนเริ่มไฟต์",
        "followsCaster" => "พื้นที่ตามตัว",
        "pullInstead" => "เปลี่ยนเป็นดึงเข้า",
        "freeCastOnCharge" => "ได้ชาร์จแล้วใช้ฟรี",
        "freeCastOnEvade" => "หลบได้แล้วใช้ฟรี",
        "glowNote" => "ตีเป้าที่เรืองแสงได้โน้ต",
        "shieldToHeal" => "โล่ที่เหลือกลายเป็นฮีล",
        "castBeforeBigHit" => "ใช้ดักก่อนโดนท่าใหญ่",
        "carryAllies" => $"พาเพื่อนได้ {t.Value} คน",
        "resetOnNextHitKill" => "โจมตีครั้งถัดไปฆ่าได้ ใช้ซ้ำได้ทันที",
        "cooldownOnKillBp" => $"ฆ่าได้ cooldown เหลือ {Percent(t.Value)}",
        "cooldownLeftOnDodgeBp" => $"หลบท่าใหญ่สำเร็จ cooldown ที่เหลือเป็น {Percent(t.Value)}",
        "pushAtOrigin" => $"ผลักศัตรูรอบจุดเดิม {t.Value} ช่อง",
        "selfShareBp" => $"ตัวเองได้โล่ {Percent(t.Value)} ของที่ให้เพื่อน",
        "gainCharge" => $"ได้ Inspiration {t.Value} ประจุ",
        "dazeAtOrigin" => $"ศัตรูรอบจุดเดิมมึนงง {Seconds(t.Value)}",
        "nextSpellBp" => $"เวทถัดไปแรงขึ้น {Percent(t.Value)}",
        "firstHitBonusBp" => $"ตัวแรกที่โดนแรงขึ้น {Percent(t.Value)}",
        "cooldownCutOnHits" => $"โดน {t.Count} ตัวขึ้นไป cooldown ลด {Seconds(t.Value)}",
        "bonusVsStatusedBp" => $"ศัตรูที่ติดสถานะโดนแรงขึ้น {Percent(t.Value)}",
        "cooldownCutOnCritMs" => $"ติดคริแล้วลด cooldown {Seconds(t.Value)}",
        "resetCooldownOnKill" => "ฆ่าได้แล้วใช้ซ้ำได้ทันที",
        _ => t.Name,
    };

    /// <summary>What changes for a build that holds this weapon.</summary>
    /// <summary>What a weapon's trait does for one skill that attacks with it; null when it does nothing for it.</summary>
    public static string? WeaponEffect(SkillDef skill, WeaponTrait trait)
    {
        if (!skill.AttacksWith(trait.Weapon) || skill.Targeting is not { } targeting)
        {
            return null;
        }

        var shape = targeting.Shape.Type;
        var percent = trait.Bp / 100;
        return trait.Kind switch
        {
            WeaponTraitKind.ArmorBreak => $"เจาะเกราะ {percent}% (ใช้ค่าที่มากกว่า ไม่บวกกับของสกิล)",
            WeaponTraitKind.FollowUp => $"ใช้แล้วตีปกติครั้งถัดไปเร็วขึ้น {percent}%",
            WeaponTraitKind.BackStrike => $"ตีจากด้านหลังเป้า ดาเมจคริ +{percent}%",
            WeaponTraitKind.Sweep => shape switch
            {
                ShapeType.Single => $"โดนตัวข้างเป้าด้วย {percent}%",
                ShapeType.Circle or ShapeType.Cone or ShapeType.Line =>
                    $"พื้นที่กว้างขึ้น 1 ช่อง ช่องที่เพิ่มแรง {percent}%",
                _ => null,
            },
            _ => shape switch
            {
                ShapeType.Single => $"โดนช่องหลังเป้าด้วย {percent}%",
                ShapeType.Cone or ShapeType.Line => $"ไกลขึ้น 1 ช่อง ช่องที่เพิ่มแรง {percent}%",
                ShapeType.Circle when targeting.Range > 0 => "วางได้ไกลขึ้น 1 ช่อง",
                _ => null,
            },
        };
    }

    public static string Weapon(WeaponDef weapon)
    {
        var penalty = weapon.CrowdedPenaltyBp / 100;
        // STR giving P.atk is the usual case and needs no saying.
        return $"ระยะตี {weapon.AttackRange}"
            + (weapon.PAtkStat == StatId.Str ? "" : $" · {weapon.PAtkStat.ToString().ToUpperInvariant()} ให้ P.atk แทน STR")
            + (penalty > 0 ? $" · มีศัตรูติดตัว ตีตรงแบบ P แรงลง {penalty}%" : string.Empty);
    }

    /// <summary>What one point of a stat gives, from the numbers in the data.</summary>
    public static string Stat(StatConfig rules, CapacityConfig capacity, StatId stat)
    {
        static string Pct(int bp) => (bp / 100m).ToString("0.##", CultureInfo.InvariantCulture) + "%";
        static string Flat(int centi) => (centi / 100m).ToString("0.##", CultureInfo.InvariantCulture);
        return "ต่อ 1 จุด: " + stat switch
        {
            StatId.Str => $"P.atk +{Pct(rules.Str.PAtkBp)}, HP +{Pct(rules.Str.HpBp)}",
            StatId.Agi => $"ความเร็วตี +{Pct(rules.Agi.AttackSpeedBp)}, หลบ +{Pct(rules.Agi.EvasionBp)}, "
                + $"ความเร็ว cooldown +{Pct(rules.Agi.CooldownSpeedBp)}",
            StatId.Vit => $"HP +{Pct(rules.Vit.HpBp)}, armor +{Flat(rules.Vit.ArmorCenti)}, "
                + $"magicResist +{Flat(rules.Vit.MagicResistCenti)}, ต้านสถานะ +{Pct(rules.Vit.StatusResistBp)}",
            StatId.Int => $"M.atk +{Pct(rules.Int.MAtkBp)}, ความจุรวม +{Flat(capacity.IntPoolBp / 100)} "
                + "(รวมทุกจุดก่อนแล้วปัดลง)",
            StatId.Dex => $"โดน +{Pct(rules.Dex.AccuracyBp)}, ติดสถานะ +{Pct(rules.Dex.StatusPowerBp)}, "
                + $"ดาเมจต่ำสุด +{Pct(rules.Dex.VarianceMinBp)}",
            _ => $"โอกาสคริ +{Pct(rules.Luk.CritChanceBp)}, ดาเมจคริ +{Pct(rules.Luk.CritDamageBp)}, "
                + $"โอกาสดรอป +{Pct(rules.Luk.DropChanceBp)} (ยังไม่มีระบบดรอป)",
        };
    }
}
