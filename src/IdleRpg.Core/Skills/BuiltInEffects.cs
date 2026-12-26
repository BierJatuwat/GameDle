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
        var bp = effect.Value.At(context.Level);
        for (var i = 0; i < hits; i++)
        {
            // Remaining hits are lost, unrolled, once the target has fallen.
            if (context.Target.Hp <= 0 && !(effect.Retarget && context.Retarget()))
            {
                return;
            }

            var bonus = effect.BonusVs is { } vs && context.TargetHasTag(vs.Tag) ? vs.BonusBp : 0;
            context.Strike(effect.Atk, bp, effect.NeverMiss, bonus);
        }
    }
}

internal sealed class HealHandler : EffectHandler<HealEffect>
{
    protected override void Apply(EffectContext context, HealEffect effect) =>
        context.Heal(context.ScaleAmount(effect.Atk, effect.Value.At(context.Level)));
}

internal sealed class ShieldHandler : EffectHandler<ShieldEffect>
{
    protected override void Apply(EffectContext context, ShieldEffect effect) =>
        context.AddShield(context.ScaleAmount(effect.Atk, effect.Value.At(context.Level)), effect.DurationMs);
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
