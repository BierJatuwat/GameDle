using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using IdleRpg.Data;
using IdleRpg.Web;

namespace IdleRpg.Tests;

/// <summary>
/// The game's data with made-up content laid over it (tests/fixtures/looks-content): two enemies, one with no
/// looks, a group of them, a companion and a weapon with no looks, and an item. None of it is in data/.
/// </summary>
internal sealed class WithMadeUpContent : IDisposable
{
    public string Folder { get; } = Directory.CreateTempSubdirectory("looks").FullName;

    public WithMadeUpContent(string? into = null)
    {
        if (into != null)
        {
            Folder = into;
        }

        foreach (var file in Directory.GetFiles(TestPaths.GameData, "*", SearchOption.AllDirectories))
        {
            var to = Path.Combine(Folder, Path.GetRelativePath(TestPaths.GameData, file));
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(file, to, overwrite: true);
        }

        var made = Path.Combine(TestPaths.Root, "tests", "fixtures", "looks-content");
        foreach (var file in Directory.GetFiles(made, "*", SearchOption.AllDirectories))
        {
            var to = Path.Combine(Folder, Path.GetRelativePath(made, file));
            if (file.EndsWith(".csv", StringComparison.Ordinal))
            {
                var had = File.ReadAllText(to).TrimEnd();
                File.WriteAllText(to, had + "\n" + string.Join("\n", File.ReadAllLines(file).Skip(1)) + "\n");
                continue;
            }

            var whole = JsonNode.Parse(File.ReadAllText(to))!;
            Add(whole, JsonNode.Parse(File.ReadAllText(file))!);
            File.WriteAllText(to, whole.ToJsonString());
        }
    }

    // Lists gain what is added; objects gain the fields, going down into those both have.
    private static void Add(JsonNode to, JsonNode more)
    {
        if (to is JsonArray list)
        {
            foreach (var entry in more.AsArray())
            {
                list.Add(entry!.DeepClone());
            }

            return;
        }

        var into = to.AsObject();
        foreach (var (key, value) in more.AsObject())
        {
            if (into[key] is { } had && had is JsonObject or JsonArray)
            {
                Add(had, value!);
            }
            else
            {
                into[key] = value!.DeepClone();
            }
        }
    }

    public void Dispose() => Directory.Delete(Folder, true);
}

/// <summary>Task 48: how things are drawn comes from data, and whatever the data gains is shown without new code.</summary>
public sealed class LooksTests
{
    private static readonly GameData Game = GameData.Load(TestPaths.GameData);

    private static JsonObject LooksOf(string folder) =>
        Looks.Of(GameData.Load(folder), new FileContentSource(folder));

    private static List<string> Missing(JsonObject looks) =>
        looks["missing"]!.AsArray().Select(m => $"{m!["kind"]} {m["id"]}").ToList();

    [Fact]
    public void Everything_the_game_ships_has_its_looks()
    {
        var looks = LooksOf(TestPaths.GameData);

        Assert.Null((string?)looks["problem"]);
        Assert.Empty(Missing(looks));
        Assert.Equal(Game.Enemies.Count, looks["enemies"]!.AsObject().Count);
        // What was on the pages before is what the file says now.
        Assert.Equal("Grunt", (string?)looks["enemies"]!["grunt"]!["label"]);
        Assert.Equal("ประชิด ตีตัวใกล้สุด", (string?)looks["enemies"]!["grunt"]!["about"]);
        Assert.True((bool)looks["enemies"]!["brute"]!["boss"]!);
        Assert.Equal(new[] { "mend" }, looks["friendlySkills"]!.AsArray().Select(s => (string)s!));
        Assert.True((bool)looks["weapons"]!["bow"]!["arrows"]!);
        Assert.Equal(
            new[] { 1, 2, 3, 4, 5 },
            new[] { "Fighter", "Rogue", "Sorcerer", "Cleric", "Bard" }.Select(c => (int)looks["classes"]![c]!["chart"]!));
    }

