using System.Text.Json;
using IdleRpg.Core;
using IdleRpg.Data;
using IdleRpg.Web;

namespace IdleRpg.Tests;

/// <summary>What the 3D page is told besides the event log (task 35).</summary>
public sealed class FightLooksTests
{
    private static readonly GameData Game = GameData.Load(TestPaths.GameData);

    private static readonly BattleService Battles = new(Game, Array.Empty<NamedBuild>());

    private static ItemInstance Piece(string id)
    {
        var item = Game.Items.Items.Single(i => i.Id == id);
        return new ItemInstance(id, id)
        {
            Tier = item.Rows.Count,
            Base = item.Base.Select(_ => 99).ToArray(),
            Rows = item.Rows.Select(r => new ItemRowRoll(r.Id, 99)).ToArray(),
        };
    }

    private static StatAllocation Needed(IEnumerable<string> items)
    {
        var asked = items.SelectMany(id => Game.Items.Items.Single(i => i.Id == id).Requires).ToList();
        int Of(StatId stat) => asked.Where(a => a.Key == stat).Select(a => a.Value).DefaultIfEmpty(0).Max();
        return new StatAllocation(
            Of(StatId.Str), Of(StatId.Agi), Of(StatId.Vit), Of(StatId.Int), Of(StatId.Dex), Of(StatId.Luk));
    }

    private static CharacterBuild Build(
        string name, IEnumerable<ClassId> classes, IEnumerable<SkillLevel>? skills = null,
        IEnumerable<string>? loadout = null, params (string Slot, string Item)[] worn) =>
        new(name, classes.ToList(), (skills ?? Array.Empty<SkillLevel>()).ToList(),
            (loadout ?? Array.Empty<string>()).Select(id => new LoadoutEntry(id)).ToList())
        {
            CharacterLevel = 100,
            // Just what the pieces ask for, so that the points are enough.
            Stats = Needed(worn.Select(w => w.Item)),
            Equipment = worn.ToDictionary(w => w.Slot, w => Piece(w.Item)),
        };

    private static PartyMember Member(CharacterBuild build, int col, int row = 1) =>
        new(null, col, row, JsonDocument.Parse(BuildJson.Write(build)).RootElement.Clone());

    private static BattleResponse Fight(Encounter encounter, ulong seed, params PartyMember[] members)
    {
        var party = Battles.Party(members, out var fielded, out var problem);
        Assert.Null(problem);
        var input = new StageFactory(Game.Stage, Game.Enemies, Game.ClassStats.Common, Game.Combat)
            .CreateEncounter(encounter, 1, party!, seed);
        return Battles.Respond(input, BattleEngine.Run(input), fielded!);
    }

    private static Encounter Waves(params string[] enemies) => new(
        1, "t", "t", "", enemies.Select(e => new EncounterWave(0, new[] { new EncounterEnemy(e, 1) })).ToList());

    private static IEnumerable<ClassId> Levels(params (ClassId Class, int Count)[] taken) =>
        taken.SelectMany(t => Enumerable.Repeat(t.Class, t.Count));

    [Fact]
    public void Every_unit_is_told_apart_with_its_weapons()
    {
        var swords = Build(
            "a", Levels((ClassId.Rogue, 4), (ClassId.Fighter, 4)), new[] { new SkillLevel("light-feet", 2), new SkillLevel("twin-fangs", 1) }, null,
            ("weapon", "veteran-sword"), ("offhand", "viper-fang-dagger"));
        var archer = Build("b", Levels((ClassId.Fighter, 1), (ClassId.Sorcerer, 3)), null, null, ("weapon", "hunter-bow"));

        var response = Fight(Waves("grunt", "archer"), 1, Member(swords, 2), Member(archer, 4));

        // Equal levels: the class taken first. No weapon of its own: none.
        Assert.Equal(new UnitLook("character", "Rogue", null, "sword", "dagger"), response.Units[1]);
        Assert.Equal(new UnitLook("character", "Sorcerer", null, "bow", null), response.Units[2]);
        Assert.Equal(new UnitLook("enemy", null, "grunt", null, null), response.Units[3]);
        // The second wave's enemy is there too.
        Assert.Equal(new UnitLook("enemy", null, "archer", null, null), response.Units[4]);
    }

    [Fact]
    public void A_companion_is_listed_after_the_characters()
    {
        var companion = Game.Companions.Types[0];
        var build = Build("a", Levels((ClassId.Fighter, 3))) with
        {
            Companion = new CompanionChoice(companion.Id, Array.Empty<string>()),
        };

        var response = Fight(Waves("grunt"), 1, Member(build, 3));

        Assert.Equal("character", response.Units[1].Kind);
        Assert.Null(response.Units[1].Weapon);
        Assert.Equal(new UnitLook("companion", null, companion.Id, null, null), response.Units[2]);
        Assert.Equal("grunt", response.Units[3].Ref);
    }

