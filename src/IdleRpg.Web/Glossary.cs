using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using IdleRpg.Core;
using IdleRpg.Data;
using IdleRpg.Sim;

namespace IdleRpg.Web;

/// <summary>One word of the game, explained. Numbers are already the game's own.</summary>
public sealed record Term(
    string Id, string Name, IReadOnlyList<string> Aliases, string Category, string Summary, string Detail,
    IReadOnlyList<string> Covers);

public sealed record GlossaryPage(IReadOnlyList<CategoryName> Categories, IReadOnlyList<Term> Terms);

public sealed record CategoryName(string Id, string Name);

/// <summary>
/// The words of data/definitions/glossary. A text writes no number of its own: it names a value of the game,
/// as "{guardian.value|pct}", and the value is read from what the fight uses.
/// </summary>
public static partial class Glossary
{
    public const string Key = "definitions/glossary/glossary.json";

    private static readonly CategoryName[] Categories =
    {
        new("mechanic", "กลไกของคลาส"), new("subclass", "สายย่อย"), new("status", "สถานะ"),
        new("stat", "ค่าตัวละคร"), new("general", "คำทั่วไป"), new("report", "หน้ารายงาน balance"),
    };

    private static readonly string[] Roman = { "I", "II", "III", "IV", "V" };

    [GeneratedRegex(@"\{([A-Za-z0-9_.]+)(?:\|(pct|sec|centi))?\}")]
    private static partial Regex Place();

    public static GlossaryPage Of(GameData data, IContentSource content)
    {
        var values = Values(data);
        string Fill(string text) => Place().Replace(text, m =>
            values.TryGetValue(m.Groups[1].Value, out var numbers)
                ? Write(numbers, m.Groups[2].Value)
                // Left as written, so that a page never shows a made-up number; a test refuses it.
                : m.Value);

        var terms = new List<Term>();
        if (content.Has(Key))
        {
            using var file = JsonDocument.Parse(content.Read(Key).Text);
            foreach (var term in file.RootElement.GetProperty("terms").EnumerateArray())
            {
                string Text(string name) => term.GetProperty(name).GetString() ?? "";
                IReadOnlyList<string> List(string name) => term.TryGetProperty(name, out var all)
                    ? all.EnumerateArray().Select(x => x.GetString()!).ToList()
                    : Array.Empty<string>();
                terms.Add(new Term(
                    Text("id"), Text("name"), List("aliases"), Text("category"), Fill(Text("summary")),
                    Fill(Text("detail")), List("covers")));
            }
        }

        return new GlossaryPage(Categories, terms);
    }

    // The same value at every tier is said once; tiers that give nothing yet are left as a dash.
    private static string Write(IReadOnlyList<int> numbers, string how)
    {
        string One(int n) => how switch
        {
            "pct" => (n / 100m).ToString("0.##", CultureInfo.InvariantCulture) + "%",
            "sec" => (n / 1000m).ToString("0.##", CultureInfo.InvariantCulture) + " วิ",
            "centi" => (n / 100m).ToString("0.##", CultureInfo.InvariantCulture),
            _ => n.ToString(CultureInfo.InvariantCulture),
        };
        if (numbers.Distinct().Count() == 1)
        {
            return One(numbers[0]);
        }

        // Levels such as awakes are a short list; the five tiers are told with which is which.
        var said = string.Join(" / ", numbers.Select((n, i) => n == 0 ? "–" : One(n)));
        return numbers.Count == Roman.Length ? said : string.Join(", ", numbers.Select(One));
    }