    [Fact]
    public void What_the_data_gains_is_shown_and_what_has_no_looks_gets_the_same_ones_every_time()
    {
        using var made = new WithMadeUpContent();
        var looks = LooksOf(made.Folder);

        Assert.Equal(
            new[] { "enemy test-wisp", "companion test-golem", "weapon test-glaive" }, Missing(looks));
        var wisp = looks["enemies"]!["test-wisp"]!;
        Assert.Equal("Test Wisp", (string?)wisp["label"]);
        Assert.False(string.IsNullOrEmpty((string?)wisp["shape"]));
        Assert.StartsWith("#", (string?)wisp["fill"]);
        Assert.Equal("◈", (string?)looks["enemies"]!["test-slime"]!["mark"]);
        Assert.Equal("กลุ่มทดสอบจากข้อมูลจำลอง", (string?)looks["groups"]!["test-nest"]!["hint"]);
        Assert.Equal("Test Golem", (string?)looks["companions"]!["test-golem"]!["name"]);
        Assert.Equal("slice", (string?)looks["weapons"]!["test-glaive"]!["attack"]);
        Assert.Contains("test-glaive-item", looks["known"]!["items"]!.AsArray().Select(i => (string)i!));
        Assert.Equal(looks.ToJsonString(), LooksOf(made.Folder).ToJsonString());
    }

    [Fact]
    public void The_pages_of_building_items_and_the_game_master_list_it_and_it_can_be_fought()
    {
        using var made = new WithMadeUpContent();
        var live = new LiveGame(made.Folder, Path.Combine(made.Folder, "content", "stages"));
        var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        string Said(object value) => JsonSerializer.Serialize(value, web);

        var editor = Said(((Microsoft.AspNetCore.Http.IValueHttpResult)new Editor(live.Now.Data).Data()).Value!);
        Assert.Contains("\"test-golem\"", editor);
        Assert.Contains("\"test-glaive\"", editor);
        Assert.Contains("test-glaive-item", Said(live.Now.Battles.Items.All()));
        Assert.Contains("test-wisp", Said(live.Now.Master.Enemies()));
        Assert.Contains(live.Now.Data.Stage.Presets, p => p.Id == "test-nest");

        var build = JsonDocument.Parse("""
            {"formatVersion":1,"name":"t","classHistory":["Fighter","Fighter","Fighter","Fighter","Fighter"],
             "currentJobLevel":1,"characterLevel":100,"weapon":"test-glaive","skills":[],"loadout":[],
             "companion":{"type":"test-golem","skills":[]}}
            """).RootElement;
        var fight = live.Now.Battles.Run(new BattleRequest(null, 3, "test-nest", 1, build), out var problem);

        Assert.Null(problem);
        var drawn = fight!.Units.Values.Select(u => u.Ref ?? u.Weapon).ToList();
        Assert.Contains("test-slime", drawn);
        Assert.Contains("test-wisp", drawn);
        Assert.Contains("test-golem", drawn);
        Assert.Contains("test-glaive", drawn);
    }

    [Fact]
    public void Changing_how_things_look_leaves_balance_results_as_they_are()
    {
        using var made = new WithMadeUpContent();
        var before = ContentVersion.Of(new FileContentSource(made.Folder));
        var file = Path.Combine(made.Folder, "definitions", "looks", "looks.json");

        File.WriteAllText(file, File.ReadAllText(file).Replace("◈", "◆"));
        Assert.Equal(before, ContentVersion.Of(new FileContentSource(made.Folder)));

        var enemies = Path.Combine(made.Folder, "balance", "stages", "enemies.csv");
        File.WriteAllText(enemies, File.ReadAllText(enemies).Replace("grunt,baseHp,190", "grunt,baseHp,191"));
        Assert.NotEqual(before, ContentVersion.Of(new FileContentSource(made.Folder)));
    }

    [Fact]
    public void A_file_of_looks_that_cannot_be_read_is_told_of_and_everything_is_still_drawn()
    {
        using var made = new WithMadeUpContent();
        File.WriteAllText(Path.Combine(made.Folder, "definitions", "looks", "looks.json"), "{ not json");

        var looks = LooksOf(made.Folder);

        Assert.Contains("looks.json", (string?)looks["problem"]);
        Assert.Equal(GameData.Load(made.Folder).Enemies.Count, looks["enemies"]!.AsObject().Count);
        Assert.Contains("enemy grunt", Missing(looks));
    }