    [Fact]
    public void Every_source_that_appears_has_its_tags()
    {
        var build = Build(
            "a", Levels((ClassId.Sorcerer, 5)),
            new[]
            {
                new SkillLevel("burning-hands", 3), new SkillLevel("scorching-ray", 3), new SkillLevel("fireball", 3),
            },
            new[] { "fireball" });

        var response = Fight(Waves("grunt", "shaman"), 3, Member(build, 3));

        var named = response.Events
            .Select(e => (string?)e["skillId"] ?? (string?)e["sourceId"])
            .OfType<string>()
            .Distinct();
        Assert.All(named, id => Assert.Contains(id, response.Looks.Keys));
        Assert.Contains("fire", response.Looks["fireball"].Element);
        Assert.Contains("multi", response.Looks["fireball"].Spread);
        Assert.Contains("ranged", response.Looks["fireball"].Reach);
    }

    [Fact]
    public void A_skill_cast_by_an_item_is_listed_under_the_item()
    {
        // Any shipped item that casts on its own will do; seeds are tried until one of them does.
        var casting = Game.Items.Items
            .Where(i => i.Rows.Any(r => Casts(r.Effect)) || i.Powers.Any(Casts))
            .ToList();
        Assert.NotEmpty(casting);

        var found = casting.SelectMany(item => Enumerable.Range(1, 8).Select(seed =>
        {
            var slot = item.Slot == "accessory" ? "accessory1" : item.Slot;
            var build = Build("a", Levels((ClassId.Fighter, 5)), null, null, (slot, item.Id));
            if (Wearing.Of(Game.Items, build, Game.Skills).Problems.Count > 0)
            {
                return ((string Id, SourceLook Look)?)null;
            }

            var response = Fight(Waves("brute", "grunt", "grunt"), (ulong)seed, Member(build, 3));
            var id = response.Looks.Keys.FirstOrDefault(k => k.StartsWith("item:") && k.Contains('/'));
            return id is null ? null : (id, response.Looks[id]);
        })).FirstOrDefault(x => x is not null);

        Assert.NotNull(found);
        Assert.NotEmpty(found.Value.Look.Kind.Concat(found.Value.Look.Element));
    }

    [Fact]
    public void Two_who_use_one_skill_with_different_weapons_each_have_their_own_pose()
    {
        var learned = new List<SkillLevel>();
        Learn("earthshaker", learned);
        var classes = Enumerable.Repeat(ClassId.Fighter, Game.Combat.Progression.MaxClassLevel);
        var sword = Build("a", classes, learned, new[] { "earthshaker" }, ("weapon", "veteran-sword"));
        var bow = Build("b", classes, learned, new[] { "earthshaker" }, ("weapon", "hunter-bow"));

        // Where each stands decides whether anything is in line with it: places and seeds are tried until
        // both get to use it.
        var poses = (
            from seed in Enumerable.Range(1, 6)
            from first in new[] { 1, 3 }
            from second in new[] { 0, 2, 4, 5, 6 }
            where first != second
            let fight = Fight(
                Waves("brute", "brute", "brute", "grunt", "grunt", "grunt"), (ulong)seed,
                Member(sword, first, 3), Member(bow, second, 3))
            where fight.Looks.TryGetValue("earthshaker", out var look) && look.Poses.Count == 2
            select fight.Looks["earthshaker"].Poses).First();

        Assert.Equal("melee", poses[1]);
        Assert.Equal("ranged", poses[2]);
    }

    // The skill and whatever it asks for first, each at the level asked. None of these asks for "any one of".
    private static void Learn(string id, List<SkillLevel> learned, int level = 1)
    {
        var had = learned.FindIndex(l => l.SkillId == id);
        if (had >= 0 && learned[had].Level >= level)
        {
            return;
        }

        if (had >= 0)
        {
            learned.RemoveAt(had);
        }

        foreach (var required in Game.Skills.Single(s => s.Id == id).Classes.Single(c => c.Class == ClassId.Fighter).Requires)
        {
            Learn(required.SkillId!, learned, required.Level);
        }

        learned.Add(new SkillLevel(id, level));
    }

    private static bool Casts(ItemEffect effect) =>
        effect is ItemTrigger item && item.Trigger.Effects.Any(e => e is CastSkillEffect);

