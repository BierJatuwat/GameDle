using System;
using System.Collections.Generic;

namespace IdleRpg.Core;

/// <summary>A character's gauge for one class, with the uses the player opened.</summary>
public sealed record EquippedGauge(GaugeDef Def, int Tier, IReadOnlyList<GaugeUseChoice> Uses)
{
    /// <summary>The class's passives this tier has reached.</summary>
    public IReadOnlyList<TierPassiveDef> Passives { get; init; } = Array.Empty<TierPassiveDef>();

    /// <summary>The player's own conditions for singing a song, by song id.</summary>
    public IReadOnlyDictionary<string, SkillConditions> SongConditions { get; init; } =
        new Dictionary<string, SkillConditions>();
}

/// <summary>What spending a full gauge does.</summary>
public interface IGaugeUseHandler
{
    /// <summary>False keeps the gauge full until a later chance.</summary>
    bool CanUse(GaugeContext context);

    /// <summary>The use's default condition; a player's own condition replaces it.</summary>
    bool Wants(GaugeContext context) => true;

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
        FighterUses.Register(registry);
        RogueUses.Register(registry);
        ClericUses.Register(registry);
        SorcererUses.Register(registry);
        BardUses.Register(registry);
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
    public bool CanUse(GaugeContext context) => context.Battle.SpellDealsDamage;

    public void Apply(GaugeContext context, int valueBp) => context.BoostSpellDamage(valueBp);
}