    /// <summary>
    /// Set LOOKS_FIXTURE_OUT to a folder to have the game with the made-up content written there, to look at it
    /// in a browser: dotnet run --project src/IdleRpg.Web -- --gm --content that-folder/content/stages
    /// </summary>
    [Fact]
    public void The_made_up_game_can_be_written_out()
    {
        if (Environment.GetEnvironmentVariable("LOOKS_FIXTURE_OUT") is { Length: > 0 } folder)
        {
            _ = new WithMadeUpContent(folder);
        }
    }

    // Where an id is written though it is not the thing of the game that is meant, or cannot be done without.
    private static readonly (string File, string[] Ids, string Why)[] Allowed =
    {
        ("src/IdleRpg.Web/wwwroot/enemies.js", new[] { "dagger" }, "the name of a shape the page draws"),
        ("client/src/scene/models.ts", new[] { "bow", "spear", "hammer", "scepter" }, "names of shapes the page builds itself"),
        ("client/src/scene/shapes.ts", new[] { "bow", "spear", "hammer", "scepter" }, "names of shapes the page builds itself"),
        ("src/IdleRpg.Web/FightLooks.cs", new[] { "single" }, "a tag of how a skill spreads, not the group of that name"),
        ("src/IdleRpg.Web/TagText.cs", new[] { "single" }, "a tag of how a skill spreads, not the group of that name"),
        ("src/IdleRpg.Web/ItemDemo.cs", new[] { "grunt", "brute" }, "who a made-to-work fight is fought against; one that is gone is passed over"),
        ("src/IdleRpg.Web/SkillDemo.cs", new[] { "grunt", "archer", "brute" }, "who a made-to-work fight is fought against; one that is gone is passed over"),
    };

    [Fact]
    public void No_code_of_the_pages_names_an_enemy_a_group_a_companion_a_weapon_or_an_item()
    {
        var ids = Game.Enemies.Select(e => e.Id)
            .Concat(Game.Stage.Presets.Select(p => p.Id))
            .Concat(Game.Companions.Types.Select(t => t.Id))
            .Concat(Game.Weapons.Select(w => w.Id))
            .Concat(Game.Items.Items.Select(i => i.Id))
            .Concat(Game.ClassStats.Order.Select(c => c.Name))
            .Distinct()
            .Select(Regex.Escape)
            .ToList();
        var any = string.Join("|", ids);
        // Written as a word of its own in quotes, or as the name of a field.
        var named = new Regex($@"(['""`])({any})\1|(?:^|[{{,])\s*({any})\s*:", RegexOptions.Multiline);

        var web = Path.Combine(TestPaths.Root, "src", "IdleRpg.Web");
        var files = Directory.GetFiles(Path.Combine(web, "wwwroot"), "*")
            .Where(f => f.EndsWith(".js") || f.EndsWith(".html"))
            .Concat(Directory.GetFiles(Path.Combine(TestPaths.Root, "client", "src"), "*", SearchOption.AllDirectories)
                .Where(f => f.EndsWith(".ts") || f.EndsWith(".html")))
            .Concat(Directory.GetFiles(web, "*.cs", SearchOption.AllDirectories)
                .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)
                    && !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar)));
        var found = new List<string>();
        foreach (var file in files)
        {
            var name = Path.GetRelativePath(TestPaths.Root, file).Replace('\\', '/');
            var allowed = Allowed.Where(a => a.File == name).SelectMany(a => a.Ids).ToHashSet();
            var hits = named.Matches(File.ReadAllText(file))
                .Select(m => m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Value)
                .Where(id => !allowed.Contains(id))
                .Distinct()
                .ToList();
            if (hits.Count > 0)
            {
                found.Add($"{name}: {string.Join(", ", hits)}");
            }
        }

        Assert.Empty(found);
        Assert.All(Allowed, a => Assert.False(string.IsNullOrWhiteSpace(a.Why)));
    }
}
