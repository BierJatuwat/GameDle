using System;
using System.Collections.Generic;
using System.Linq;

namespace IdleRpg.Core;

/// <summary>
/// What worn items do to a character before the fight. The validator, the unit factory and the screens all
/// read levels, stats and capacity from here.
/// </summary>
public static class EquipmentRules
{
    private static IEnumerable<ItemEffect> All(EquipmentEffects equipment) => equipment.Sources.SelectMany(s => s.Effects);

    /// <summary>The build as it stands with the items on: their weapon, and their stats on top of the points put in.</summary>
    public static CharacterBuild Worn(CharacterBuild build, EquipmentEffects equipment)
    {
        var stats = build.Stats;
        foreach (var bonus in All(equipment).OfType<StatBonus>())
        {
            stats = stats.With(bonus.Stat, stats.Of(bonus.Stat) + bonus.Value);
        }

        return stats == build.Stats && equipment.Weapon == null
            ? build
            : build with { Stats = stats, Weapon = equipment.Weapon ?? build.Weapon };
    }

    /// <summary>Skills only the worn items give, each once, in the order worn.</summary>
    public static IReadOnlyList<SkillDef> Granted(EquipmentEffects equipment) =>
        All(equipment).OfType<SkillGrant>().Select(g => g.Skill).GroupBy(s => s.Id).Select(g => g.First()).ToList();

    public static int Capacity(EquipmentEffects equipment) => All(equipment).OfType<CapacityGrant>().Sum(c => c.Value);

    /// <summary>
    /// What the items add to a skill's level. A bonus that names the skill raises it learned or not; one for
    /// every skill with some tags raises only what the build already has, so it opens nothing.
    /// </summary>
    public static int LevelBonus(
        TagRegistry tags, EquipmentEffects equipment, CharacterBuild build, SkillDef skill)
    {
        var has = build.LevelOf(skill.Id) > 0 || Granted(equipment).Any(s => s.Id == skill.Id);
        return All(equipment).OfType<SkillLevelBonus>()
            .Where(b => (has || b.Skills.SkillId != null) && Selects(tags, b.Skills, skill))
            .Sum(b => b.Value);
    }

    /// <summary>
    /// The level a skill fights at, or 0 when the build does not have it. An item raises a learned skill past
    /// its cap, lends an unlearned active one at its bonus alone, and does nothing for an unlearned passive.
    /// </summary>
    public static int Level(
        TagRegistry tags, EquipmentEffects equipment, CharacterBuild build, SkillDef skill, int? rank,
        IReadOnlyList<int> awakeLevels)
    {
        var learned = OwnLevel(build, equipment, skill, rank, awakeLevels);
        if (learned < 1 && skill.Kind == SkillKind.Passive)
        {
            return 0;
        }

        return learned + LevelBonus(tags, equipment, build, skill);
    }

    /// <summary>
    /// The level the player has earned at the equipped rank; awakes and upcast ranks go by this alone. A
    /// granted skill counts as learned once.
    /// </summary>
    public static int OwnLevel(
        CharacterBuild build, EquipmentEffects equipment, SkillDef skill, int? rank, IReadOnlyList<int> awakeLevels)
    {
        var learned = build.LevelOf(skill.Id);
        if (learned < 1)
        {
            return Granted(equipment).Any(s => s.Id == skill.Id) ? 1 : 0;
        }

        return Awakening.LevelAtRank(learned, rank ?? Awakening.UnlockedRank(learned, awakeLevels), awakeLevels);
    }

    public static bool Selects(TagRegistry tags, SkillSelector selector, SkillDef skill)
    {
        if (selector.SkillId != null)
        {
            return selector.SkillId == skill.Id;
        }

        return tags.Compile(selector.Tags!).Matches(SkillTags(tags, skill));
    }

    /// <summary>What a skill is before it is ever used: its written tags, its classes and its role.</summary>
    public static TagSet SkillTags(TagRegistry tags, SkillDef skill)
    {
        var indices = skill.Tags.Select(tags.Written)
            .Concat(skill.Classes.Select(c => tags.IndexOf("class", TagRegistry.ClassTag(c.Class))))
            .ToList();
        if (skill.Category is { } category)
        {
            var name = category.ToString();
            indices.Add(tags.IndexOf("role", char.ToLowerInvariant(name[0]) + name.Substring(1)));
        }

        return tags.Combine(indices.Where(i => i >= 0).ToList());
    }

    /// <summary>The skill with every patch that picks it, in the order worn; their scales multiply.</summary>
    public static SkillDef Patch(TagRegistry tags, EquipmentEffects equipment, SkillDef skill)
    {
        var patched = skill;
        foreach (var patch in All(equipment).OfType<SkillPatchBonus>().Where(p => Selects(tags, p.Skills, skill)))
        {
            patched = Awakening.Apply(patched, patch.Patch);
        }

        return patched;
    }

    /// <summary>The stat each attack grows with: a convert takes the place of the usual one.</summary>
    public static StatId Attack(EquipmentEffects equipment, string attack, StatId usual) =>
        All(equipment).OfType<StatConvert>().LastOrDefault(c => c.Attack == attack)?.From ?? usual;

    public static bool Converts(EquipmentEffects equipment) => All(equipment).OfType<StatConvert>().Any();

    /// <summary>
    /// The items' own P.atk and M.atk that are on for the whole fight, added before the stats multiply so that
    /// they grow with them too.
    /// </summary>
    public static UnitStats Attacks(EquipmentEffects equipment, UnitStats stats)
    {
        int Sum(string stat) =>
            All(equipment).OfType<FlatBonus>().Where(f => f.While == null && f.Stat == stat).Sum(f => f.Value);

        return stats with
        {
            PAtk = Math.Max(0, stats.PAtk + Sum(ItemStats.PAtk)), MAtk = Math.Max(0, stats.MAtk + Sum(ItemStats.MAtk)),
        };
    }

