using System.Security.Cryptography;
using System.Text;
using IdleRpg.Core;
using IdleRpg.Data;
using static IdleRpg.Tests.BattleSetup;

namespace IdleRpg.Tests;

/// <summary>
/// The events that tell of what an item sends out (task 39) are a record and nothing more. The fights below were
/// fought by the engine as it was before it wrote them, and tests/fixtures/item-casts.txt keeps what came of each.
/// </summary>
public class ItemCastEventTests
{
    private static readonly GameData Game = GameData.Load(TestPaths.Data);

    private static string GoldenFile => Path.Combine(TestPaths.Root, "tests", "fixtures", "item-casts.txt");

    // Item, what sets it off, for what only, and the skill it casts: the 23 of the game at the time of task 39.
    private static readonly string[] Casting =
    {
        "viper-fang-dagger|hit|source:basic|throwing-knives", "thorn-shield|defended||shield-bash",
        "thunder-plate|damageTaken||thunderwave", "storm-boots|cast|role:mobility|cleave",
        "ember-ring|hit|source:basic|burning-hands", "healer-necklace|healed||bless",
        "moonshade-dagger|hit|flag:critical|cut-throat", "veteran-sword|hit|source:basic|cleave",
        "mage-sword|cast|kind:spell|power-strike", "warbreaker-greatsword|kill||cleave",
        "headsman-greatsword|hit|flag:critical|power-strike", "vanguard-spear|evade||power-strike",
        "gale-spear|hit|source:basic|blade-flourish", "smith-hammer|hit|source:basic|shield-bash",
        "judgement-hammer|hit|source:basic|guiding-bolt", "saint-scepter|cast|role:heal|guiding-bolt",
        "plague-scepter|statusInflicted|status:weakened|inflict-wounds",
        "apprentice-wand|hit|source:basic|magic-missile", "blaze-staff|kill||burning-hands",
        "warden-staff|damageTaken||thunderwave", "hunter-bow|hit|source:basic|quick-shot",
        "moon-bow|hit|source:basic|faerie-fire", "wanderer-lute|cast|role:buff|heroism",
    };

    // What has no single cast of its own.
    private static readonly string[] Others = { "triple-flame-staff", "ash", "cast-with-copies", "next-with-copies" };

    public static IEnumerable<object[]> Fights =>
        Casting.Select(c => c.Split('|')[0]).Concat(Others).Select(id => new object[] { id });

    private static SkillDef Def(string id) => Game.Skills.Single(s => s.Id == id);

    private static EquippedSkill Learned(string id) => new(Def(id), 1);

    private static EquippedSkill Worn(string source, params EffectDef[] effects) => new(
        new SkillDef(
            source, source, SkillKind.Passive, Array.Empty<SkillClassDef>(), 1, null, null,
            new[] { "spell", "untyped" }, 0, 0, false, null, effects),
        1);

    private static TriggerEffect On(string on, string filter, EffectDef effect) => new(on, new[] { effect }, null, 500)
    {
        Filter = filter.Length == 0
            ? null
            : new TagFilterDef(new[] { filter }, Array.Empty<string>(), Array.Empty<string>()),
        IgnoresProc = true,
        OncePerAction = true,
    };

    private static SkillDef Copied(string skill, bool again = false) =>
        Def(skill) with { Copies = new CopiesDef(3, 6000, again) };

    private static IReadOnlyList<EquippedSkill> Skills(string id)
    {
        var plain = new[] { "tumble", "magic-missile", "cure-wounds", "heroism" }.Select(Learned);
        switch (id)
        {
            case "triple-flame-staff":
                return new[] { new EquippedSkill(Copied("fireball"), 1) };
            case "ash":
                return new[]
                {
                    Learned("fireball"), Learned("burning-hands"),
                    Worn("item:burner", On("hit", "source:basic", new OverTimeEffect(
                        OverTimeKind.Damage, StatusId.Burn, AtkType.M, new ScaledValue(20_000, 0), 8000))),
                    Worn(
                        "set:ash",
                        new CustomEffect(ItemRules.BurnStacks, new Dictionary<string, string> { ["stacks"] = "3" }),
                        new CustomEffect(ItemRules.DetonateBurn, new Dictionary<string, string>())),
                };
            case "cast-with-copies":
                return plain.Prepend(
                    Worn("item:" + id, On("hit", "source:basic", new CastSkillEffect(Copied("fireball", again: true), 3)))).ToList();
            case "next-with-copies":
                return new[]
                {
                    Learned("fireball"),
                    Worn("item:" + id, On("hit", "source:basic", new NextActionEffect(Bp.One, 3, false)
                    {
                        Filter = new TagFilterDef(new[] { "source:skill" }, Array.Empty<string>(), Array.Empty<string>()),
                    })),
                };
            default:
                var parts = Casting.Single(c => c.StartsWith(id + "|", StringComparison.Ordinal)).Split('|');
                return plain.Prepend(
                    Worn("item:" + id, On(parts[1], parts[2], new CastSkillEffect(Def(parts[3]), 3)))).ToList();
        }
    }

