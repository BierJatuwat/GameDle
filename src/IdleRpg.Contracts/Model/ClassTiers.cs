using System;
using System.Collections.Generic;

namespace IdleRpg.Core;

/// <summary>What fills a gauge.</summary>
public enum GaugeCount { PAtkHit, SpellCast, SneakAttack, HealAndDamage, Note }

/// <summary>One way to spend a full gauge. ValueBp has one entry per tier.</summary>
public sealed record GaugeUseDef(string Id, int MinTier, bool IsBase, string Effect, IReadOnlyList<int> ValueBp)
{
    public int ValueAt(int tier) => ValueBp[tier - 1];

    /// <summary>A second per-tier value, for uses that change two things; empty otherwise.</summary>
    public IReadOnlyList<int> Value2Bp { get; init; } = Array.Empty<int>();

    /// <summary>Named numbers of the use: durations, thresholds, ranges.</summary>
    public IReadOnlyDictionary<string, int> Params { get; init; } = new Dictionary<string, int>();

    public int Param(string name) => Params.TryGetValue(name, out var value) ? value : 0;
}

/// <summary>Something a class does from a tier on without spending its gauge.</summary>
public sealed record TierPassiveDef(string Id, ClassId Class, int MinTier)
{
    public IReadOnlyList<int> ValueBp { get; init; } = Array.Empty<int>();

    public IReadOnlyDictionary<string, int> Params { get; init; } = new Dictionary<string, int>();

    public int Param(string name) => Params.TryGetValue(name, out var value) ? value : 0;
}

/// <summary>A class mechanic. FullAt has one entry per tier.</summary>
public sealed record GaugeDef(
    string Id, ClassId Class, GaugeCount CountsOn, IReadOnlyList<int> FullAt, IReadOnlyList<GaugeUseDef> Uses)
{
    public int FullAtTier(int tier) => FullAt[tier - 1];

    /// <summary>Charges that can be held per tier, for gauges that store them; empty otherwise.</summary>
    public IReadOnlyList<int> MaxCharges { get; init; } = Array.Empty<int>();
}

/// <summary>TierClassLevels[i] is the class level that unlocks tier i + 1.</summary>
public sealed record ClassTiers(IReadOnlyList<int> TierClassLevels, IReadOnlyList<GaugeDef> Gauges)
{
    public IReadOnlyList<TierPassiveDef> Passives { get; init; } = Array.Empty<TierPassiveDef>();

    /// <summary>The tier reached at a class level, 0 if none.</summary>
    public int TierFor(int classLevel)
    {
        var tier = 0;
        while (tier < TierClassLevels.Count && classLevel >= TierClassLevels[tier])
        {
            tier++;
        }

        return tier;
    }
}
