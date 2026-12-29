using System.Text.Json.Nodes;
using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Tests;

/// <summary>Loading item data, and saving what a build wears (task 31).</summary>
public class ItemDataTests
{
    [Fact]
    public void The_test_items_load()
    {
        var items = ItemFixtures.Game.Items;

        Assert.Equal(8, items.Slots.Count);
        Assert.Contains(items.Kinds, k => k.Id == "relic" && k.Rows == 3);
        Assert.Equal(10000, items.Tiers.Sum(t => t.ChanceBp));
        var staff = items.Find("test-staff")!;
        Assert.Equal(new[] { "int", "lvl", "proc", "vit", "dmg", "hp" }, staff.Rows.Select(r => r.Id));
        var proc = Assert.IsType<ItemTrigger>(staff.Rows[2].Effect);
        Assert.Equal("burning-hands", Assert.IsType<CastSkillEffect>(proc.Trigger.Effects[0]).Skill.Id);
        Assert.True(proc.Trigger.OncePerAction);
        Assert.True(proc.Trigger.IgnoresProc);
        Assert.Equal((500, 1000, 100), (staff.Rows[2].Min, staff.Rows[2].Max, staff.Rows[2].Step));
        var crown = Assert.IsType<SkillGrant>(items.Find("test-crown")!.Powers[0]);
        Assert.Empty(crown.Skill.Classes);
        Assert.DoesNotContain(ItemFixtures.Game.Skills, s => s.Id == "test-crows");
    }

    [Fact]
    public void Data_without_items_has_an_empty_catalog()
    {
        var game = GameData.Load(TestPaths.Data);

        Assert.Empty(game.Items.Items);
        Assert.Empty(game.ItemSkills);
    }

    // Each mistake names the file's id and field.
    [Theory]
    [InlineData("kind", "test-sword", "kind")]
    [InlineData("slot", "test-sword", "slot")]
    [InlineData("weapon", "test-sword", "weapon")]
    [InlineData("weaponOnHead", "test-tome", "weapon")]
    [InlineData("rowCount", "test-sword", "rows")]
    [InlineData("group", "test-sword", "group")]
    [InlineData("stat", "test-sword", "stat")]
    [InlineData("flat", "test-sword", "stat")]
    [InlineData("modifier", "test-sword", "stat")]
    [InlineData("filterNotTaken", "test-sword", "filter")]
    [InlineData("filterTag", "test-sword", "filter")]
    [InlineData("selectorSkill", "test-staff", "skill")]
    [InlineData("grant", "test-crown", "skill")]
    [InlineData("castUnknown", "test-echo", "skill")]
    [InlineData("castMobility", "test-echo", "skill")]
    [InlineData("whileBeforeFight", "test-sword", "while")]
    [InlineData("whileFixedFlat", "test-sword", "while")]
    [InlineData("whileEmpty", "test-belt", "while")]
    [InlineData("allowProc", "test-fifth", "allowProc")]
    [InlineData("event", "test-echo", "on")]
    [InlineData("rule", "four-head-0", "rule")]
    [InlineData("ruleParams", "four", "params")]
    [InlineData("piece", "two", "pieces")]
    [InlineData("bonusCount", "two", "bonuses")]
    [InlineData("tiers", "", "chanceBp")]
    [InlineData("duplicate", "test-sword", "")]
    [InlineData("copies", "test-triple", "count")]
    [InlineData("unknownField", "test-sword", "colour")]
    public void A_mistake_stops_the_load_and_says_where(string mistake, string id, string field)
    {
        var error = Assert.Throws<GameDataException>(() => ItemFixtures.Load(root => Break(root, mistake)));

        var wanted = mistake is "rule" ? "four" : id;
        Assert.Contains(error.Errors, e => e.Id.Contains(wanted) && e.Field.Contains(field));
    }