    // Long enough for all a trigger may wait for: hits and crits, spells, heals, buffs, a slow put on an enemy,
    // blows taken and dodged, and kills.
    private static BattleResult Fight(string id)
    {
        var slows = new EquippedSkill(
            new SkillDef(
                "test-slow", "slow", SkillKind.Active, Array.Empty<SkillClassDef>(), 1, SkillCategory.Control, null,
                new[] { "spell", "untyped" }, 3000, 0, false, Def("magic-missile").Targeting,
                new EffectDef[] { new StatusEffect(StatusId.Slow, 2000, 3000, new ScaledValue(10000, 0)) }),
            1);
        var hero = Player(At(2, 3), Stats(hp: 100_000, atk: 300, moveMs: 300, evasionBp: 5000, accuracyBp: 100_000)) with
        {
            StartHp = 50_000,
            Skills = Skills(id).Append(slows).ToList(),
        };
        var units = new List<UnitSpec> { hero, Enemy(At(3, 3), Stats(hp: 100_000, atk: 50, intervalMs: 500)) };
        units.AddRange(new[] { At(1, 3), At(2, 2), At(2, 4), At(3, 2), At(3, 4), At(1, 2), At(1, 4), At(4, 3) }
            .Select(cell => Enemy(cell, Stats(hp: 2000, atk: 50, intervalMs: 500))));
        return BattleEngine.Run(Input(units) with { Config = Game.Combat });
    }

    // Everything the fight came to besides the new events: the rest of the log, the totals, what was passed over.
    private static string Outcome(BattleResult result, IEnumerable<BattleEvent> events)
    {
        var text = EventLogSerializer.Serialize(events.ToList())
            + string.Join("\n", result.Stats) + "\n" + string.Join("\n", result.SkillBlocks);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }
    [Theory]
    [MemberData(nameof(Fights))]
    public void The_fight_is_the_same_but_for_the_new_events(string id)
    {
        var was = File.ReadAllLines(GoldenFile).Select(line => line.Split(' ')).Single(parts => parts[0] == id);

        var result = Fight(id);
        var others = result.Events.Where(e => e is not AutoCastEvent).ToList();
        Assert.True(others.Count < result.Events.Count, "nothing went out");

        // How many burns there are is told since then; that they are there is not new.
        others = others.Where(e => e is not StatusExpireEvent { Status: StatusId.Burn, Stacks: > 0 })
            .Select(e => e is StatusApplyEvent { Status: StatusId.Burn } burn ? burn with { Stacks = 1 } : e).ToList();

        Assert.Equal(was[1], Outcome(result, others));
    }

    private static string? Source(BattleEvent e) => e switch
    {
        DamageEvent d => d.SourceId,
        MissEvent m => m.SourceId,
        HealEvent h => h.SourceId,
        ShieldGainEvent s => s.SourceId,
        ModifierApplyEvent m => m.SourceId,
        StatusApplyEvent s => s.SourceId,
        StatusResistEvent s => s.SourceId,
        _ => null,
    };

    // A bleed or a burn goes on long after what brought it.
    private static bool Blow(BattleEvent e) =>
        e is MissEvent || (e is DamageEvent d && !Game.Combat.Tags.Has(d.Tags, "source", "overTime"));

    [Theory]
    [MemberData(nameof(Fights))]
    public void What_an_item_sends_out_is_told_before_what_it_does(string id)
    {
        var log = Fight(id).Events;
        var source = Casting.Where(c => c.StartsWith(id + "|", StringComparison.Ordinal))
            .Select(c => $"item:{id}/{c.Split('|')[3]}").SingleOrDefault();
        if (source is null)
        {
            return;
        }

        Assert.All(log.OfType<AutoCastEvent>(), a => Assert.Equal((source, AutoCastReason.Item, 1), (a.SkillId, a.Reason, a.UnitId)));
        Assert.DoesNotContain(log.OfType<CastEvent>(), c => c.SkillId == source);
        for (var i = 0; i < log.Count; i++)
        {
            // Each blow has a telling of the same moment before it.
            if (Source(log[i]) == source && Blow(log[i]))
            {
                Assert.Contains(log.Take(i).OfType<AutoCastEvent>(), a => a.SkillId == source && a.T == log[i].T);
            }
        }
    }

