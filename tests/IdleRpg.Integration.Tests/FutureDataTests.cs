using System.Text.Json.Nodes;
using IdleRpg.Core;
using IdleRpg.Data;
using static IdleRpg.Tests.BattleSetup;

namespace IdleRpg.Tests;

/// <summary>
/// Data that does not ship, laid over the test data: each kind of thing to come must load and fight
/// with no change to the code (task 30).
/// </summary>
public class FutureDataTests
{
    private static readonly GameData Game = Load();

    private static TagRegistry Tags => Game.Combat.Tags;

    private static GameData Load(string? broken = null)
    {
        var future = Path.Combine(TestPaths.Root, "tests", "fixtures", "future");
        var root = Directory.CreateTempSubdirectory("idlerpg-future").FullName;
        try
        {
            foreach (var source in new[] { TestPaths.Data, future })
            {
                foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
                {
                    var target = Path.Combine(root, Path.GetRelativePath(source, file));
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.Copy(file, target, true);
                }
            }

            var registry = Path.Combine(root, "definitions", "shared", "tags.json");
            var tags = JsonNode.Parse(File.ReadAllText(registry))!;
            var list = tags as JsonArray ?? tags["tags"]!.AsArray();
            foreach (var added in JsonNode.Parse(File.ReadAllText(Path.Combine(root, "tags.add.json")))!.AsArray())
            {
                list.Add(added!.DeepClone());
            }

            File.WriteAllText(registry, tags.ToJsonString());
            if (broken != null)
            {
                var skills = Path.Combine(root, "definitions", "character", "skills", "future.json");
                File.WriteAllText(skills, File.ReadAllText(skills).Replace("\"damageTaken\"", $"\"{broken}\""));
            }

            return GameData.Load(root);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    private static (IReadOnlyList<BattleEvent> Log, List<Occurrence> Heard) Fight(ClassId classId, params string[] skills)
    {
        var factory = new UnitFactory(
            Game.Skills, Game.ClassStats, Game.ClassTiers, Game.Combat, new BaseStatCalculator(Game.ClassStats));
        var build = new CharacterBuild(
            "future", new[] { classId }, skills.Select(s => new SkillLevel(s, 1)).ToList(),
            skills.Where(s => Game.Skills.Single(k => k.Id == s).Kind == SkillKind.Active)
                .Select(s => new LoadoutEntry(s)).ToList());
        var spec = factory.Create(build, At(3, 3));
        var hero = spec with
        {
            Behavior = Behavior.Frontline,
            Stats = spec.Stats with
            {
                PAtk = 100, MAtk = 100, AccuracyBp = 10000, EvasionBp = 0, MaxHp = 1000, AttackRange = 1,
            },
        };
        var enemy = Enemy(At(3, 3).Offset(1, 1), Stats(hp: 100_000, atk: 20, range: 1, intervalMs: 1000));
        var heard = new List<Occurrence>();
        var log = BattleEngine.Run(Input(new[] { hero, enemy }) with { Config = Game.Combat, Observer = heard.Add })
            .Events;
        return (log, heard);
    }

    [Fact]
    public void An_unknown_event_fails_to_load_and_says_where()
    {
        var failure = Assert.Throws<GameDataException>(() => Load("damageSniffed"));

        Assert.Contains("future-blood-rage", failure.Message);
        Assert.Contains("damageSniffed", failure.Message);
    }

    [Fact]
    public void One_skill_may_deal_two_damages_of_two_elements()
    {
        var (log, _) = Fight(ClassId.Cleric, "future-holy-strike");

        var hits = log.OfType<DamageEvent>().Where(h => h.SourceId == "future-holy-strike").Take(2).ToList();
        Assert.True(Tags.Has(hits[0].Tags, "element", "untyped") && Tags.Has(hits[0].Tags, "kind", "physical"));
        Assert.True(Tags.Has(hits[1].Tags, "element", "radiant") && !Tags.Has(hits[1].Tags, "element", "untyped"));
    }

    [Fact]
    public void A_new_element_is_data()
    {
        var (log, _) = Fight(ClassId.Cleric, "future-earth-lance");

        var hit = log.OfType<DamageEvent>().First(h => h.SourceId == "future-earth-lance");
        Assert.True(Tags.Has(hit.Tags, "element", "earth") && Tags.Has(hit.Tags, "element", "elemental"));
    }

    [Fact]
    public void A_new_keyword_is_data()
    {
        var (log, _) = Fight(ClassId.Rogue, "future-snare");

        var hit = log.OfType<DamageEvent>().First(h => h.SourceId == "future-snare");
        Assert.True(Tags.Has(hit.Tags, "keyword", "trap") && Tags.Has(hit.Tags, "source", "area"));
    }

    [Fact]
    public void A_skill_can_answer_weakening_an_enemy()
    {
        var (log, _) = Fight(ClassId.Cleric, "future-hex", "future-hex-feast");

        Assert.Contains(log.OfType<StatusApplyEvent>(), e => e.Status == StatusId.Curse);
        Assert.Contains(log.OfType<ShieldGainEvent>(), e => e.SourceId == "future-hex-feast");
    }

    [Fact]
    public void A_skill_can_answer_every_damage_taken()
    {
        var (log, heard) = Fight(ClassId.Fighter, "future-blood-rage");

        var taken = log.OfType<DamageEvent>().Count(e => e.TargetId == 1 && e.HpLeft > 0);
        Assert.True(taken > 0);
        Assert.Equal(taken, log.OfType<ShieldGainEvent>().Count(e => e.SourceId == "future-blood-rage"));
        Assert.Equal(log.OfType<DamageEvent>().Count(), heard.Count(o => o.Events.Contains("damageTaken")));
    }
}
