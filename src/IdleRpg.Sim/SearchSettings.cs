namespace IdleRpg.Sim;

/// <summary>
/// How much a search of one size does (task 44). Budget counts measurements of one search. FinalQuick leaves a
/// stage of the final round once its first five fights all end alike, as --quick does.
/// </summary>
public sealed record SearchSize(
    string Name, int Budget, int Initial, int Children, int Elites, int Patience, int Ranked, int RollThrows,
    bool FinalQuick = false)
{
    public static IReadOnlyList<SearchSize> All { get; } = new[]
    {
        new SearchSize("small", 1000, 300, 2, 4, 6, 3, 6, FinalQuick: true),
        new SearchSize("normal", 5000, 1200, 3, 6, 12, 8, 20),
        new SearchSize("night", 20000, 4000, 4, 10, 25, 10, 40),
    };

    public static SearchSize Of(string name) => All.FirstOrDefault(s => s.Name == name)
        ?? throw new ArgumentException($"--size must be one of: {string.Join(", ", All.Select(s => s.Name))}.");
}

/// <summary>Everything that decides what a search finds. The thread count changes none of it.</summary>
public sealed record SearchOptions(SearchSize Size, ulong Seed, int Threads)
{
    // Fight seeds of the search and of the final round never meet: the second lot starts far above.
    private const ulong SearchStride = 1000;
    private const ulong FinalBase = 1_000_000_000;

    public const ulong MaxSeed = 100_000;

    /// <summary>Enemy groups to search; null is all there are.</summary>
    public IReadOnlyList<string>? Presets { get; init; }

    /// <summary>Lines to search; null is all fifteen.</summary>
    public IReadOnlyList<string>? Lines { get; init; }

    /// <summary>Spends the budget on random builds only, to hold the search against.</summary>
    public bool RandomOnly { get; init; }

    /// <summary>Items every build has to wear (for task 46).</summary>
    public IReadOnlyList<string> Required { get; init; } = Array.Empty<string>();

    /// <summary>Builds the search starts from besides its own (for task 46).</summary>
    public IReadOnlyList<IdleRpg.Core.CharacterBuild> Start { get; init; } = Array.Empty<IdleRpg.Core.CharacterBuild>();

    /// <summary>Fights a stage for a first look, for keeping a build, and for the scores shown.</summary>
    public int ScreenFights { get; init; } = 5;

    public int KeepFights { get; init; } = 10;

    public int FinalFights { get; init; } = 20;

    public int MaxStage { get; init; } = 100;

    /// <summary>Builds of one line this close in equipped skills, with the same weapon, count as one.</summary>
    public int MaxDifferentSkills { get; init; } = 1;

    public ulong SearchFightSeed => Seed * SearchStride;

    public ulong FinalFightSeed => FinalBase + (Seed * SearchStride);
}
