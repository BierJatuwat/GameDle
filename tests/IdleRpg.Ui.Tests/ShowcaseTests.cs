using System.Text.Json;
using System.Text.Json.Nodes;
using IdleRpg.Core;
using IdleRpg.Data;
using IdleRpg.Web;

namespace IdleRpg.Tests;

/// <summary>The fights under "ตัวอย่างเอฟเฟกต์" on the replay page (task 37), with the data the game ships.</summary>
public sealed class ShowcaseTests : IDisposable
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private static readonly GameData Game = GameData.Load(TestPaths.GameData);

    private static readonly BattleService Battles = new(Game, Array.Empty<NamedBuild>());

    private static readonly IReadOnlyList<JsonNode> Fights =
        Read("src", "IdleRpg.Web", "wwwroot", "showcase.json")["fights"]!.AsArray().Select(f => f!).ToList();

    private readonly string _directory = Directory.CreateTempSubdirectory("showcase").FullName;

    public void Dispose() => Directory.Delete(_directory, true);

    public static TheoryData<string> Ids => new(Fights.Select(f => (string)f["id"]!));

    private static JsonNode Read(params string[] path) =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(path.Prepend(TestPaths.Root).ToArray())))!;

    private static IEnumerable<string> Skills(JsonNode fight) => fight["skills"]!.AsArray().Select(s => (string)s!);

    // The same way the page asks: a build of its own, or a fight that brings its enemies.
    private BattleResponse Fight(JsonNode fight, out string? problem)
    {
        if (fight["play"] is { } play)
        {
            var master = new GmService(Game, Battles, new ContentStore(_directory, Game));
            return master.Play(play.Deserialize<PlayRequest>(Web)!, out problem)?.Replay!;
        }

        var custom = JsonDocument.Parse(fight["custom"]!.ToJsonString()).RootElement.Clone();
        return Battles.Run(
            new BattleRequest(null, (int)fight["stage"]!, (string)fight["preset"]!, (long)fight["seed"]!, custom), out problem)!;
    }

    [Theory]
    [MemberData(nameof(Ids))]
    public void Every_skill_a_sample_promises_goes_off_as_it_is_set(string id)
    {
        var fight = Fights.Single(f => (string)f["id"]! == id);
        var response = Fight(fight, out var problem);
        Assert.Null(problem);

        var party = response.Events.Where(e => (string)e["type"]! == "spawn" && (string)e["side"]! == "player")
            .Select(e => (int)e["unitId"]!).ToHashSet();
        var used = response.Events.Where(e => (string)e["type"]! is "cast" or "mobility" && party.Contains((int)e["unitId"]!))
            .Select(e => (string)e["skillId"]!).ToHashSet();
        Assert.All(Skills(fight), skill => Assert.Contains(skill, used));

        // What items and sets are to send out in it (task 39).
        var sent = response.Events.Where(e => (string)e["type"]! == "autoCast" && party.Contains((int)e["unitId"]!))
            .Select(e => (string)e["skillId"]!).ToHashSet();
        var acts = fight["acts"]?.AsArray().Select(a => (string)a!).ToList() ?? new List<string>();
        Assert.All(acts, act => Assert.Contains(act, sent));
        Assert.True(Skills(fight).Any() || acts.Count > 0);
    }

    [Fact]
    public void Together_they_show_every_skill_with_an_effect_of_its_own_and_every_class()
    {
        var scripted = Read("client", "public", "skill-scripts.json")["skills"]!.AsObject().Select(s => s.Key);
        var shown = Fights.SelectMany(Skills).ToHashSet();
        Assert.All(scripted, skill => Assert.Contains(skill, shown));

        var single = Fights.Where(f => f["custom"] is not null).Select(f => f["custom"]!).ToList();
        var classes = single.Select(c => (string)c["classHistory"]![0]!).ToHashSet();
        Assert.All(Game.ClassStats.Order.Select(c => c.Name), name => Assert.Contains(name, classes));
        Assert.Contains(single, c => (string)c["classHistory"]![0]! == "Fighter" && (string?)c["weapon"] == "bow");
    }
}
