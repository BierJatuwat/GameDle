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
            context.Element = effect.Element;
            context.Strike(effect.Atk, bp, effect.NeverMiss, bonus, i);
            context.Element = null;
        }
    }
}

internal sealed class HealHandler : EffectHandler<HealEffect>
{
    protected override void Apply(EffectContext context, HealEffect effect)
    {
        var amount = context.ScaleAmount(effect.Atk, effect.Value.At(context.Level));
        context.Heal(amount);
        context.AfterHeal();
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
        context.ApplyStatus(
            effect.Status, effect.DurationMs, effect.ValueBp + effect.ValuePerLevelBp * (context.Level - 1),
            effect.ChanceBp.At(context.Level));
}

internal sealed class NextHitHandler : EffectHandler<NextHitEffect>
{
    public override bool PerCast(EffectDef effect) => false;

    protected override void Apply(EffectContext context, NextHitEffect effect) =>
        context.EmpowerNextHit(effect.DamageBp.At(context.Level), effect.Crit);
}

/// <summary>Each hit picks a random enemy in range.</summary>
internal sealed class RandomHitsHandler : IEffectHandler
{
    public const string Name = "randomHits";

    public bool PerCast(EffectDef effect) => true;

    public bool CanUse(EffectContext context, EffectDef effect) => true;

    public void Apply(EffectContext context, EffectDef effect)
    {
        var rule = (CustomEffect)effect;
        var bp = context.Param(rule, "base") + context.Param(rule, "perLevel") * (context.Level - 1);
        var hits = context.Param(rule, "hits");
        for (var i = 0; i < hits && context.PickRandomEnemy(); i++)
        {
            context.Strike(AtkType.P, bp, hit: i);
        }
    }
}

/// <summary>Sets off all poison on the target: one hit scaled by the number of stacks.</summary>
internal sealed class RuptureHandler : IEffectHandler
{
    public const string Name = "rupture";

    public bool PerCast(EffectDef effect) => false;

    public bool CanUse(EffectContext context, EffectDef effect) => context.AnyPoisonInArea();

    public void Apply(EffectContext context, EffectDef effect)
    {
        var rule = (CustomEffect)effect;
        var stacks = context.ConsumePoison();
        if (stacks > 0)
        {
            var bp = context.Param(rule, "base") + context.Param(rule, "perLevel") * (context.Level - 1);
            context.Strike(AtkType.P, bp * stacks, neverMiss: true);
        }
    }
}

/// <summary>Enemies stand still; their statuses and cooldowns wait with them.</summary>
internal sealed class TimeStopHandler : IEffectHandler
{
    public const string Name = "timeStop";

    public bool PerCast(EffectDef effect) => true;

    public bool CanUse(EffectContext context, EffectDef effect) => true;

    public void Apply(EffectContext context, EffectDef effect)
    {
        var rule = (CustomEffect)effect;
        context.StopTime(context.Param(rule, "durationMs"), context.Param(rule, "bossDurationMs"));
    }
}

/// <summary>Summons fight on their own; one set per caster and skill at a time.</summary>
internal sealed class SummonHandler : EffectHandler<SummonEffect>
{
    public override bool PerCast(EffectDef effect) => true;

    public override bool CanUse(EffectContext context, EffectDef effect) => !context.HasSummon();

    protected override void Apply(EffectContext context, SummonEffect effect) => context.Summon(effect);
}

/// <summary>The next attacks on the target are more likely to hit.</summary>
internal sealed class GuideHandler : IEffectHandler
{
    public const string Name = "guide";

    public bool PerCast(EffectDef effect) => false;

    public bool CanUse(EffectContext context, EffectDef effect) => true;

    public void Apply(EffectContext context, EffectDef effect)
    {
        var rule = (CustomEffect)effect;
        context.Guide(context.Param(rule, "bp"), context.Param(rule, "hits"));
    }
}

/// <summary>Lowers the target's max HP for the rest of the fight, once per skill.</summary>
internal sealed class CutMaxHpHandler : IEffectHandler
{
    public const string Name = "cutMaxHp";

    public bool PerCast(EffectDef effect) => false;

    public bool CanUse(EffectContext context, EffectDef effect) => true;

    public void Apply(EffectContext context, EffectDef effect) =>
        context.CutMaxHp(context.Param((CustomEffect)effect, "bp"));
}

/// <summary>Never cast: the engine uses it when someone falls.</summary>
internal sealed class ReviveHandler : IEffectHandler
{
    public const string Name = "revivify";

    public bool PerCast(EffectDef effect) => false;

    public bool CanUse(EffectContext context, EffectDef effect) => false;

    public void Apply(EffectContext context, EffectDef effect)
    {
    }
}

/// <summary>Heals to full, then gives a full Overheal shield.</summary>
internal sealed class MassHealHandler : IEffectHandler
{
    public const string Name = "massHeal";