    /// <summary>The other flat amounts that are on for the whole fight.</summary>
    public static UnitStats Flats(EquipmentEffects equipment, UnitStats stats)
    {
        foreach (var flat in All(equipment).OfType<FlatBonus>().Where(f => f.While == null))
        {
            var v = flat.Value;
            stats = flat.Stat switch
            {
                "maxHp" => stats with { MaxHp = Math.Max(1, stats.MaxHp + v) },
                // Already in, before the stats.
                ItemStats.PAtk or ItemStats.MAtk => stats,
                "armor" => stats with { Armor = stats.Armor + v },
                "magicResist" => stats with { MagicResist = stats.MagicResist + v },
                "attackRange" => stats with { AttackRange = Math.Max(1, stats.AttackRange + v) },
                "attackIntervalMs" => stats with { AttackIntervalMs = Math.Max(100, stats.AttackIntervalMs + v) },
                "moveMsPerHex" => stats with { MoveMsPerHex = Math.Max(100, stats.MoveMsPerHex + v) },
                "accuracyBp" => stats with { AccuracyBp = stats.AccuracyBp + v },
                "evasionBp" => stats with { EvasionBp = stats.EvasionBp + v },
                "critChanceBp" => stats with { CritChanceBp = stats.CritChanceBp + v },
                "critDamageBp" => stats with { CritDamageBp = stats.CritDamageBp + v },
                "statusPowerBp" => stats with { StatusPowerBp = stats.StatusPowerBp + v },
                "statusResistBp" => stats with { StatusResistBp = stats.StatusResistBp + v },
                "healPowerBp" => stats with { HealPowerBp = stats.HealPowerBp + v },
                "cooldownSpeedBp" => stats with { CooldownSpeedBp = stats.CooldownSpeedBp + v },
                _ => throw new ArgumentException($"unknown flat '{flat.Stat}'"),
            };
        }

        return stats;
    }

    /// <summary>How much more P.atk the other hand's weapon has of its own than the first hand's.</summary>
    public static int OffHandPAtkDelta(EquipmentEffects equipment) => Own(equipment.OffHandBase) - Own(equipment.WeaponBase);

    private static int Own(IReadOnlyList<ItemEffect> effects) =>
        effects.OfType<FlatBonus>().Where(f => f.Stat == ItemStats.PAtk && f.While is null).Sum(f => f.Value);

    /// <summary>
    /// What works during the fight, as one passive for each item or set: modifiers, conditional flats,
    /// triggers and rules. A skill an item casts takes the worn patches.
    /// </summary>
    /// <param name="attack">
    /// What a conditional amount of an attack stat comes to once the points put in have multiplied it; null
    /// leaves it as written.
    /// </param>
    public static IEnumerable<EquippedSkill> Passives(
        TagRegistry tags, EquipmentEffects equipment, WeaponDef? held = null,
        Func<string, int, int>? attack = null)
    {
        // The form of the weapon held, but no awake: those come with learning the skill.
        SkillDef Formed(SkillDef skill) => WeaponRules.Reach(
            WeaponRules.Resolve(skill with { Awakes = Array.Empty<AwakeDef>() }, held, 1, null, Array.Empty<int>()),
            held);
        EffectDef Cast(EffectDef effect) =>
            effect is CastSkillEffect cast ? cast with { Skill = Patch(tags, equipment, Formed(cast.Skill)) } : effect;

        foreach (var source in equipment.Sources)
        {
            var effects = new List<EffectDef>();
            var always = new List<(string Stat, int Value)>();
            foreach (var effect in source.Effects)
            {
                switch (effect)
                {
                    // The engine holds one value of a stat for each source, so the lasting ones are summed.
                    case ModifierBonus { Filter: null, While: null } m:
                        var at = always.FindIndex(a => a.Stat == m.Stat);
                        if (at < 0)
                        {
                            always.Add((m.Stat, m.Value));
                        }
                        else
                        {
                            always[at] = (m.Stat, always[at].Value + m.Value);
                        }

                        break;
                    case ModifierBonus m:
                        effects.Add(Modifier(m.Stat, m.Value, m.Filter, m.While));
                        break;
                    case FlatBonus { While: not null } f:
                        effects.Add(Modifier("flat." + f.Stat, attack?.Invoke(f.Stat, f.Value) ?? f.Value, null, f.While));
                        break;
                    case ItemTrigger t:
                        effects.Add(t.Trigger with
                        {
                            Hand = source.Hand,
                            ChanceBp = t.Value,
                            While = t.While,
                            Effects = t.Trigger.Effects.Select(Cast).ToList(),
                        });
                        break;
                    case RuleGrant r:
                        effects.Add(new CustomEffect(r.Rule, r.Params));
                        break;
                }
            }

            effects.AddRange(always.Select(a => Modifier(a.Stat, a.Value, null, null)));
            if (effects.Count == 0)
            {
                continue;
            }

            // Damage written straight into an item's trigger is of no element.
            yield return new EquippedSkill(
                new SkillDef(
                    source.Id, source.Name, SkillKind.Passive, Array.Empty<SkillClassDef>(), 1, null, null,
                    new[] { "spell", "untyped" }, 0, 0, false, null, effects),
                1);
        }
    }

    private static ModifierEffect Modifier(string stat, int value, TagFilterDef? filter, SkillConditions? when) =>
        new ModifierEffect(stat, new ScaledValue(value, 0), null, Affects.Self, null) { Filter = filter, While = when };
}
