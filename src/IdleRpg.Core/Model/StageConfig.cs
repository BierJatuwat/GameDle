using System.Collections.Generic;

namespace IdleRpg.Core;

public sealed record CompositionEntry(string EnemyId, int Weight);

public sealed record StagePreset(
    string Id, int Count, int Hp, int Atk, IReadOnlyList<CompositionEntry> Composition);

public sealed record BetweenStages(int WinHealBp, int WinMpBp, int LoseStageBack);

public sealed record StageConfig(
    int GrowthBpPerStage,
    int MaxEnemiesOnBoard,
    IReadOnlyList<int> SpawnRows,
    IReadOnlyList<StagePreset> Presets,
    BetweenStages BetweenStages);
