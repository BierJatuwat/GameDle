using IdleRpg.Core;
using IdleRpg.Data;
using IdleRpg.Web;
using Xunit.Abstractions;

namespace IdleRpg.Tests;

/// <summary>The fights made up for looking at what an item does (task 39), with the items the game ships.</summary>
public sealed class ItemDemoTests
{
    private static readonly GameData Game = GameData.Load(TestPaths.GameData);

    private static readonly ItemDemo Demo = new(Game, new BattleService(Game, Array.Empty<NamedBuild>()));

    private readonly ITestOutputHelper _output;

    public ItemDemoTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public void Every_item_that_does_something_is_seen_doing_it()
    {
        var problems = new List<string>();
        foreach (var item in Demo.Items.Where(i => i.Problem is null))
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var shown = Demo.Run(item.Id, out var problem);
            if (shown is null)
            {
                problems.Add($"{item.Id}: {problem}");
                continue;
            }

            var times = shown.Replay.Events.Count(e =>
                (int?)e["unitId"] == shown.CasterId && ((string?)e["skillId"] ?? (string?)e["sourceId"]) == shown.Source
                && (string)e["type"]! is "autoCast" or "cast" or "heal");
            _output.WriteLine($"{item.Id}: {shown.Source} at {shown.AtMs}, {times} times, {watch.ElapsedMilliseconds} ms");
            Assert.True(times > 0, item.Id);
        }

        Assert.Empty(problems);
    }

    [Fact]
    public void The_rest_are_listed_with_the_reason()
    {
        var silent = Demo.Items.Where(i => i.Problem is not null).ToList();
        _output.WriteLine(string.Join(", ", silent.Select(i => i.Id)));

        // Whatever sends out a skill or goes off by itself is not among them.
        Assert.All(silent, i => Assert.DoesNotContain(
            Game.Items.Find(i.Id)!.Rows, r => r.Effect is ItemTrigger));
        Assert.All(silent, i => Assert.Null(Demo.Run(i.Id, out var problem)));
        Assert.Contains(silent, i => i.Id == "stone-heart");
    }
}
