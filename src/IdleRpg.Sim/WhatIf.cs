using System.Globalization;
using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Sim;

// The shape of whatif.json (task 46). docs/balance/item-what-if.md describes it.

/// <summary>The rules that turn numbers into words and warnings, in one place and written into every result.</summary>
public sealed record WhatIfRules(int MostWantShare = 60, int BigJump = 8)
{
    public static WhatIfRules Default { get; } = new();
}

/// <summary>A difference of stages between two arrangements: up, down, same or unsure.</summary>
public sealed record WhatIfChange(decimal Stages, string Verdict);

/// <summary>
/// One line against one enemy group. Now is the best it has with the data as it is, PutOn the same build with only
/// the item changed, Rearranged the best found by building around the item (full runs only). After is the best it
/// has with the draft. Wants says it does better with the item than without.
/// </summary>
public sealed record WhatIfLine(
    string Line, string Preset, string Build, bool Wore, decimal Now, decimal? PutOn, decimal? Rearranged,
    decimal After, WhatIfChange Change, WhatIfChange? PutOnChange, bool Wants, string? Note)
{
    /// <summary>The name the build shown is written under in builds/.</summary>
    public string? File { get; init; }
}

/// <summary>A line over the groups it was measured against.</summary>
public sealed record WhatIfAverage(string Line, decimal Now, decimal? PutOn, decimal? Rearranged, decimal After, bool Wants);

/// <summary>A build made around the item that beats the same search on the data before.</summary>
public sealed record WhatIfBuild(
    string Line, string Preset, string Name, decimal Stages, decimal Control, int Min, decimal Avg, int Max,
    IReadOnlyList<string> Differences);

public sealed record WhatIfPreset(string Preset, decimal MeanChange, int Up, int Down);

/// <summary>What one drafted item does on its own, when several are tried together.</summary>
public sealed record WhatIfPart(string Item, string Verdict, decimal MeanChange, int Want, int Lines);

public sealed record WhatIfItem(string Id, string Name, bool New);

public sealed record WhatIfResults(
    int Format, string Note, string Size, IReadOnlyList<WhatIfItem> Items, string Drafts, string ContentVersion,
    string CodeVersion, string BaseContentVersion, bool BaseStale, ulong Seed, int Fights, int Blocks,
    string Verdict, string Summary, int Want, int Lines, IReadOnlyList<string> Warnings, WhatIfRules Rules,
    IReadOnlyList<WhatIfLine> ByLine, IReadOnlyList<WhatIfPreset> ByPreset, IReadOnlyList<WhatIfBuild> NewBuilds,
    IReadOnlyList<WhatIfPart> Parts, IReadOnlyList<string> Skipped, decimal SmallestTrusted, long ElapsedMs,
    int Threads)
{
    public const int CurrentFormat = 1;

    public const string FileName = "whatif.json";

    public IReadOnlyList<WhatIfAverage> Averages { get; init; } = Array.Empty<WhatIfAverage>();
}

/// <summary>The arithmetic of a comparison, apart from any fight.</summary>
public static class WhatIfMath
{
    public const string Up = "up";
    public const string Down = "down";
    public const string Same = "same";
    public const string Unsure = "unsure";

    /// <summary>Stages a difference has to reach to count at all.</summary>
    public const decimal Least = 1m;

    /// <summary>
    /// One difference per block of fights, each block on the same seeds before and after. Twice the standard
    /// error either way is what the blocks cannot tell apart.
    /// </summary>
    public static WhatIfChange Judge(IReadOnlyList<int> differences)
    {
        var mean = (decimal)differences.Sum() / differences.Count;
        var spread = 0m;
        if (differences.Count > 1)
        {
            var variance = differences.Sum(d => (d - mean) * (d - mean)) / (differences.Count - 1);
            spread = 2 * Root(variance / differences.Count);
        }

        var verdict = mean - spread >= Least || (mean >= Least && mean - spread > 0) ? Up
            : mean + spread <= -Least || (mean <= -Least && mean + spread < 0) ? Down
            : Math.Abs(mean) + spread < Least || differences.All(d => d == 0) ? Same
            : Math.Abs(mean) < Least ? Same
            : Unsure;
        return new WhatIfChange(decimal.Round(mean, 1), verdict);
    }

    // Newton's way, so that the same numbers give the same answer on every machine.
    private static decimal Root(decimal value)
    {
        if (value <= 0)
        {
            return 0;
        }

        var guess = value < 1 ? 1 : value;
        for (var i = 0; i < 40; i++)
        {
            guess = (guess + (value / guess)) / 2;
        }

        return guess;
    }

    public static string Overall(int up, int down) =>
        up > 0 && down > 0 ? "mixed" : up > 0 ? Up : down > 0 ? Down : Same;

    public static List<string> Warnings(
        WhatIfRules rules, IReadOnlyList<WhatIfLine> lines, int want, int counted, bool ceiling)
    {
        var warnings = new List<string>();
        if (counted == 0)
        {
            return warnings;
        }

        if (want * 100 >= counted * rules.MostWantShare)
        {
            warnings.Add(string.Create(CultureInfo.InvariantCulture,
                $"สายส่วนใหญ่อยากใช้ชิ้นเดียวกัน ({want} จาก {counted} สาย)"));
        }

        foreach (var line in lines.Where(l => l.Change.Stages >= rules.BigJump && l.Change.Verdict == Up)
            .GroupBy(l => l.Line)
            .Select(g => g.OrderByDescending(l => l.Change.Stages).First()))
        {
            warnings.Add(string.Create(CultureInfo.InvariantCulture,
                $"สาย {line.Line} กระโดดขึ้นมาก (+{line.Change.Stages:0.#} ด่าน)"));
        }

        if (want == 0)
        {
            warnings.Add("ไม่มีสายไหนอยากใช้ชิ้นนี้");
        }

        if (ceiling)
        {
            warnings.Add("มีผลที่ชนเพดานด่าน ส่วนต่างจริงอาจมากกว่าที่เห็น");
        }

        return warnings;
    }
}
