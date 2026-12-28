using IdleRpg.Core;
using IdleRpg.Data;
using static IdleRpg.Tests.BattleSetup;

namespace IdleRpg.Tests;

/// <summary>The counted presets and the enemies in them, as the game ships them (docs/stages/06).</summary>
public class EnemyTests
{
    private static readonly GameData Data = GameData.Load(TestPaths.GameData);

    private static readonly StageFactory Factory =
        new(Data.Stage, Data.Enemies, Data.ClassStats.Common, Data.Combat);

    private static UnitSpec Champion() => Player(At(3, 3), Stats(hp: 1_000_000, atk: 1, accuracyBp: 100000));

    [Theory]
    [InlineData("archers", "grunt:3 archer:2")]
    [InlineData("dodgers", "skirmisher:5")]
    [InlineData("shieldwall", "shieldbearer:3 archer:1")]
    [InlineData("ritual", "grunt:3 shaman:2")]
    [InlineData("ambush", "grunt:3 assassin:2")]
    [InlineData("warband", "grunt:2 archer:1 skirmisher:1 shieldbearer:1 shaman:1 assassin:1")]
    public void A_counted_preset_spawns_exactly_its_enemies_at_every_seed(string preset, string expected)
    {
        var wanted = expected.Split(' ').Select(p => p.Split(':'))
            .SelectMany(p => Enumerable.Repeat(p[0], int.Parse(p[1]))).ToList();

        for (ulong seed = 1; seed <= 50; seed++)
        {
            var enemies = Factory.Create(1, preset, new[] { Champion() }, seed).Units
                .Where(u => u.Side == Side.Enemy).ToList();

            Assert.Equal(wanted, enemies.Select(e => e.Name));
            Assert.Equal(enemies.Count, enemies.Select(e => e.StartCell).Distinct().Count());
            // Hand to hand in front, the rest at the back.
            Assert.All(enemies, e => Assert.Equal(e.Stats.AttackRange <= 1 ? 5 : 7, e.StartCell!.Value.Row));
        }
    }

    [Fact]
    public void A_shieldbearer_is_armoured_and_slow()
    {
        var bearer = Factory.Create(1, "shieldwall", new[] { Champion() }, 1).Units
            .First(u => u.Name == "shieldbearer");

        Assert.Equal((190, 100, 0, 650), (bearer.Stats.MaxHp, bearer.Stats.Armor, bearer.Stats.MagicResist,
            bearer.Stats.MoveMsPerHex));
    }

    [Fact]
    public void Mend_heals_a_hurt_friend_and_can_be_interrupted()
    {
        var hitter = Player(At(3, 3), Stats(hp: 1_000_000, atk: 200, range: 20, accuracyBp: 100000));
        var input = Factory.Create(1, "ritual", new[] { hitter }, 1);

        var healed = BattleEngine.Run(input);
        var start = healed.Events.OfType<CastStartEvent>().First(c => c.SkillId == "mend");
        Assert.True(start.T >= 3000);
        Assert.Equal(1000, start.CastMs);
        Assert.Contains(healed.Events.OfType<HealEvent>(), h => h.SourceId == "mend" && h.Amount > 0);

        var stun = new EquippedSkill(
            new SkillDef(
                "trick", "trick", SkillKind.Active, Array.Empty<SkillClassDef>(), 1, null, null,
                new[] { SkillTag.Spell }, 100, 0, false,
                new TargetingDef(20, new ShapeDef(ShapeType.Single), Affects.Enemies, false),
                new EffectDef[] { new StatusEffect(StatusId.Stun, 2000, 0, new ScaledValue(100000, 0)) }),
            1, new SkillConditions { EnemyCastingBig = true });
        var stopped = BattleEngine.Run(Factory.Create(1, "ritual", new[] { hitter with { Skills = new[] { stun } } }, 1));
        Assert.Contains(stopped.Events.OfType<CastInterruptedEvent>(), c => c.SkillId == "mend");
    }

    [Fact]
    public void An_assassin_jumps_once_a_second_in()
    {
        // At the back and attacking from where it stands, so nobody can walk to it that fast.
        var back = Player(At(3, 0), Stats(hp: 1_000_000, atk: 1, range: 20));
        var result = BattleEngine.Run(Factory.Create(1, "ambush", new[] { back }, 1));

        var jumps = result.Events.OfType<JumpEvent>().ToList();
        Assert.Equal(2, jumps.Select(j => j.UnitId).Distinct().Count());
        Assert.Equal(2, jumps.Count);
        Assert.All(jumps, j => Assert.Equal(1000, j.T));
    }
}
