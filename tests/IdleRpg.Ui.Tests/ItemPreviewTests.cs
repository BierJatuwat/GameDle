using System.Text.Json;
using System.Text.Json.Nodes;
using IdleRpg.Core;
using IdleRpg.Data;
using IdleRpg.Web;

namespace IdleRpg.Tests;

/// <summary>The formula panel's numbers are the fight's numbers (task 40).</summary>
public class ItemPreviewTests
{
    private static readonly FileContentSource Content = new(TestPaths.GameData);
    private static readonly GameData Game = GameData.Load(Content);
    private static readonly ItemPreview Preview = new(Game, Content);

    private static readonly HexCell Home = HexCell.FromOffset(3, 1);

    private static CharacterBuild Hero(
        ClassId job, string? skill = null, string? weapon = null, StatAllocation? stats = null) => new(
        "hero", Enumerable.Repeat(job, 5).ToArray(),
        skill is null ? Array.Empty<SkillLevel>() : new[] { new SkillLevel(skill, 1) },
        skill is null ? Array.Empty<LoadoutEntry>() : new[] { new LoadoutEntry(skill) })
    {
        CharacterLevel = 100,
        Stats = stats ?? new StatAllocation(Str: 30, Int: 30, Luk: 30),
        Weapon = weapon,
    };

    private static JsonElement Json(CharacterBuild build) =>
        JsonDocument.Parse(BuildJson.Write(build)).RootElement.Clone();

    private static ItemPreviewReport Ask(ItemPreviewRequest request)
    {
        var report = Preview.Run(request, out var problem);
        Assert.True(problem is null, problem);
        return report!;
    }

    // The same build against the same dummy, fought for real.
    private static List<DamageEvent> Fight(CharacterBuild build, int armor, string source, bool heroStrikes, int seed)
    {
        var units = new UnitFactory(
            Game.Skills, Game.ClassStats, Game.ClassTiers, Game.Combat, new BaseStatCalculator(Game.ClassStats),
            Game.Companions, Game.Stats, Game.Weapons);
        var hero = units.Create(build, Home, Wearing.Of(Game.Items, build, Game.Skills).Effects);
        if (!heroStrikes)
        {
            // Long enough lived to be struck many times.
            hero = hero with { Stats = hero.Stats with { MaxHp = 1_000_000 } };
        }

        // The panel's "200" is the blow before armor, so the attack is what a basic attack takes a share of.
        var attack = heroStrikes ? 0 : (200 * Bp.One + Game.Combat.BasicAttackBp - 1) / Game.Combat.BasicAttackBp;
        var dummy = new UnitSpec(
            Side.Enemy, "dummy",
            new UnitStats(
                1_000_000, attack, attack, Bp.One, 0, armor, armor, 0, Bp.One, 1, 1000,
                500),
            Behavior.Frontline, AtkType.P, Array.Empty<UnitTag>(), HexCell.FromOffset(3, 2));
        var result = BattleEngine.Run(new BattleInput(
            Game.Combat, new[] { hero, dummy }, Array.Empty<UnitSpec>(), Game.Stage.SpawnRows,
            Game.Stage.MaxEnemiesOnBoard, (ulong)seed));
        var blows = result.Events.OfType<DamageEvent>()
            .Where(e => e.UnitId == (heroStrikes ? 1 : 2) && e.SourceId == source);
        // A class's gauge is empty at the first cast, and is what the panel leaves out.
        if (source != "basic")
        {
            var first = result.Events.OfType<CastEvent>().First().T;
            blows = blows.Where(e => e.T == first);
        }
        else if (heroStrikes)
        {
            blows = blows.Take(1);
        }

        return blows.ToList();
    }

    private static void Within(IReadOnlyList<Blow> blows, List<DamageEvent> real)
    {
        var blow = blows[0];
        Assert.NotEmpty(real);
        Assert.All(real, e =>
        {
            Assert.InRange(e.Amount, blow.Low, e.Crit ? blow.Crit : blow.High);
        });
    }

