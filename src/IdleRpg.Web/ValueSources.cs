using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Web;

/// <summary>One thing a value is made of.</summary>
public sealed record ValuePart(string Label, int Amount);

/// <summary>
/// Where one of a character's values comes from. The parts add up to the value a fight starts with; what only
/// works during a fight is listed apart and not added.
/// </summary>
public sealed record ValueSource(string Key, int Value, IReadOnlyList<ValuePart> Parts, IReadOnlyList<string> Fight);

/// <summary>Takes the steps of <see cref="UnitStages"/> apart. No rule is worked out again here.</summary>
public sealed class ValueSources
{
    private sealed record Shown(string Key, Func<UnitStats, int> Read, params string[] Modifiers);

    private static readonly Shown[] Values =
    {
        new("maxHp", u => u.MaxHp, "maxHpBp"),
        new("pAtk", u => u.PAtk, "pAtkBp", "atkBp"),
        new("mAtk", u => u.MAtk, "mAtkBp", "atkBp"),
        new("attackIntervalMs", u => u.AttackIntervalMs, "attackSpeedBp"),
        new("moveMsPerHex", u => u.MoveMsPerHex, "moveSpeedBp"),
        new("attackRange", u => u.AttackRange),
        new("accuracyBp", u => u.AccuracyBp, "accuracyBp"),
        new("evasionBp", u => u.EvasionBp, "evasionBp"),
        new("critChanceBp", u => u.CritChanceBp, "critChanceBp"),
        new("critDamageBp", u => u.CritDamageBp, "critDamageBp"),
        new("armor", u => u.Armor, "armorBp"),
        new("magicResist", u => u.MagicResist, "magicResistBp"),
        new("statusPowerBp", u => u.StatusPowerBp, "statusPowerBp"),
        new("statusResistBp", u => u.StatusResistBp, "statusResistBp"),
        new("cooldownSpeedBp", u => u.CooldownSpeedBp, "cooldownSpeedBp"),
        new("varianceMinBonusBp", u => u.VarianceMinBonusBp),
        new("dropChanceBp", u => u.DropChanceBp),
    };

    private readonly GameData _data;
    private readonly ItemText _text;
    private readonly BaseStatCalculator _classes;

    public ValueSources(GameData data)
    {
        _data = data;
        _text = new ItemText(data);
        _classes = new BaseStatCalculator(data.ClassStats);
    }

    /// <param name="build">As the player made it, without what the items add.</param>
    public IReadOnlyList<ValueSource> Of(CharacterBuild build, EquipmentEffects equipment, UnitStages stages)
    {
        var worn = EquipmentRules.Worn(build, equipment);
        var weapon = WeaponRules.Held(_data.Weapons, worn);
        return Values.Select(shown =>
        {
            var parts = new List<ValuePart>();
            ClassParts(parts, worn.ClassLevels, shown);

            var armed = shown.Read(stages.Armed) - shown.Read(stages.Plain);
            if (armed != 0)
            {
                parts.Add(new ValuePart($"อาวุธ {weapon?.Name}", armed));
            }

            ItemParts(parts, equipment, shown, shown.Read(stages.Attacked) - shown.Read(stages.Armed), attacks: true);

            var raised = shown.Read(stages.Raised) - shown.Read(stages.Attacked);
            if (raised != 0)
            {
                parts.Add(new ValuePart(StatLabel(build, worn, equipment, shown.Key, weapon), raised));
            }

            ItemParts(parts, equipment, shown, shown.Read(stages.Final) - shown.Read(stages.Raised), attacks: false);
            return new ValueSource(shown.Key, shown.Read(stages.Final), parts, Fight(worn, equipment, shown));
        }).ToList();
    }

