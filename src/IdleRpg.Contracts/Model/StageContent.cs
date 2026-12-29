using System.Collections.Generic;

namespace IdleRpg.Core;

/// <summary>
/// What a game master writes: groups of enemies, the stage route and campaigns. Its numbers are
/// content, not balance, so they live in data/content/ (docs/stages/10).
/// </summary>
public sealed record EncounterEnemy(string Enemy, int Count)
{
    public int LevelOffset { get; init; }

    public int HpScaleBp { get; init; } = Bp.One;

    public int AtkScaleBp { get; init; } = Bp.One;

    /// <summary>Where the first ones of this entry stand; the rest are placed by the fight.</summary>
    public IReadOnlyList<HexCell> Cells { get; init; } = System.Array.Empty<HexCell>();

    /// <summary>Only "normal" for now.</summary>
    public string Variant { get; init; } = "normal";
}

/// <summary>A wave comes in once no more than EnterWhenLeft enemies are left. The first is there at the start.</summary>
public sealed record EncounterWave(int EnterWhenLeft, IReadOnlyList<EncounterEnemy> Enemies);

public sealed record Encounter(
    int FormatVersion, string Id, string Name, string Note, IReadOnlyList<EncounterWave> Waves);

public sealed record RouteChoice(string Name, string Encounter, int LevelOffset);

public sealed record RouteSegment(int From, int To, IReadOnlyList<RouteChoice> Choices);

/// <summary>One stage that differs from its segment, such as a boss.</summary>
public sealed record RouteOverride(int Stage, IReadOnlyList<RouteChoice> Choices);

public sealed record Route(
    int FormatVersion, IReadOnlyList<RouteSegment> Segments, IReadOnlyList<RouteOverride> Overrides);

public enum CampaignStatus { Draft, Published }

public sealed record CampaignStage(string Name, string Intro, string Encounter, int Level, int HealAfterBp);

public sealed record Campaign(
    int FormatVersion, string Id, string Name, string Description, string Author, CampaignStatus Status,
    int PartyMin, int PartyMax, int RecommendedLevel, IReadOnlyList<CampaignStage> Stages);

/// <summary>Route is null when there is none yet, or its file could not be read.</summary>
public sealed record StageContent(
    IReadOnlyList<Encounter> Encounters, Route? Route, IReadOnlyList<Campaign> Campaigns);
