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