    public bool PerCast(EffectDef effect) => false;

    public bool CanUse(EffectContext context, EffectDef effect) => true;

    public void Apply(EffectContext context, EffectDef effect) => context.MassHeal();
}

/// <summary>Every other skill of the caster is ready again.</summary>
internal sealed class ResetCooldownsHandler : IEffectHandler
{
    public const string Name = "resetCooldowns";

    public bool PerCast(EffectDef effect) => true;

    public bool CanUse(EffectContext context, EffectDef effect) => context.AnyOtherSkillCooling();

    public void Apply(EffectContext context, EffectDef effect) => context.ResetOtherCooldowns();
}

/// <summary>A companion jumps in front of whoever is at its owner's side.</summary>
internal sealed class GuardOwnerHandler : IEffectHandler
{
    public const string Name = "guardOwner";

    public bool PerCast(EffectDef effect) => true;

    public bool CanUse(EffectContext context, EffectDef effect) => context.CanGuardOwner;

    public void Apply(EffectContext context, EffectDef effect) => context.GuardOwner();
}

/// <summary>The caster takes a share of the damage meant for the target.</summary>
internal sealed class TakeHitHandler : IEffectHandler
{
    public const string Name = "takeHit";

    public bool PerCast(EffectDef effect) => false;

    public bool CanUse(EffectContext context, EffectDef effect) => true;

    public void Apply(EffectContext context, EffectDef effect)
    {
        var rule = (CustomEffect)effect;
        context.TakeHits(context.Param(rule, "shareBp"), context.Param(rule, "durationMs"));
    }
}

/// <summary>A hit that grows each time it lands on the same enemy again.</summary>
internal sealed class StackingStrikeHandler : IEffectHandler
{
    public const string Name = "stackingStrike";

    public bool PerCast(EffectDef effect) => false;

    public bool CanUse(EffectContext context, EffectDef effect) => true;

    public void Apply(EffectContext context, EffectDef effect)
    {
        var rule = (CustomEffect)effect;
        context.StackingStrike(
            context.Param(rule, "bp"), context.Param(rule, "stepBp"), context.Param(rule, "maxStacks"));
    }
}

/// <summary>The caster's owner does more to the target for a while.</summary>
internal sealed class RendHandler : IEffectHandler
{
    public const string Name = "rend";

    public bool PerCast(EffectDef effect) => false;

    public bool CanUse(EffectContext context, EffectDef effect) => true;

    public void Apply(EffectContext context, EffectDef effect)
    {
        var rule = (CustomEffect)effect;
        context.Rend(context.Param(rule, "bp"), context.Param(rule, "durationMs"));
    }
}

/// <summary>The caster leaps to the weakest enemy in reach and strikes it.</summary>
internal sealed class HuntHandler : IEffectHandler
{
    public const string Name = "hunt";

    public bool PerCast(EffectDef effect) => true;

    public bool CanUse(EffectContext context, EffectDef effect) =>
        context.HasPrey(context.Param((CustomEffect)effect, "range"));

    public void Apply(EffectContext context, EffectDef effect)
    {
        var rule = (CustomEffect)effect;
        context.Hunt(
            context.Param(rule, "range"), context.Param(rule, "bp"), context.Param(rule, "killCooldownMs"));
    }
}

/// <summary>Takes time off every cooldown the target is waiting on.</summary>
internal sealed class CutCooldownsHandler : IEffectHandler
{
    public const string Name = "cutCooldowns";

    public bool PerCast(EffectDef effect) => false;

    public bool CanUse(EffectContext context, EffectDef effect) => context.TargetWaitsOnCooldown;

    public void Apply(EffectContext context, EffectDef effect) =>
        context.CutCooldowns(context.Param((CustomEffect)effect, "ms"));
}

/// <summary>Takes statuses off the target, when it has any.</summary>
internal sealed class CleanseStatusHandler : IEffectHandler
{
    public const string Name = "cleanseStatus";

    public bool PerCast(EffectDef effect) => false;

    public bool CanUse(EffectContext context, EffectDef effect) => context.CanCleanse;

    public void Apply(EffectContext context, EffectDef effect) =>
        context.CleanseTargetOf(context.Param((CustomEffect)effect, "count"));
}

/// <summary>The caster gains a shield for every target the skill reaches.</summary>
internal sealed class ShieldPerHitHandler : IEffectHandler
{
    public const string Name = "shieldPerHit";

    public bool PerCast(EffectDef effect) => false;

    public bool CanUse(EffectContext context, EffectDef effect) => true;