    [Fact]
    public void Every_blow_lands_on_a_cell_that_was_told_of()
    {
        // It is aimed at one, as its own cast is, and picks whom else it strikes as it flies.
        const string scatters = "throwing-knives";
        foreach (var id in Casting.Where(c => !c.EndsWith("|" + scatters, StringComparison.Ordinal))
            .Select(c => c.Split('|')[0]).Concat(Others))
        {
            var cells = new Dictionary<int, HexCell>();
            AutoCastEvent? last = null;
            foreach (var e in Fight(id).Events)
            {
                switch (e)
                {
                    case SpawnEvent s: cells[s.UnitId] = s.Cell; break;
                    case MoveEvent m: cells[m.UnitId] = m.To; break;
                    case JumpEvent j: cells[j.UnitId] = j.To; break;
                    case MobilityEvent m: cells[m.UnitId] = m.To; break;
                    case AutoCastEvent a: last = a; break;
                    case DamageEvent d when Blow(d) && last is not null && d.T == last.T && d.SourceId == last.SkillId:
                        Assert.True(last.Cells.Contains(cells[d.TargetId]), $"{id} at {d.T}, unit {d.TargetId}");
                        break;
                }
            }
        }
    }

    [Fact]
    public void Each_time_after_the_first_is_told_of_on_its_own()
    {
        foreach (var id in new[] { "triple-flame-staff", "cast-with-copies", "next-with-copies" })
        {
            var log = Fight(id).Events;
            var copies = log.OfType<AutoCastEvent>().Where(a => a.Reason == AutoCastReason.Copy).ToList();

            Assert.NotEmpty(copies);
            // Never more than two after one first time, and never without it.
            Assert.All(copies.GroupBy(c => (c.T, c.SkillId)), g =>
            {
                Assert.InRange(g.Count(), 1, 2);
                Assert.Contains(log, e => e.T == g.Key.T && (e is CastEvent c && c.SkillId == g.Key.SkillId
                    || e is AutoCastEvent { Reason: AutoCastReason.Item } a && a.SkillId == g.Key.SkillId));
            });
        }
    }

    [Fact]
    public void A_burn_that_goes_off_is_told_of_once_for_each_it_burned()
    {
        var log = Fight("ash").Events;
        var told = log.OfType<AutoCastEvent>().ToList();

        Assert.NotEmpty(told);
        Assert.All(told, a => Assert.Equal("set:ash", a.SkillId));
        // Several burns on one enemy go off together, under one telling.
        var blasts = log.OfType<DamageEvent>().Where(d => d.SourceId == "set:ash").ToList();
        Assert.True(blasts.Count > told.Count);
        Assert.All(blasts, b => Assert.Contains(told, a => a.T == b.T && a.TargetId == b.TargetId));
    }

    [Fact]
    public void What_finds_nobody_is_not_told_of()
    {
        // Set off by a heal, with no enemy in reach of the blow.
        var alone = Worn("item:alone", On("cast", "", new CastSkillEffect(Def("power-strike"), 1)));
        var far = Player(At(0, 0), Stats(hp: 1000, moveMs: 100_000)) with { StartHp = 500, Skills = new[] { alone, Learned("cure-wounds") } };
        var quiet = BattleEngine.Run(Input(new[] { far, Enemy(At(6, 7), Stats(moveMs: 100_000)) }) with { Config = Game.Combat }).Events;
        Assert.Contains(quiet, e => e is CastEvent { SkillId: "cure-wounds" });
        Assert.DoesNotContain(quiet, e => e is AutoCastEvent);
    }

    [Fact]
    public void The_telling_is_one_line_of_the_log()
    {
        var cells = new[] { At(3, 3), At(4, 3) };

        var line = EventLogSerializer.Serialize(new BattleEvent[]
        {
            new AutoCastEvent(1200, 1, "item:x/cleave", 2, 0, cells, AutoCastReason.Item),
            new AutoCastEvent(1200, 1, "fireball", 0, 5, cells, AutoCastReason.Copy),
        });

        Assert.Equal(
            "t=1200 type=autoCast unit=1 source=\"item:x/cleave\" target=2 facing=0 cells=3,3;4,3 reason=item\n"
            + "t=1200 type=autoCast unit=1 source=\"fireball\" target=0 facing=5 cells=3,3;4,3 reason=copy\n",
            line);
    }
}