    private static void Break(string root, string mistake)
    {
        void Items(string id, Action<JsonObject> change) => ItemFixtures.Edit(
            root, "items/items.json", all => change(all.AsArray().Select(n => n!.AsObject()).First(i => (string)i["id"]! == id)));
        void Sets(string id, Action<JsonObject> change) => ItemFixtures.Edit(
            root, "items/sets.json", all => change(all.AsArray().Select(n => n!.AsObject()).First(i => (string)i["id"]! == id)));
        static JsonObject Effect(JsonObject item, int row) => item["rows"]![row]!["effect"]!.AsObject();
        static JsonObject Power(JsonObject item) => item["powers"]![0]!.AsObject();
        static JsonNode Parse(string json) => JsonNode.Parse(json)!;

        switch (mistake)
        {
            case "kind": Items("test-sword", i => i["kind"] = "nothing"); break;
            case "slot": Items("test-sword", i => i["slot"] = "nothing"); break;
            case "weapon": Items("test-sword", i => i["weapon"] = "nothing"); break;
            case "weaponOnHead": Items("test-tome", i => i["weapon"] = "test-blade"); break;
            case "rowCount": Items("test-sword", i => i["rows"]!.AsArray().Add(
                Parse("""{"id":"extra","group":"normal","effect":{"type":"capacity","value":1}}"""))); break;
            case "group": Items("test-sword", i => i["rows"]![0]!["group"] = "nothing"); break;
            case "stat": Items("test-sword", i => Effect(i, 0)["stat"] = "speed"); break;
            case "flat": Items("test-sword", i => i["base"]![0]!["stat"] = "mana"); break;
            case "modifier": Items("test-sword", i => i["base"]![1]!["stat"] = "speedBp"); break;
            case "filterNotTaken": Items("test-sword", i => i["base"]![1]!["filter"] = Parse("""{"all":["kind:spell"]}""")); break;
            case "filterTag": Items("test-sword", i => Effect(i, 4)["filter"] = Parse("""{"all":["element:plasma"]}""")); break;
            case "selectorSkill": Items("test-staff", i => Effect(i, 1)["skill"] = "nothing"); break;
            case "grant": Items("test-crown", i => Power(i)["skill"] = "fireball"); break;
            case "castUnknown": Items("test-echo", i => Power(i)["effects"]![0]!["skill"] = "nothing"); break;
            case "castMobility": Items("test-echo", i => Power(i)["effects"]![0]!["skill"] = "charge"); break;
            case "whileBeforeFight": Items("test-sword", i => Effect(i, 0)["while"] = Parse("""{"selfHpBelowBp":3000}""")); break;
            case "whileFixedFlat": Items("test-sword", i => i["base"]![0]!.AsObject()["stat"] = "maxHp");
                Items("test-sword", i => i["base"]![0]!["while"] = Parse("""{"selfHpBelowBp":3000}""")); break;
            case "whileEmpty": Items("test-belt", i => Power(i)["while"] = new JsonObject()); break;
            case "allowProc": Items("test-fifth", i => Power(i)["allowProc"] = true); break;
            case "event": Items("test-echo", i => Power(i)["on"] = "sneeze"); break;
            case "rule": Sets("four", s => s["bonuses"]![2]!["effects"]![0]!["rule"] = "nothing"); break;
            case "ruleParams": Sets("four", s => s["bonuses"]![1]!["effects"]![0]!["params"] = new JsonObject()); break;
            case "piece": Sets("two", s => s["pieces"]!.AsArray().Add("nothing")); break;
            case "bonusCount": Sets("two", s => s["bonuses"]![0]!["count"] = 5); break;
            case "tiers": ItemFixtures.Edit(root, "items/tiers.json", t => t.AsArray().RemoveAt(0)); break;
            case "duplicate": ItemFixtures.Edit(root, "items/items.json", all => all.AsArray().Add(all[0]!.DeepClone())); break;
            case "copies": Items("test-triple", i => Power(i)["patch"]!["copies"]!["count"] = 1); break;
            case "unknownField": Items("test-sword", i => i["colour"] = "red"); break;
            default: throw new ArgumentException(mistake);
        }
    }

    [Fact]
    public void A_build_keeps_what_it_wears_through_saving()
    {
        var build = new CharacterBuild(
            "worn", new[] { ClassId.Fighter }, Array.Empty<SkillLevel>(), Array.Empty<LoadoutEntry>())
        {
            Equipment = new Dictionary<string, ItemInstance>
            {
                ["weapon"] = new("a1", "test-sword")
                {
                    Tier = 2,
                    Base = new[] { 0, 9999 },
                    Rows = new[] { new ItemRowRoll("r0", 17), new ItemRowRoll("rare2", 9800) },
                },
                ["accessory:2"] = new("a2", "gone-item") { Rows = new[] { new ItemRowRoll("gone-row", 5) } },
            },
        };
        var json = BuildJson.Write(build).Replace("\"extras\": []", "\"extras\": [{\"source\":\"gem\",\"effect\":{\"type\":\"stat\",\"stat\":\"str\",\"value\":3}}]");

        var read = BuildJson.Read(json);

        Assert.Equal(BuildJson.Write(read), BuildJson.Write(BuildJson.Read(BuildJson.Write(read))));
        Assert.Equal(new[] { 0, 9999 }, read.Equipment["weapon"].Base);
        Assert.Equal(build.Equipment["weapon"].Rows, read.Equipment["weapon"].Rows);
        Assert.Equal("gone-item", read.Equipment["accessory:2"].DefId);
        var extra = read.Equipment["weapon"].Extras.Single();
        Assert.Equal(("gem", 3), (extra.Source, extra.Effect.Value));
    }

    [Fact]
    public void A_build_with_nothing_worn_is_written_as_before()
    {
        var build = new CharacterBuild(
            "bare", new[] { ClassId.Fighter }, Array.Empty<SkillLevel>(), Array.Empty<LoadoutEntry>());

        Assert.DoesNotContain("equipment", BuildJson.Write(build));
        Assert.Empty(BuildJson.Read(BuildJson.Write(build)).Equipment);
    }
}