    private static Dictionary<string, IReadOnlyList<int>> Values(GameData data)
    {
        var all = new Dictionary<string, IReadOnlyList<int>>(StringComparer.Ordinal);
        void One(string name, int value) => all[name] = new[] { value };

        foreach (var gauge in data.ClassTiers.Gauges)
        {
            all[gauge.Id + ".fullAt"] = gauge.FullAt;
            if (gauge.MaxCharges.Count > 0)
            {
                all[gauge.Id + ".maxCharges"] = gauge.MaxCharges;
            }

            foreach (var use in gauge.Uses)
            {
                all[use.Id + ".value"] = use.ValueBp;
                if (use.Value2Bp.Count > 0)
                {
                    all[use.Id + ".value2"] = use.Value2Bp;
                }

                foreach (var (name, value) in use.Params)
                {
                    One(use.Id + "." + name, value);
                }
            }
        }

        foreach (var passive in data.ClassTiers.Passives)
        {
            if (passive.ValueBp.Count > 0)
            {
                all[passive.Id + ".value"] = passive.ValueBp;
            }

            foreach (var (name, value) in passive.Params)
            {
                // "longerBp" is written {contagion.longer}, as the balance table names it.
                var plain = name.EndsWith("Bp", StringComparison.Ordinal) || name.EndsWith("Ms", StringComparison.Ordinal)
                    ? name[..^2]
                    : name;
                One(passive.Id + "." + plain, value);
            }
        }

        // The uses' parameters are named with their unit too; the texts leave it off.
        foreach (var (key, value) in all.ToList())
        {
            if (key.EndsWith("Bp", StringComparison.Ordinal) || key.EndsWith("Ms", StringComparison.Ordinal))
            {
                all.TryAdd(key[..^2], value);
            }
        }

        // What the words of the balance dashboard name (task 53).
        all["report.levels"] = LevelStep.All.Select(s => s.CharacterLevel).ToList();
        all["report.perLines"] = RunPlan.PerLines.ToList();
        One("report.maxSeed", (int)SearchOptions.MaxSeed);
        One("report.ownerHours", RunEstimate.OwnerOnlyAbove / 3600);

        var combat = data.Combat;
        One("combat.bossStatusImmunity", combat.BossStatusImmunityMs);
        One("combat.sleepWakeBonus", combat.SleepWakeBonusBp);
        One("combat.defaultSlow", combat.DefaultSlowBp);
        One("combat.bigCastTime", combat.BigCastTimeMs);
        One("combat.actionLock", combat.ActionLockMs);
        One("combat.interruptedCooldown", combat.InterruptedCooldownBp);
        One("combat.aoeMinTargets", combat.AoeMinTargets);
        One("combat.overTimeInterval", combat.OverTimeIntervalMs);
        One("combat.hitMin", combat.HitMinBp);
        One("combat.hitMax", combat.HitMaxBp);
        One("combat.evasionCap", combat.EvasionCapBp);
        One("combat.armorConstant", combat.ArmorConstant);
        One("poison.total", combat.Poison.TotalBp);
        One("poison.duration", combat.Poison.DurationMs);
        One("poison.maxStacks", combat.Poison.MaxStacks);

        var progression = combat.Progression;
        One("progression.jobLevelsPerClassLevel", progression.JobLevelsPerClassLevel);
        One("progression.secretUnlockGap", progression.SecretUnlockGap);
        One("progression.secretCap", progression.SecretCap);
        all["progression.awakeLevels"] = progression.AwakeLevels;

        One("capacity.base", data.Capacity.Base);
        One("capacity.perCharacterLevel", data.Capacity.PerCharacterLevelBp);
        One("capacity.intPool", data.Capacity.IntPoolBp);
        One("capacity.discountCap", data.Capacity.DiscountCapBp);

        var stats = data.Stats;
        One("stat.str.pAtk", stats.Str.PAtkBp);
        One("stat.str.hp", stats.Str.HpBp);
        One("stat.agi.attackSpeed", stats.Agi.AttackSpeedBp);
        One("stat.agi.evasion", stats.Agi.EvasionBp);
        One("stat.agi.cooldownSpeed", stats.Agi.CooldownSpeedBp);
        One("stat.vit.hp", stats.Vit.HpBp);
        One("stat.vit.armor", stats.Vit.ArmorCenti);
        One("stat.vit.magicResist", stats.Vit.MagicResistCenti);
        One("stat.vit.statusResist", stats.Vit.StatusResistBp);
        One("stat.int.mAtk", stats.Int.MAtkBp);
        One("stat.dex.accuracy", stats.Dex.AccuracyBp);
        One("stat.dex.statusPower", stats.Dex.StatusPowerBp);
        One("stat.dex.varianceMin", stats.Dex.VarianceMinBp);
        One("stat.luk.critChance", stats.Luk.CritChanceBp);
        One("stat.luk.critDamage", stats.Luk.CritDamageBp);
        One("stat.luk.dropChance", stats.Luk.DropChanceBp);
        return all;
    }
}
