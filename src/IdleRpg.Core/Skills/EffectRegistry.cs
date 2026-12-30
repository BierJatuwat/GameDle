using System;
using System.Collections.Generic;

namespace IdleRpg.Core;

public interface IUnitView
{
    int Id { get; }

    Side Side { get; }

    HexCell Cell { get; }

    int Facing { get; }

    int Hp { get; }

    int MaxHp { get; }
}

public interface IEffectHandler
{
    /// <summary>True for effects that act once per cast (on the caster) instead of once per target.</summary>
    bool PerCast(EffectDef effect);

    /// <summary>False makes the skill unusable right now.</summary>
    bool CanUse(EffectContext context, EffectDef effect);

    void Apply(EffectContext context, EffectDef effect);
}

/// <summary>
/// Maps effects to handlers, so new effect kinds are added without touching the battle loop.
/// Effects without a handler are skipped.
/// </summary>
public sealed class EffectRegistry : IEffectRegistry
{
    private readonly Dictionary<Type, IEffectHandler> _byType = new Dictionary<Type, IEffectHandler>();
    private readonly Dictionary<string, IEffectHandler> _custom =
        new Dictionary<string, IEffectHandler>(StringComparer.Ordinal);

    public static EffectRegistry CreateDefault()
    {
        var registry = new EffectRegistry();
        registry.Register<DamageEffect>(new DamageHandler());
        registry.Register<HealEffect>(new HealHandler());
        registry.Register<ShieldEffect>(new ShieldHandler());
        registry.Register<DisplaceEffect>(new DisplaceHandler());
        registry.Register<StatusEffect>(new StatusHandler());
        registry.Register<ModifierEffect>(new ModifierHandler());
        registry.Register<OverTimeEffect>(new OverTimeHandler());
        registry.Register<AreaEffect>(new AreaHandler());
        registry.Register<TriggerEffect>(new TriggerHandler());
        registry.Register<NextHitEffect>(new NextHitHandler());
        registry.Register<SummonEffect>(new SummonHandler());
        registry.RegisterCustom(GuideHandler.Name, new GuideHandler());
        registry.RegisterCustom(CutMaxHpHandler.Name, new CutMaxHpHandler());
        registry.RegisterCustom(ReviveHandler.Name, new ReviveHandler());
        registry.RegisterCustom(MassHealHandler.Name, new MassHealHandler());
        registry.RegisterCustom(ResetCooldownsHandler.Name, new ResetCooldownsHandler());
        registry.RegisterCustom(ShieldPerHitHandler.Name, new ShieldPerHitHandler());
        registry.RegisterCustom(HpShieldPerHitHandler.Name, new HpShieldPerHitHandler());
        registry.RegisterCustom(GuardOwnerHandler.Name, new GuardOwnerHandler());
        registry.RegisterCustom(TakeHitHandler.Name, new TakeHitHandler());
        registry.RegisterCustom(CutCooldownsHandler.Name, new CutCooldownsHandler());
        registry.RegisterCustom(StackingStrikeHandler.Name, new StackingStrikeHandler());
        registry.RegisterCustom(RendHandler.Name, new RendHandler());
        registry.RegisterCustom(HuntHandler.Name, new HuntHandler());
        registry.RegisterCustom(CleanseStatusHandler.Name, new CleanseStatusHandler());
        registry.RegisterCustom(GrandFinaleHandler.Name, new GrandFinaleHandler());
        registry.RegisterCustom(RandomStatusHandler.Name, new RandomStatusHandler());
        registry.RegisterCustom(PowerStunHandler.Name, new PowerStunHandler());
        registry.RegisterCustom(WordKillHandler.Name, new WordKillHandler());
        registry.RegisterCustom(RandomHitsHandler.Name, new RandomHitsHandler());
        registry.RegisterCustom(RuptureHandler.Name, new RuptureHandler());
        registry.RegisterCustom(TimeStopHandler.Name, new TimeStopHandler());
        registry.RegisterCustom(ItemRules.BurnStacks, new BurnStacksHandler());
        registry.RegisterCustom(ItemRules.DetonateBurn, new DetonateBurnHandler());
        return registry;
    }

    public void Register<T>(IEffectHandler handler) where T : EffectDef => _byType[typeof(T)] = handler;

    public void RegisterCustom(string name, IEffectHandler handler) => _custom[name] = handler;

    public IEffectHandler? Find(EffectDef effect)
    {
        IEffectHandler? handler;
        if (effect is CustomEffect custom)
        {
            return _custom.TryGetValue(custom.Handler, out handler) ? handler : null;
        }

        return _byType.TryGetValue(effect.GetType(), out handler) ? handler : null;
    }
}
