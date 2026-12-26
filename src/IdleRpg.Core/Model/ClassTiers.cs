using System.Collections.Generic;

namespace IdleRpg.Core;

/// <summary>What fills a gauge.</summary>
public enum GaugeCount { PAtkHit, SpellCast }

/// <summary>One way to spend a full gauge. ValueBp has one entry per tier.</summary>
public sealed record GaugeUseDef(string Id, int MinTier, bool IsBase, string Effect, IReadOnlyList<int> ValueBp)
{
    public int ValueAt(int tier) => ValueBp[tier - 1];
}

/// <summary>A class mechanic. FullAt has one entry per tier.</summary>
public sealed record GaugeDef(
    string Id, ClassId Class, GaugeCount CountsOn, IReadOnlyList<int> FullAt, IReadOnlyList<GaugeUseDef> Uses)
{
    public int FullAtTier(int tier) => FullAt[tier - 1];
}

/// <summary>TierClassLevels[i] is the class level that unlocks tier i + 1.</summary>
public sealed record ClassTiers(IReadOnlyList<int> TierClassLevels, IReadOnlyList<GaugeDef> Gauges)
{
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