    [Theory]
    [InlineData(ClassId.Fighter, null, null, 0)]
    [InlineData(ClassId.Fighter, "power-strike", null, 60)]
    [InlineData(ClassId.Sorcerer, "burning-hands", null, 60)]
    [InlineData(ClassId.Fighter, null, "smith-hammer", 150)]
    [InlineData(ClassId.Fighter, null, "veteran-sword", 150)]
    public void A_real_blow_falls_within_what_the_panel_says(ClassId job, string? skill, string? item, int armor)
    {
        var build = Hero(job, skill);
        if (item is not null)
        {
            var piece = new ItemInstance("x", item) { Base = Game.Items.Find(item)!.Base.Select(_ => 5000).ToArray() };
            build = build with { Equipment = new Dictionary<string, ItemInstance> { ["weapon"] = piece } };
        }

        var attack = Ask(new ItemPreviewRequest(
            Json(build), Attack: new PreviewAttack(skill, new PreviewTarget(Armor: armor, MagicResist: armor, Hp: 1_000_000))))
            .After.Attack!;

        var real = Enumerable.Range(1, 300).SelectMany(seed => Fight(build, armor, skill ?? "basic", true, seed)).ToList();

        Within(attack.Blows, real);
        // The ends of the roll are reached, so the range is not just wide.
        var plain = real.Where(e => !e.Crit).Select(e => e.Amount).ToList();
        Assert.InRange(plain.Min(), attack.Blows[0].Low, attack.Blows[0].Low + 2);
        Assert.InRange(plain.Max(), attack.Blows[0].High - 2, attack.Blows[0].High);
        Assert.Contains(real, e => e.Crit);
    }

    [Theory]
    [InlineData("P")]
    [InlineData("M")]
    public void What_an_enemy_takes_off_falls_within_what_the_panel_says(string type)
    {
        var build = Hero(ClassId.Fighter);
        var defence = Ask(new ItemPreviewRequest(
            Json(build), Defence: new PreviewDefence(Damage: 200, Type: type))).After.Defence!;

        // The dummy strikes with the physical attack; a magic one is only asked of the panel.
        if (type == "P")
        {
            Within(
                defence.Blows,
                Enumerable.Range(1, 10).SelectMany(seed => Fight(build, 0, "basic", false, seed)).ToList());
        }

        Assert.Equal(200, defence.Raw);
        Assert.Equal(defence.Raw, defence.Blows[0].Steps.AfterSkill);
        Assert.True(defence.Armor > 0 && defence.Taken < defence.Raw);
        Assert.True(defence.EffectiveHp >= defence.Hp);
        Assert.Equal((defence.Hp + defence.Shield + defence.Taken - 1) / defence.Taken, defence.Hits);
    }

    [Fact]
    public void Putting_a_piece_on_shows_before_and_after_and_where_the_attack_comes_from()
    {
        var sword = new PreviewPiece("veteran-sword", 1, new[] { 5000 }, new[] { new PreviewRow("str", 9999) });
        var report = Ask(new ItemPreviewRequest(Json(Hero(ClassId.Fighter)), "weapon", sword));

        var (before, after) = (report.Before.Attack!.Blows[0].Atk, report.After.Attack!.Blows[0].Atk);
        Assert.Empty(before.Items);
        Assert.Contains(after.Items, s => s.Id == "item:veteran-sword" && s.Value == 30);
        Assert.Equal("STR", after.Stat);
        Assert.Equal(before.StatPoints + 10, after.StatPoints);
        Assert.Equal(before.Class, after.Class);
        Assert.Equal(after.BeforeFight, (int)Bp.Mul(after.Class + after.Items.Sum(i => i.Value), Bp.One + after.StatBp));
        Assert.True(report.After.Attack.Average > report.Before.Attack.Average);
    }

