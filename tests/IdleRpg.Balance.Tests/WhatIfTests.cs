using System.Text.Json.Nodes;
using IdleRpg.Data;
using IdleRpg.Sim;

namespace IdleRpg.Tests;

/// <summary>A search made once, for every what-if to start from.</summary>
public sealed class WhatIfBase : IDisposable
{
    public WhatIfBase()
    {
        var options = new SearchOptions(new SearchSize("test", 40, 24, 1, 1, 2, 2, 2), 1, 8)
        {
            Presets = new[] { "swarm", "single" },
            Lines = new[] { "Cleric", "Fighter+Bard" },
            MaxStage = 12,
            ScreenFights = 2,
            KeepFights = 2,
            FinalFights = 2,
        };
        var run = new SearchRun(TestPaths.GameData, Search);
        LeaderboardReport.Write(run.Data, run.Execute(options), Search);
    }

    public string Root { get; } = Directory.CreateTempSubdirectory("whatif-").FullName;

    public string Search => Path.Combine(Root, "search");

    public void Dispose() => Directory.Delete(Root, recursive: true);
}

/// <summary>Drafted items over an earlier search (task 46). The items made here are in no data folder.</summary>
public sealed class WhatIfTests : IClassFixture<WhatIfBase>
{
    private static readonly GameData Data = GameData.Load(TestPaths.GameData);

    private static readonly IContentSource Source = new FileContentSource(TestPaths.GameData);

    private readonly WhatIfBase _base;

    public WhatIfTests(WhatIfBase made) => _base = made;

    private static readonly WhatIfOptions Quick = new(false, 1, 8)
    {
        Fights = 3, Blocks = 2, MostBlocks = 3, MaxStage = 12,
    };

    private static readonly WhatIfOptions Full = Quick with
    {
        Full = true,
        Search = new SearchSize("test", 24, 12, 1, 1, 2, 2, 2),
    };

    private WhatIfResults Run(string folder, IReadOnlyList<ItemDraft> drafts, WhatIfOptions options)
        {
            try
            {
                return new WhatIfRun(TestPaths.GameData, Path.Combine(_base.Root, folder)).Execute(_base.Search, drafts, options);
            }
            catch (GameDataException e)
            {
                throw new InvalidOperationException(string.Join("; ", e.Errors), e);
            }
        }

    // An item of the game as a draft of itself, its numbers as the table has them.
    private static ItemDraft AsItIs(string id)
    {
        var items = (JsonArray)JsonNode.Parse(Source.Read("definitions/items/items.json").Text)!;
        var definition = (JsonObject)JsonNode.Parse(items.First(i => i!["id"]!.ToString() == id)!.ToJsonString())!;
        var numbers = Source.Read("balance/items/items.csv").Text.Split('\n')
            .Select(l => l.TrimEnd('\r').Split(','))
            .Where(c => c.Length >= 5 && (c[0] == id || c[0].StartsWith(id + "/", StringComparison.Ordinal)))
            .Select(c => new DraftNumber(
                c[0], c[1], int.Parse(c[2]), c[3].Length > 0 ? int.Parse(c[3]) : null, c[4]))
            .ToList();
        return new ItemDraft(definition, numbers);
    }

    // A new accessory with these flat stats.
    private static ItemDraft Ring(string id, params (string Stat, int Value)[] stats)
    {
        var lines = new JsonArray();
        var numbers = new List<DraftNumber>();
        foreach (var (stat, value) in stats)
        {
            lines.Add(new JsonObject
            {
                ["type"] = "flat", ["stat"] = stat,
                ["value"] = new JsonObject { ["$bal"] = "base." + stat },
            });
            numbers.Add(new DraftNumber(id, "base." + stat, value, null, stat.EndsWith("Bp") ? "bp" : "flat"));
        }

        // An item of this kind lists six rows. These give next to nothing.
        var rows = new JsonArray();
        for (var i = 0; i < 6; i++)
        {
            rows.Add(new JsonObject
            {
                ["id"] = "r" + i, ["group"] = "normal",
                ["min"] = new JsonObject { ["$bal"] = "min" }, ["max"] = new JsonObject { ["$bal"] = "max" },
                ["step"] = new JsonObject { ["$bal"] = "step" },
                ["effect"] = new JsonObject { ["type"] = "flat", ["stat"] = "maxHp" },
            });
            numbers.AddRange(new[] { "min", "max", "step" }.Select(n => new DraftNumber($"{id}/r{i}", n, 1)));
        }

        var slot = Data.Items.Items.First(i => i.Slot.StartsWith("accessory", StringComparison.Ordinal)).Slot;
        return new ItemDraft(
            new JsonObject
            {
                ["id"] = id, ["name"] = id, ["description"] = "", ["kind"] = "unique", ["slot"] = slot,
                ["base"] = lines, ["rows"] = rows,
            },
            numbers);
    }

