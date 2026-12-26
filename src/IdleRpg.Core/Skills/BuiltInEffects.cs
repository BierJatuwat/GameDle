namespace IdleRpg.Core;

internal abstract class EffectHandler<T> : IEffectHandler where T : EffectDef
{
    public virtual bool PerCast(EffectDef effect) => false;

    public virtual bool CanUse(EffectContext context, EffectDef effect) => true;

    public void Apply(EffectContext context, EffectDef effect) => Apply(context, (T)effect);

    protected abstract void Apply(EffectContext context, T effect);
}

internal sealed class DamageHandler : EffectHandler<DamageEffect>
{
    protected override void Apply(EffectContext context, DamageEffect effect)
    {
        var hits = effect.Hits + effect.HitsPerLevel * (context.Level - 1);
        if (context.Skill.Def.Trait(SkillTrait.SpreadHits) is not null)
        {
            // The same total, dealt round the targets one at a time.
            hits = (hits + context.TargetCount - 1 - context.TargetIndex) / context.TargetCount;
        }

        var bp = effect.Value.At(context.Level);
        for (var i = 0; i < hits; i++)
        {
            // Remaining hits are lost, unrolled, once the target has fallen.
            if (context.Target.Hp <= 0 && !(effect.Retarget && context.Retarget()))
            {
                return;
            }

            var bonus = effect.BonusVs is { } vs && context.TargetHasTag(vs.Tag) ? vs.BonusBp : 0;
            context.Strike(effect.Atk, bp, effect.NeverMiss, bonus, i);
        }
    }
}

internal sealed class HealHandler : EffectHandler<HealEffect>
{
    protected override void Apply(EffectContext context, HealEffect effect)
    {
        var amount = context.ScaleAmount(effect.Atk, effect.Value.At(context.Level));
        context.Heal(amount);
        if (context.Skill.Def.Trait(SkillTrait.SplashHeal) is { } splash)
        {
            context.SplashHeal(amount, splash.Value);
        }
    }
}

internal sealed class ShieldHandler : EffectHandler<ShieldEffect>
{
    protected override void Apply(EffectContext context, ShieldEffect effect) =>
        context.AddShield(context.ScaleAmount(effect.Atk, effect.Value.At(context.Level)), effect.DurationMs);
}

internal sealed class StatusHandler : EffectHandler<StatusEffect>
{
    protected override void Apply(EffectContext context, StatusEffect effect) =>
        context.ApplyStatus(effect.Status, effect.DurationMs, effect.ValueBp, effect.ChanceBp.At(context.Level));
}

/// <summary>A self modifier lands once on the caster; others land on each matching target.</summary>
internal sealed class ModifierHandler : EffectHandler<ModifierEffect>
{
    public override bool PerCast(EffectDef effect) => ((ModifierEffect)effect).Target == Affects.Self;

    protected override void Apply(EffectContext context, ModifierEffect effect)
    {
        var self = effect.Target == Affects.Self;
        var ownSide = context.Target.Side == context.Caster.Side;
        if (self || ownSide != (effect.Target == Affects.Enemies))
        {
            context.ApplyModifier(self, effect.Stat, effect.Value.At(context.Level), effect.DurationMs);
        }
    }
}

internal sealed class OverTimeHandler : EffectHandler<OverTimeEffect>
{
    protected override void Apply(EffectContext context, OverTimeEffect effect) =>
        context.ApplyOverTime(
            effect.Kind, effect.Status, effect.Atk, effect.Total.At(context.Level), effect.DurationMs);
}

internal sealed class AreaHandler : EffectHandler<AreaEffect>
{
    public override bool PerCast(EffectDef effect) => true;

    protected override void Apply(EffectContext context, AreaEffect effect) => context.CreateArea(effect);
}

internal sealed class TriggerHandler : EffectHandler<TriggerEffect>
{
    protected override void Apply(EffectContext context, TriggerEffect effect) => context.AddTrigger(effect);
}

internal sealed class DisplaceHandler : EffectHandler<DisplaceEffect>
{
    private static bool IsJump(DisplaceMode mode) =>
        mode == DisplaceMode.JumpBehind || mode == DisplaceMode.JumpToFarthest;

    public override bool PerCast(EffectDef effect) => IsJump(((DisplaceEffect)effect).Mode);

    public override bool CanUse(EffectContext context, EffectDef effect)
    {
        var mode = ((DisplaceEffect)effect).Mode;
        return !IsJump(mode) || context.CanJump(mode);
    }

    protected override void Apply(EffectContext context, DisplaceEffect effect)
    {
        if (IsJump(effect.Mode))
        {
            context.Jump(effect.Mode);
        }
        else
        {
            context.Push(effect.Distance, effect.Mode == DisplaceMode.Pull);
        }
    }
}