    [Fact]
    public void Every_effect_of_every_item_is_said_counted_or_why_not()
    {
        foreach (var item in Game.Items.Items)
        {
            var piece = new PreviewPiece(
                item.Id, item.Rows.Count, item.Base.Select(_ => 5000).ToArray(),
                item.Rows.Select(r => new PreviewRow(r.Id, 9999)).ToArray());
            var rolled = Game.Items.Kinds.Single(k => k.Id == item.Kind).RollByTier;
            if (rolled)
            {
                piece = piece with { Tier = 5, Rows = piece.Rows.Take(5).ToArray() };
            }
            else
            {
                piece = piece with { Tier = 0 };
            }

            int Need(StatId stat) => item.Requires.TryGetValue(stat, out var points) ? points : 0;
            var build = Hero(
                ClassId.Fighter,
                stats: new StatAllocation(
                    Need(StatId.Str), Need(StatId.Agi), Need(StatId.Vit), Need(StatId.Int), Need(StatId.Dex),
                    Need(StatId.Luk)));
            var slot = Game.Items.Slots.Single(s => s.Id == item.Slot);
            var report = Ask(new ItemPreviewRequest(Json(build), slot.Key(0), piece));

            Assert.Empty(report.After.Problems);
            var effects = Wearing.Of(
                Game.Items,
                build with
                {
                    Equipment = new Dictionary<string, ItemInstance>
                    {
                        [slot.Key(0)] = new ItemInstance("x", item.Id)
                        {
                            Tier = piece.Tier, Base = piece.Base,
                            Rows = piece.Rows.Select(r => new ItemRowRoll(r.Row, r.Position)).ToList(),
                        },
                    },
                },
                Game.Skills).Effects.Sources.Sum(s => s.Effects.Count);
            Assert.Equal(effects, report.After.Effects.Count);
            Assert.All(report.After.Effects, e => Assert.True(e.Counted || e.Note.Length > 0, item.Id + ": " + e.Text));
        }
    }

    [Fact]
    public void A_chance_effect_is_told_apart_from_the_main_damage()
    {
        var ring = new PreviewPiece("ember-ring", 1, new[] { 5000 }, new[] { new PreviewRow("proc", 9999) });
        var build = Hero(ClassId.Fighter, stats: new StatAllocation(Int: 30));

        var report = Ask(new ItemPreviewRequest(Json(build), "accessory:1", ring));

        var chance = Assert.Single(report.After.Chances, c => c.Damage is not null);
        Assert.True(chance.ChanceBp < Bp.One && chance.Damage > 0);
        Assert.Equal(chance.Damage * chance.ChanceBp / Bp.One, chance.Average);
        Assert.Single(report.After.Attack!.Blows);
    }

    [Fact]
    public void A_draft_that_is_not_in_the_game_can_be_tried_and_nothing_is_written()
    {
        var before = ContentVersion.Of(Content);
        // The veteran sword under another name, with a far bigger base.
        var definition = (JsonObject)((JsonArray)JsonNode.Parse(Content.Read("definitions/items/items.json").Text)!)
            .Single(i => i!["id"]!.ToString() == "veteran-sword")!.DeepClone();
        definition["id"] = "trial-blade";
        var numbers = Content.Read("balance/items/items.csv").Text.Split('\n')
            .Select(l => l.TrimEnd('\r').Split(','))
            .Where(f => f[0] == "veteran-sword" || f[0].StartsWith("veteran-sword/", StringComparison.Ordinal))
            .Select(f => new DraftNumber(
                f[0].Replace("veteran-sword", "trial-blade"), f[1], f[1] == "base.pAtk" ? 500 : int.Parse(f[2]),
                f[3].Length > 0 ? int.Parse(f[3]) : null, f[4]))
            .ToList();
        var draft = new ItemDraft(definition, numbers);
        var request = new ItemPreviewRequest(
            Json(Hero(ClassId.Fighter)), "weapon",
            new PreviewPiece("trial-blade", 1, new[] { 5000 }, new[] { new PreviewRow("str", 0) }), draft);

        var report = Ask(request);

        Assert.Contains(report.After.Attack!.Blows[0].Atk.Items, s => s.Value == 500);
        Assert.Equal(before, ContentVersion.Of(Content));
        Assert.Null(Game.Items.Find("trial-blade"));
        Assert.Equal(JsonSerializer.Serialize(report, Editor.Options), JsonSerializer.Serialize(Ask(request), Editor.Options));
    }

    [Fact]
    public void A_draft_the_game_could_not_load_is_refused_with_the_reason()
    {
        var draft = new ItemDraft(
            (JsonObject)JsonNode.Parse("""{"id":"broken","name":"x","kind":"nothing","slot":"weapon"}""")!,
            Array.Empty<DraftNumber>());

        var report = Preview.Run(new ItemPreviewRequest(Json(Hero(ClassId.Fighter)), Draft: draft), out var problem);

        Assert.Null(report);
        Assert.False(string.IsNullOrEmpty(problem));
    }
}
