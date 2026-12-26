using System.Collections.Generic;
using System.Linq;

namespace IdleRpg.Core;

/// <summary>Turns a skill at a level into the skill with its awakes applied, lowest tier first.</summary>
public static class Awakening
{
    public static SkillDef Apply(SkillDef skill, int level, int? choice, IReadOnlyList<int> awakeLevels)
    {
        foreach (var awake in skill.Awakes.OrderBy(a => a.Tier))
        {
            if (level < awakeLevels[awake.Tier - 1])
            {
                break;
            }

            var patch = awake.Patch ?? (choice is { } index ? awake.Choices[index] : null);
            if (patch is not null)
            {
                skill = Apply(skill, patch);
            }
        }

        return skill;
    }

    private static SkillDef Apply(SkillDef skill, AwakePatch patch)
    {
        var effects = skill.Effects.Select(e => Change(e, patch)).Concat(patch.Effects).ToList();
        return skill with
        {
            Effects = effects,
            SelfEffects = skill.SelfEffects.Concat(patch.SelfEffects).ToList(),
            Traits = skill.Traits.Concat(patch.Traits).ToList(),
            Targeting = patch.Targeting ?? skill.Targeting,
            Category = patch.Category ?? skill.Category,
        };
    }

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
