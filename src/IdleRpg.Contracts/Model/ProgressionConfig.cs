using System.Collections.Generic;

namespace IdleRpg.Core;

/// <summary>
/// Growth numbers (docs/character/03). AwakeLevels[i] is the skill level that grants awake i + 1;
/// SubclassTiers lists the tiers that each allow one more subclass.
/// </summary>
public sealed record ProgressionConfig(
    int MaxClassLevel,
    int JobLevelsPerClassLevel,
    int ActiveCapPerClassLevel,
    IReadOnlyList<int> AwakeLevels,
    IReadOnlyList<int> SubclassTiers)
{
    /// <summary>Bard levels that each open one Magical Secrets pick.</summary>
    public IReadOnlyList<int> SecretSlotLevels { get; init; } = System.Array.Empty<int>();

    /// <summary>A secret must unlock this many levels below the Bard level.</summary>
    public int SecretUnlockGap { get; init; }

    public int SecretCap { get; init; }

    /// <summary>The classes that have Magical Secrets.</summary>
    public IReadOnlyList<ClassId> SecretClasses { get; init; } = System.Array.Empty<ClassId>();

    /// <summary>Every class of the game, in the order of the class data.</summary>
    public IReadOnlyList<ClassId> Classes { get; init; } = System.Array.Empty<ClassId>();

    /// <summary>Where a class stands among them, to sort by; one the game has not comes last.</summary>
    public int OrderOf(ClassId id)
    {
        var at = 0;
        while (at < Classes.Count && Classes[at] != id)
        {
            at++;
        }

        return at;
    }
}