    public void Apply(EffectContext context, EffectDef effect)
    {
        var rule = (CustomEffect)effect;
        context.ShieldPerHit(context.Param(rule, "bp"), context.Param(rule, "durationMs"));
    }
}

/// <summary>The caster gains a share of its own max HP as shield for every target the skill reaches.</summary>
internal sealed class HpShieldPerHitHandler : IEffectHandler
{
    public const string Name = "hpShieldPerHit";

    public bool PerCast(EffectDef effect) => false;

    public bool CanUse(EffectContext context, EffectDef effect) => true;

    public void Apply(EffectContext context, EffectDef effect)
    {
        var rule = (CustomEffect)effect;
        context.HpShieldPerHit(context.Param(rule, "bp"), context.Param(rule, "durationMs"));
    }
}

/// <summary>Spends every Inspiration charge on one blow.</summary>
internal sealed class GrandFinaleHandler : IEffectHandler
{
    public const string Name = "grandFinale";

    public bool PerCast(EffectDef effect) => false;

    public bool CanUse(EffectContext context, EffectDef effect) => context.Charges > 0;

    public void Apply(EffectContext context, EffectDef effect)
    {
        var rule = (CustomEffect)effect;
        var bp = context.Param(rule, "base") + context.Param(rule, "perLevel") * (context.Level - 1);
        var charged = (int)Bp.Mul(context.Param(rule, "perCharge"), context.TakeCharges());
        context.Strike(AtkType.Max, bp + charged);
    }
}

/// <summary>One of several statuses, picked at random for each target.</summary>
internal sealed class RandomStatusHandler : IEffectHandler
{
    public const string Name = "randomStatus";

    public bool PerCast(EffectDef effect) => false;

    public bool CanUse(EffectContext context, EffectDef effect) => true;

    public void Apply(EffectContext context, EffectDef effect)
    {
        var rule = (CustomEffect)effect;
        switch (context.Roll(3))
        {
            case 0:
                context.ApplyStatus(StatusId.Slow, context.Param(rule, "slowMs"), context.Param(rule, "slowBp"), Bp.One);
                break;
            case 1:
                context.ApplyStatus(StatusId.Blind, context.Param(rule, "blindMs"), context.Param(rule, "blindBp"), Bp.One);
                break;
            default:
                context.ApplyStatus(StatusId.Stun, context.Param(rule, "stunMs"), 0, Bp.One);
                break;
        }
    }
}

/// <summary>A stun that cannot fail on a badly hurt target.</summary>
internal sealed class PowerStunHandler : IEffectHandler
{
    public const string Name = "powerStun";

    public bool PerCast(EffectDef effect) => false;

    public bool CanUse(EffectContext context, EffectDef effect) => true;

    public void Apply(EffectContext context, EffectDef effect)
    {
        var rule = (CustomEffect)effect;
        var below = context.Param(rule, "thresholdBp") + context.Param(rule, "perLevelBp") * (context.Level - 1);
        context.ApplyStatus(
            StatusId.Stun, context.Param(rule, "durationMs"), 0,
            context.TargetBelow(below) ? Bp.One : context.Param(rule, "chanceBp"));
    }
}

/// <summary>Kills a badly hurt enemy outright; a boss takes a heavy blow instead.</summary>
internal sealed class WordKillHandler : IEffectHandler
{
    public const string Name = "wordKill";

    public bool PerCast(EffectDef effect) => false;

    public bool CanUse(EffectContext context, EffectDef effect) =>
        context.TargetHasTag(UnitTag.Boss)
        || context.TargetBelow(context.Param((CustomEffect)effect, "thresholdBp"));

    public void Apply(EffectContext context, EffectDef effect)
    {
        var rule = (CustomEffect)effect;
        if (context.TargetHasTag(UnitTag.Boss))
        {
            var bp = context.Param(rule, "bossBp") + context.Param(rule, "bossPerLevelBp") * (context.Level - 1);
            context.Strike(AtkType.Max, bp);
        }
        else if (context.TargetBelow(context.Param(rule, "thresholdBp")))
        {
            context.Slay();
        }
    }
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
    internal static bool IsJump(DisplaceMode mode) =>
        mode is DisplaceMode.JumpBehind or DisplaceMode.JumpToFarthest or DisplaceMode.EmergeBehind
            or DisplaceMode.JumpToRearmost;

    public override bool PerCast(EffectDef effect) => IsJump(((DisplaceEffect)effect).Mode);

    public override bool CanUse(EffectContext context, EffectDef effect)
    {
        var jump = (DisplaceEffect)effect;
        return !IsJump(jump.Mode) || context.CanJump(jump);
    }

    protected override void Apply(EffectContext context, DisplaceEffect effect)
    {
        if (IsJump(effect.Mode))
        {
            context.Jump(effect);
        }
        else
        {
            context.Push(
                effect.Distance,
                effect.Mode == DisplaceMode.Pull || context.Skill.Def.Trait(SkillTrait.PullInstead) is not null);
        }
    }
}
