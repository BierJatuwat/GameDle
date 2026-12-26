using System.Collections.Generic;

namespace IdleRpg.Core;

/// <summary>
/// Growth numbers (docs/03). AwakeLevels[i] is the skill level that grants awake i + 1;
/// SubclassTiers lists the tiers that each allow one more subclass.
/// </summary>
public sealed record ProgressionConfig(
    int MaxClassLevel,
    int JobLevelsPerClassLevel,
    int ActiveCapPerClassLevel,
    IReadOnlyList<int> AwakeLevels,
    IReadOnlyList<int> SubclassTiers);