    // Task 37: one name for each skill of a fight is not enough when two hold different weapons.
    [Fact]
    public void Two_who_use_one_skill_with_different_weapons_each_have_its_name()
    {
        CharacterBuild Rainer(string name, string? weapon) => Build(
            name, Enumerable.Repeat(ClassId.Fighter, 5),
            new[] { new SkillLevel("power-strike", 3), new SkillLevel("piercing-shot", 3), new SkillLevel("arrow-rain", 1) },
            new[] { "arrow-rain" }) with { Weapon = weapon };

        var response = Fight(Waves("grunt"), 1, Member(Rainer("a", null), 2), Member(Rainer("b", "bow"), 4));

        var characters = response.Units.Where(u => u.Value.Kind == "character").Select(u => u.Key).Order().ToList();
        Assert.Equal(characters, response.FormNamesByUnit.Keys.Order());
        Assert.Equal("Blade Flurry", response.FormNamesByUnit[characters[0]]["arrow-rain"]);
        // Its own name with the weapon it was made for.
        Assert.False(response.FormNamesByUnit[characters[1]].ContainsKey("arrow-rain"));
        Assert.Equal("Blade Flurry", response.FormNames["arrow-rain"]);
    }

    // Task 39: where a spark is put, and whose name is over a skill that goes out again.
    [Fact]
    public void What_each_wears_is_told_with_the_item_that_repeats_a_skill()
    {
        var plain = Build("a", Levels((ClassId.Fighter, 5)), null, null, ("weapon", "veteran-sword"), ("accessory:1", "ember-ring"));
        var staff = Build(
            "b", Levels((ClassId.Sorcerer, 5)), new[] { new SkillLevel("burning-hands", 3), new SkillLevel("scorching-ray", 3), new SkillLevel("fireball", 3) },
            new[] { "fireball" }, ("weapon", "triple-flame-staff"));

        // Items work by chance: the first seed in which the sword or the ring does.
        var response = Enumerable.Range(1, 20)
            .Select(seed => Fight(Waves("brute", "brute", "brute", "brute"), (ulong)seed, Member(plain, 2), Member(staff, 4)))
            .First(r => r.Events.Any(e => (string)e["type"]! == "autoCast" && (string)e["reason"]! == "item"));

        Assert.Equal("weapon", response.Gear[1].Worn["item:veteran-sword"]);
        Assert.Equal("accessory", response.Gear[1].Worn["item:ember-ring"]);
        Assert.Empty(response.Gear[1].Copies);
        Assert.Equal("item:triple-flame-staff", response.Gear[2].Copies["fireball"]);

        // What an item sent out is counted under the item, once for each time.
        var sent = response.Events.Where(e => (string)e["type"]! == "autoCast" && (string)e["reason"]! == "item")
            .GroupBy(e => (string)e["skillId"]!).ToList();
        Assert.NotEmpty(sent);
        Assert.All(sent, s => Assert.Equal(s.Count(), response.Summary.Dealt.Single(x => x.Source == s.Key).Uses));
        Assert.All(sent, s => Assert.Contains(s.Key, response.Looks.Keys));
    }

    [Fact]
    public void A_companion_that_comes_back_is_still_the_same_companion()
    {
        // Nothing but its class, so that the companion surely falls and there is time for it to return.
        var frail = JsonDocument.Parse(BuildJson.Write(new CharacterBuild(
            "frail", new List<ClassId> { ClassId.Sorcerer }, new List<SkillLevel>(), new List<LoadoutEntry>())
        {
            Companion = new CompanionChoice("guardian", new[] { "roar" }),
        })).RootElement;
        var returned = 0;
        for (var seed = 1; seed <= 10; seed++)
        {
            var response = Battles.Run(new BattleRequest(null, 8, "swarm", seed, frail), out var problem);

            Assert.Null(problem);
            var spawns = response!.Events.Where(e => (string?)e["type"] == "spawn").ToList();
            var firsts = spawns.GroupBy(e => (int)e["unitId"]!).Select(g => g.First()).ToList();
            returned += spawns.Count - firsts.Count;
            foreach (var first in firsts)
            {
                var kind = response.Units[(int)first["unitId"]!].Kind;
                Assert.Equal((string?)first["side"] == "enemy", kind == "enemy");
                Assert.NotEqual("summon", kind);
            }

            Assert.Single(response.Units.Values, u => u.Kind == "companion");
        }

        Assert.True(returned > 0, "No companion came back, so nothing was tried.");
    }

    [Fact]
    public void A_skill_tells_how_long_its_mark_stays_and_how_far_its_blow_grows()
    {
        var build = JsonDocument.Parse(BuildJson.Write(new CharacterBuild(
            "striker", new List<ClassId> { ClassId.Fighter }, new List<SkillLevel>(), new List<LoadoutEntry>())
        {
            Companion = new CompanionChoice("striker", new[] { "gnaw", "rend-armor" }),
        })).RootElement;

        var response = Battles.Run(new BattleRequest(null, 3, "single", 4, build), out var problem);

        Assert.Null(problem);
        Assert.Equal(4, response!.Looks["gnaw"].MaxStacks);
        Assert.Null(response.Looks["gnaw"].LastsMs);
        Assert.Equal(4000, response.Looks["rend-armor"].LastsMs);
        Assert.Null(response.Looks["rend-armor"].MaxStacks);
    }
}
