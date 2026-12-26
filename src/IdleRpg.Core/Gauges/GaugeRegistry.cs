using System;
using System.Collections.Generic;

namespace IdleRpg.Core;

/// <summary>A character's gauge for one class, with the uses the player opened.</summary>
public sealed record EquippedGauge(GaugeDef Def, int Tier, IReadOnlyList<GaugeUseChoice> Uses);

/// <summary>What spending a full gauge does.</summary>
public interface IGaugeUseHandler
{
    /// <summary>False keeps the gauge full until a later chance.</summary>
    bool CanUse(GaugeContext context);

    void Apply(GaugeContext context, int valueBp);
}

/// <summary>Maps the effect names in class-tiers.json to handlers.</summary>
public sealed class GaugeRegistry
{
    private readonly Dictionary<string, IGaugeUseHandler> _handlers =
        new Dictionary<string, IGaugeUseHandler>(StringComparer.Ordinal);

    public static GaugeRegistry CreateDefault()
    {
        var registry = new GaugeRegistry();
        registry.Register("freeAttack", new FreeAttackHandler());
        registry.Register("empowerSpell", new EmpowerSpellHandler());
        return registry;
    }

    public void Register(string effect, IGaugeUseHandler handler) => _handlers[effect] = handler;

    public IGaugeUseHandler? Find(string effect) =>
        _handlers.TryGetValue(effect, out var handler) ? handler : null;
}

/// <summary>Momentum's base mechanic: an extra hit on a target in reach.</summary>
internal sealed class FreeAttackHandler : IGaugeUseHandler
{
    public bool CanUse(GaugeContext context) => context.HasAttackTarget;

    public void Apply(GaugeContext context, int valueBp) => context.FreeAttack(valueBp);
}

/// <summary>Metamagic Empowered: the spell being cast does more damage.</summary>
internal sealed class EmpowerSpellHandler : IGaugeUseHandler
{
    public bool CanUse(GaugeContext context) => true;

    public void Apply(GaugeContext context, int valueBp) => context.BoostSpellDamage(valueBp);
}
