using System;
using System.Collections.Generic;
using System.Linq;

namespace IdleRpg.Core;

/// <summary>Turns a skill at a level into the skill with its awakes applied, lowest tier first.</summary>
public static class Awakening
{
    /// <summary>The highest upcast rank a learned level has opened: one per awake level reached.</summary>
    public static int UnlockedRank(int level, IReadOnlyList<int> awakeLevels) => awakeLevels.Count(at => level >= at);

    /// <summary>
    /// The level a skill fights at when equipped at a rank: no higher than the last level of that rank.
    /// </summary>
    public static int LevelAtRank(int level, int rank, IReadOnlyList<int> awakeLevels) =>
        rank < awakeLevels.Count ? Math.Min(level, awakeLevels[rank] - 1) : level;

    public static SkillDef Apply(SkillDef skill, int level, int? choice, IReadOnlyList<int> awakeLevels)
    {
        foreach (var awake in skill.Awakes.OrderBy(a => a.Tier))
        {
            if (level < awakeLevels[awake.Tier - 1])
            {
                break;
            }

            var patch = awake.Patch ?? ((choice ?? (awake.DefaultsToFirst ? 0 : (int?)null)) is { } index ? awake.Choices[index] : null);
            if (patch is not null)
            {
                skill = Apply(skill, patch);
            }
        }

        return skill;
    }

    /// <summary>One patch on a skill, from an awake or from an item.</summary>
    public static SkillDef Apply(SkillDef skill, AwakePatch patch)
    {
        var effects = skill.Effects.Select(e => Change(e, patch)).Concat(patch.Effects).ToList();
        return skill with
        {
            Effects = effects,
            SelfEffects = skill.SelfEffects.Concat(patch.SelfEffects).ToList(),
            Traits = skill.Traits.Concat(patch.Traits).ToList(),
            Targeting = patch.Targeting ?? skill.Targeting,
            Category = patch.Category ?? skill.Category,
            CooldownMs = patch.CooldownScaleBp is { } cooldown ? (int)Bp.Mul(skill.CooldownMs, cooldown) : skill.CooldownMs,
            CooldownStepMs = patch.CooldownScaleBp is { } step ? (int)Bp.Mul(skill.CooldownStepMs, step) : skill.CooldownStepMs,
            Copies = Combine(skill.Copies, patch.Copies),
        };
    }

    // Extra copies add up; their scales multiply.
    private static CopiesDef? Combine(CopiesDef? first, CopiesDef? second) =>
        first is null ? second
        : second is null ? first
        : new CopiesDef(
            first.Count + second.Count - 1, (int)Bp.Mul(first.DamageScaleBp, second.DamageScaleBp),
            first.RepeatTargets || second.RepeatTargets);

    private static EffectDef Change(EffectDef effect, AwakePatch patch) => effect switch
    {
        DamageEffect d => d with { Value = Scale(d.Value, patch.DamageScaleBp), Hits = patch.Hits ?? d.Hits },
        HealEffect h => h with { Value = Scale(h.Value, patch.HealScaleBp) },
        ShieldEffect s => s with { Value = Scale(s.Value, patch.ShieldScaleBp) },
        OverTimeEffect { Kind: OverTimeKind.Damage } o => o with { Total = Scale(o.Total, patch.OverTimeScaleBp) },
        StatusEffect s => s with { DurationMs = patch.StatusDurationMs ?? s.DurationMs },
        ModifierEffect m => m with { Value = Scale(m.Value, patch.ModifierScaleBp) },
        _ => effect,
    };

    private static ScaledValue Scale(ScaledValue value, int? bp) =>
        bp is not { } scale
            ? value
            : value with
            {
                Base = (int)Bp.Mul(value.Base, scale),
                PerLevel = (int)Bp.Mul(value.PerLevel, scale),
                StepValue = (int)Bp.Mul(value.StepValue, scale),
            };
}