    // The first level gives a whole block; every later one adds what the calculator says it adds.
    private void ClassParts(List<ValuePart> parts, IReadOnlyList<ClassId> levels, Shown shown)
    {
        var first = levels[0];
        var own = shown.Read(_classes.Calculate(new[] { first }));
        var fromClass = shown.Key is "maxHp" or "pAtk" or "mAtk" or "armor" or "magicResist" or "evasionBp"
            or "attackRange";
        parts.Add(new ValuePart(fromClass ? $"{first} level แรก" : "ค่าพื้นฐานของทุกตัว", own));
        foreach (var later in levels.Skip(1).GroupBy(c => c))
        {
            var each = shown.Read(_classes.Calculate(new[] { first, later.Key })) - own;
            if (each != 0)
            {
                parts.Add(new ValuePart($"{later.Key} อีก {later.Count()} level (level ละ {each})", each * later.Count()));
            }
        }
    }

    // One line for each item or set, and one more if a floor held the total back.
    private static void ItemParts(
        List<ValuePart> parts, EquipmentEffects equipment, Shown shown, int total, bool attacks)
    {
        if (attacks != (shown.Key is ItemStats.PAtk or ItemStats.MAtk))
        {
            return;
        }

        var named = 0;
        foreach (var source in equipment.Sources)
        {
            var amount = source.Effects.OfType<FlatBonus>()
                .Where(f => f.While is null && f.Stat == shown.Key).Sum(f => f.Value);
            if (amount != 0)
            {
                parts.Add(new ValuePart(source.Name, amount));
                named += amount;
            }
        }

        if (total != named)
        {
            parts.Add(new ValuePart("ปรับตามค่าต่ำสุดที่เป็นได้", total - named));
        }
    }

    // The stats are summed and rounded once, so they are one part that names each stat that counts.
    private string StatLabel(
        CharacterBuild build, CharacterBuild worn, EquipmentEffects equipment, string key, WeaponDef? weapon)
    {
        var rules = _data.Stats;
        var pAtk = EquipmentRules.Attack(equipment, ItemStats.PAtk, weapon?.PAtkStat ?? StatId.Str);
        var mAtk = EquipmentRules.Attack(equipment, ItemStats.MAtk, StatId.Int);
        StatId[] used = key switch
        {
            "maxHp" => new[] { StatId.Str, StatId.Vit },
            "pAtk" => new[] { pAtk },
            "mAtk" => new[] { mAtk },
            "attackIntervalMs" or "evasionBp" or "cooldownSpeedBp" => new[] { StatId.Agi },
            "armor" or "magicResist" or "statusResistBp" => new[] { StatId.Vit },
            "accuracyBp" or "statusPowerBp" or "varianceMinBonusBp" => new[] { StatId.Dex },
            "critChanceBp" or "critDamageBp" or "dropChanceBp" => new[] { StatId.Luk },
            _ => Array.Empty<StatId>(),
        };
        var named = used.Where(s => worn.Stats.Of(s) > 0).Select(s =>
        {
            var more = worn.Stats.Of(s) - build.Stats.Of(s);
            return $"{s.ToString().ToUpperInvariant()} {worn.Stats.Of(s)}" + (more > 0 ? $" (ไอเทม +{more})" : "");
        });
        return "stat " + string.Join(", ", named);
    }

    // Passives, conditional item amounts and shares: on in a fight, and not part of the number above.
    private IReadOnlyList<string> Fight(CharacterBuild worn, EquipmentEffects equipment, Shown shown)
    {
        var lines = new List<string>();
        foreach (var skill in _data.Skills.Where(s => s.Kind == SkillKind.Passive))
        {
            var level = worn.LevelOf(skill.Id);
            if (level > 0 && skill.Effects.Any(e => e is ModifierEffect m && shown.Modifiers.Contains(m.Stat)))
            {
                var at = level + EquipmentRules.LevelBonus(_data.Combat.Tags, equipment, worn, skill);
                lines.Add($"{skill.Name} Lv {at}: {SkillText.Describe(skill, at)}");
            }
        }

        foreach (var source in equipment.Sources)
        {
            lines.AddRange(source.Effects
                .Where(e => e switch
                {
                    ModifierBonus m => shown.Modifiers.Contains(m.Stat),
                    FlatBonus f => f.While is not null && f.Stat == shown.Key,
                    _ => false,
                })
                .Select(e => $"{source.Name}: {_text.Describe(e)}"));
        }

        return lines;
    }
}
