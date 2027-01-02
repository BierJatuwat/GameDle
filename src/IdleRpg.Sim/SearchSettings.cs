namespace IdleRpg.Sim;

/// <summary>How much a search of one size does (task 44). Budget counts measurements of one search.</summary>
public sealed record SearchSize(
    string Name, int Budget, int Initial, int Children, int Elites, int Patience, int Ranked, int RollThrows)
{
    public static IReadOnlyList<SearchSize> All { get; } = new[]
    {
        new SearchSize("small", 1000, 300, 2, 4, 6, 5, 8),
        new SearchSize("normal", 5000, 1200, 3, 6, 12, 8, 20),
        new SearchSize("night", 20000, 4000, 4, 10, 25, 10, 40),
    };

    // Of a plan (task 53): the shape of the size nearest in builds a line, and forty throws for the champions.
    public static SearchSize ForPerLine(int perLine)
    {
        var shape = All[perLine <= 70 ? 0 : perLine <= 330 ? 1 : 2];
        return shape with { Name = perLine.ToString(System.Globalization.CultureInfo.InvariantCulture), RollThrows = 40 };
    }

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

    /// <summary>Lines to search; null is every line of the classes and the most classes allowed.</summary>
    public IReadOnlyList<string>? Lines { get; init; }

    /// <summary>The plan these come from, kept with the results; null for a search put together in code.</summary>
    public RunPlan? Plan { get; init; }

    /// <summary>Classes a build may have; null is all there are.</summary>
    public IReadOnlyList<string>? Classes { get; init; }

    /// <summary>The most classes of one build; 0 is no limit.</summary>
    public int MaxClasses { get; init; } = RunPlan.StandardMaxClasses;

    /// <summary>Character levels to search, from <see cref="LevelStep.All"/>; null is the highest.</summary>
    public IReadOnlyList<int>? Levels { get; init; }

    /// <summary>Companion types searched one by one; null is all, <see cref="BuildSearch.AnyType"/> mixes them.</summary>
    public IReadOnlyList<string>? CompanionTypes { get; init; }

    /// <summary>Measurements for each line of a search; 0 takes the size's budget as it is.</summary>
    public int PerLine { get; init; }

    public bool MinAvgMax { get; init; } = true;

    public bool Removal { get; init; } = true;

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

    /// <summary>Every so many generations a search also tries the best build of every other enemy group.</summary>
    public int ShareEvery { get; init; } = 4;

    /// <summary>Builds of one line this close in equipped skills, with the same weapon, count as one.</summary>
    public int MaxDifferentSkills { get; init; } = 1;

    public ulong SearchFightSeed => Seed * SearchStride;

    public ulong FinalFightSeed => FinalBase + (Seed * SearchStride);
}
