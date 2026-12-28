using System.Collections.Generic;

namespace IdleRpg.Core;

public sealed record CompositionEntry(string EnemyId, int Weight)
{
    /// <summary>
    /// How many of this enemy the preset spawns. A preset counts all of its entries or none of them;
    /// with no counts each enemy is drawn by weight.
    /// </summary>
    public int Count { get; init; }
}

/// <summary>StartCol and StartRow, when set, fix where the first enemy appears.</summary>
public sealed record StagePreset(
    string Id, int Count, int Hp, int Atk, IReadOnlyList<CompositionEntry> Composition,
    int? StartCol = null, int? StartRow = null);

public sealed record BetweenStages(int WinHealBp, int LoseStageBack);

public sealed record StageConfig(
    int GrowthBpPerStage,
    int MaxEnemiesOnBoard,
    IReadOnlyList<int> SpawnRows,
    IReadOnlyList<StagePreset> Presets,
    BetweenStages BetweenStages);
