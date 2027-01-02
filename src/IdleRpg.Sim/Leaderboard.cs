namespace IdleRpg.Sim;

// The shape of results.json. docs/balance/leaderboard-format.md describes it; change both together.

/// <summary>The stages reached over the seeded throws of item values. P10 to P90 holds the middle four fifths.</summary>
public sealed record RollSpread(int Throws, int Min, decimal Avg, int Max, int P10, int P90);

/// <summary>
/// One build on one board. Rank is set for the builds ranked by the average over item values; the others
/// are the best of their line, with the middle values only.
/// </summary>
public sealed record BoardEntry(
    string Line, string Build, int Stage, int? ClearMs, int? Rank, RollSpread? Rolls)
{
    /// <summary>Said on the boards over every companion, where each entry has its own.</summary>
    public string? Companion { get; init; }

    /// <summary>The same ranked builds by the worst and by the best throw.</summary>
    public int? RankMin { get; init; }

    public int? RankMax { get; init; }
}

public sealed record Board(string Preset, string Companion, IReadOnlyList<BoardEntry> Entries, int Level = 100);

/// <summary>
/// The best build found of one line against one enemy group, with the companion it did best with.
/// SwingItem is the worn item whose values alone move the stage most, from SwingLow to SwingHigh.
/// </summary>
public sealed record Champion(
    string Preset, string Line, string Build, string Companion, int Stage, int? ClearMs, RollSpread? Rolls,
    string? SwingItem, int? SwingLow, int? SwingHigh, int Level = 100)
{
    /// <summary>What it loses without each thing it has. Null when the plan did not ask, and in format 2.</summary>
    public IReadOnlyList<Removal>? Removals { get; init; }
}

/// <summary>The first of one enemy group measured against the others.</summary>
public sealed record CrossScore(
    string Build, string From, string Companion, IReadOnlyDictionary<string, int> Stages, int Level = 100);

/// <summary>A build the search picked, on the seeds it was picked with and on fresh ones.</summary>
public sealed record Drop(string Preset, string Build, int SearchStage, int FinalStage, int Level = 100);

/// <summary>Companion is the type searched; a file of format 2 says only whether there was one.</summary>
public sealed record SearchDone(
    string Preset, bool WithCompanion, int Measurements, int Generations, string? Companion = null, int Level = 100);

/// <summary>Share is of the champions, in percent; Line null is all of them.</summary>
public sealed record Use(string Kind, string Id, string? Line, int Count, int Share);

/// <summary>Detail says it in words; Values are the same as raw values, for a reader to word its own way.</summary>
public sealed record Watch(string Kind, string Id, string Detail)
{
    public IReadOnlyDictionary<string, object>? Values { get; init; }
}

/// <summary>What a build is, to be listed without opening its file.</summary>
public sealed record BuildCard(
    string Name, string Line, string Classes, string Weapon, IReadOnlyList<string> Skills,
    IReadOnlyList<string> Passives, IReadOnlyDictionary<string, int> Stats,
    IReadOnlyDictionary<string, string> Items, int Level = 100)
{
    /// <summary>Levels of each class it has. Null in a file of format 2.</summary>
    public IReadOnlyDictionary<string, int>? ClassLevels { get; init; }
}

/// <summary>The best stage of a line without a companion and with its best one, and what the companion adds.</summary>
public sealed record Gain(
    string Preset, string Line, int Alone, int With, string Companion, int Stages, int Level = 100);

public sealed record LeaderboardResults(
    int Format, string Note, string ContentVersion, string CodeVersion, string Size, ulong Seed,
    ulong SearchFightSeed, ulong FinalFightSeed, int Fights, int MaxStage, long ElapsedMs, int Threads,
    IReadOnlyList<string> Presets, IReadOnlyList<string> Companions, IReadOnlyList<string> Lines,
    IReadOnlyList<SearchDone> Searches, IReadOnlyList<Board> Boards, IReadOnlyList<Champion> Champions,
    IReadOnlyList<CrossScore> Cross, IReadOnlyList<Drop> Drops, IReadOnlyList<Use> Uses,
    IReadOnlyList<Watch> WatchList, WatchRules Rules, int CeilingMeasurements)
{
    public const int CurrentFormat = 3;

    /// <summary>The oldest format still read: lines of it are named after the two highest classes only.</summary>
    public const int OldestFormat = 2;

    public static bool Readable(int format) => format is >= OldestFormat and <= CurrentFormat;

    /// <summary>The plan the run was asked with. Null in format 2.</summary>
    public RunPlan? Plan { get; init; }

    /// <summary>Character levels searched; null in format 2, which was the highest only.</summary>
    public IReadOnlyList<int>? Levels { get; init; }

    /// <summary>The class levels and item tier taken for each level. The tiers are an assumption.</summary>
    public IReadOnlyList<LevelStep>? LevelSteps { get; init; }

    /// <summary>The level the use and watch lists are of: levels are never added together.</summary>
    public int? WatchLevel { get; init; }

    /// <summary>One board a group over every companion: the best of each line, all ranked.</summary>
    public IReadOnlyList<Board> Overall { get; init; } = Array.Empty<Board>();

    public IReadOnlyList<BuildCard> Builds { get; init; } = Array.Empty<BuildCard>();

    /// <summary>Every champion with its companion against every enemy group.</summary>
    public IReadOnlyList<CrossScore> Profiles { get; init; } = Array.Empty<CrossScore>();

    public IReadOnlyList<Gain> Gains { get; init; } = Array.Empty<Gain>();

    /// <summary>Items whose slot has few to choose from, so that their use says little.</summary>
    public IReadOnlyList<string> FewChoiceItems { get; init; } = Array.Empty<string>();

    /// <summary>Null in a file from before the names were kept in it.</summary>
    public ResultNames? Names { get; init; }
}
