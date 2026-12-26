using System.Collections.Generic;

namespace IdleRpg.Core;

/// <summary>The effect names class-tiers data may use. The engine has a handler for each.</summary>
public static class GaugeEffects
{
    public static IReadOnlyList<string> Names { get; } = new[]
    {
        "freeAttack",
        "empowerSpell",
        "champion",
        "breaker",
        "guardian",
        "venom",
        "cripple",
        "phantom",
        "life",
        "light",
        "protection",
        "twinSpell",
        "quickenSpell",
        "heightenSpell",
        "inspire",
        "cuttingWords",
        "rally",
        "bravado",
    };
}