    private static Dictionary<string, string> Files(string folder) => Directory
        .GetFiles(folder, "*", SearchOption.AllDirectories)
        .ToDictionary(f => f, f => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(f))));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_draft_the_same_as_the_item_changes_no_line(bool full)
    {
        var worn = Data.Items.Items.Select(i => i.Id).First(id => Directory
            .GetFiles(Path.Combine(_base.Search, "builds"))
            .Any(f => File.ReadAllText(f).Contains($"\"{id}\"", StringComparison.Ordinal)));
        var before = Files(TestPaths.GameData);

        var result = Run("same-" + full, new[] { AsItIs(worn) }, full ? Full : Quick);

        Assert.Equal(WhatIfMath.Same, result.Verdict);
        Assert.All(result.ByLine, l => Assert.Equal((0m, WhatIfMath.Same), (l.Change.Stages, l.Change.Verdict)));
        Assert.Empty(result.NewBuilds);
        Assert.False(result.BaseStale);
        Assert.False(result.Items.Single().New);
        Assert.Equal(before, Files(TestPaths.GameData));
    }

    [Fact]
    public void An_item_far_too_strong_is_warned_about_and_a_useless_one_is_wanted_by_nobody()
    {
        var strong = Ring(
            "test-too-strong", ("pAtk", 2000), ("mAtk", 2000), ("maxHp", 50000), ("armor", 500), ("magicResist", 500));
        var good = Run("strong", new[] { strong }, Quick with { MaxStage = 100 });

        Assert.Equal(WhatIfMath.Up, good.Verdict);
        Assert.Equal(good.Lines, good.Want);
        Assert.Contains(good.Warnings, w => w.StartsWith("สายส่วนใหญ่อยากใช้", StringComparison.Ordinal));
        Assert.True(good.Items.Single().New);

        var useless = Run(
            "useless", new[] { Ring("test-useless", ("maxHp", 1)) }, Quick with { MaxStage = 100 });

        Assert.Equal(0, useless.Want);
        Assert.Contains("ไม่มีสายไหนอยากใช้ชิ้นนี้", useless.Warnings);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_new_item_never_takes_from_a_line_what_it_had(bool full)
    {
        var result = Run(
            "harmless-" + full, new[] { Ring("test-harmless", ("maxHp", 1)) }, full ? Full : Quick);

        Assert.All(result.ByLine, l => Assert.True(l.Change.Stages >= 0, $"{l.Line} {l.Change.Stages}"));
    }

    [Fact]
    public void Several_drafts_are_tried_together_and_then_each_alone()
    {
        var result = Run(
            "two", new[] { Ring("test-a", ("pAtk", 800)), Ring("test-b", ("maxHp", 1)) }, Quick);

        Assert.Equal(new[] { "test-a", "test-b" }, result.Parts.Select(p => p.Item));
        Assert.Equal(0, result.Parts[1].Want);
        Assert.Equal(2, result.Items.Count);
    }

    [Fact]
    public void A_bad_draft_says_why_and_changes_nothing()
    {
        var bad = Ring("test-bad", ("maxHp", 5));
        var without = new ItemDraft(bad.Definition, Array.Empty<DraftNumber>());

        var error = Assert.Throws<GameDataException>(() => new WhatIfRun(TestPaths.GameData, Path.Combine(_base.Root, "bad"))
            .Execute(_base.Search, new[] { without }, Quick));

        Assert.Contains(error.Errors, e => e.ToString()!.Contains("base.maxHp", StringComparison.Ordinal));
        Assert.Throws<ArgumentException>(() => WhatIfRun.ReadDrafts("[]"));
    }

    [Fact]
    public void A_stopped_what_if_goes_on_to_the_same_result()
    {
        var drafts = new[] { Ring("test-stop", ("pAtk", 300)) };
        var whole = Run("whole", drafts, Full);

        var folder = Path.Combine(_base.Root, "stopped");
        using var stop = new CancellationTokenSource();
        Assert.Throws<OperationCanceledException>(() => new WhatIfRun(TestPaths.GameData, folder).Execute(
            _base.Search, drafts, Full,
            p =>
            {
                if (p.Step == "search")
                {
                    stop.Cancel();
                }
            },
            stop.Token));
        var again = Run("stopped", drafts, Full with { Threads = 3 });

        Assert.Equal(whole.Summary, again.Summary);
        Assert.Equal(whole.ByLine, again.ByLine);
        Assert.Equal(whole.NewBuilds.Select(b => b.Name), again.NewBuilds.Select(b => b.Name));
    }

    [Theory]
    [InlineData(new[] { 0, 0, 0 }, WhatIfMath.Same)]
    [InlineData(new[] { 4, 5, 4 }, WhatIfMath.Up)]
    [InlineData(new[] { -3, -3, -4 }, WhatIfMath.Down)]
    [InlineData(new[] { 1, -1, 0 }, WhatIfMath.Same)]
    [InlineData(new[] { 8, -1, 0 }, WhatIfMath.Unsure)]
    public void A_difference_inside_the_noise_is_not_called(int[] blocks, string verdict) =>
        Assert.Equal(verdict, WhatIfMath.Judge(blocks).Verdict);
}
