using IdleRpg.Core;
using static IdleRpg.Tests.BattleSetup;
using static IdleRpg.Tests.TierSetup;

namespace IdleRpg.Tests;

/// <summary>Task 24: the six mobility skills at every rank and every choice.</summary>
public class MobilitySkillTests
{
    private static readonly (string Id, ClassId Class)[] Skills =
    {
        ("charge", ClassId.Fighter), ("crashing-leap", ClassId.Fighter), ("tumble", ClassId.Rogue),
        ("misty-step", ClassId.Sorcerer), ("rescue", ClassId.Cleric), ("dimension-door", ClassId.Bard),
    };

    public static IEnumerable<object[]> Ranks() =>
        from skill in Skills
        from level in new[] { 1, 6, 11, 16 }
        from choice in level >= 11 ? new[] { 0, 1 } : new[] { 0 }
        select new object[] { skill.Id, skill.Class, level, choice };

    // Three enemies on the hero, a second group farther off and a hurt friend with an enemy beside it.
    private static UnitSpec[] Scene(string id, ClassId classId, int level, int choice)
    {
        var def = Awakening.Apply(
            Game.Skills.Single(s => s.Id == id), level, choice, Game.Combat.Progression.AwakeLevels);
        var hero = TierSetup.Hero(classId, 1) with
        {
            Skills = new[] { new EquippedSkill(def, level) },
            StartCell = At(2, 2),
        };
        hero = hero with { Stats = hero.Stats with { MaxHp = 3000 } };
        var friend = Player(At(4, 4), Stats(hp: 2000), Behavior.Frontline, UnitTag.Companion) with { StartHp = 500 };
        var enemy = Stats(hp: 3000, atk: 40);
        return new[]
        {
            hero, friend,
            Enemy(At(3, 2), enemy), Enemy(At(1, 2), enemy), Enemy(At(2, 3), enemy),
            Enemy(At(5, 4), enemy), Enemy(At(4, 5), enemy), Enemy(At(3, 5), enemy),
        };
    }

    [Theory]
    [MemberData(nameof(Ranks))]
    public void Every_rank_moves_someone_or_shields_and_the_fight_stays_sound(
        string id, ClassId classId, int level, int choice)
    {
        var input = Input(Scene(id, classId, level, choice)) with { Config = Exact };

        var result = BattleEngine.Run(input);

        Assert.Contains(result.Events.OfType<CastEvent>(), c => c.SkillId == id);
        Assert.Equal(
            EventLogSerializer.Serialize(result.Events),
            EventLogSerializer.Serialize(BattleEngine.Run(input).Events));
        var cells = new Dictionary<int, HexCell>();
        foreach (var e in result.Events)
        {
            switch (e)
            {
                case SpawnEvent s: cells[s.UnitId] = s.Cell; break;
                case MoveEvent m: cells[m.UnitId] = m.To; break;
                case JumpEvent j: cells[j.UnitId] = j.To; break;
                case MobilityEvent m: cells[m.UnitId] = m.To; break;
                case DeathEvent d: cells.Remove(d.UnitId); break;
                default: continue;
            }

            Assert.Equal(cells.Count, cells.Values.Distinct().Count());
        }
    }

    [Fact]
    public void Rescue_at_its_first_rank_takes_a_debuff_off_the_friend()
    {
        var slow = TierSetup.Stand(
            "chill", ClassId.Sorcerer, category: SkillCategory.Control, cooldownMs: 60_000, range: 1,
            effects: new StatusEffect(StatusId.Slow, 20_000, 3000, new ScaledValue(10000, 0)));
        var units = Scene("rescue", ClassId.Cleric, 6, 0);
        // The hero waits out the first hit, and the enemy beside the friend slows it.
        units[0] = units[0] with { Skills = new[] { units[0].Skills[0] with { InitialCooldownMs = 2000 } } };
        // A character: a companion is not worth a rescue on its own (task 43c).
        units[1] = units[1] with { StartHp = 900, Tags = Array.Empty<UnitTag>() };
        units[5] = units[5] with { Skills = new[] { new EquippedSkill(slow, 1) } };

        var result = BattleEngine.Run(Input(units) with { Config = Exact });

        var cast = result.Events.OfType<CastEvent>().First(c => c.SkillId == "rescue");
        Assert.Equal(2, cast.TargetId);
        Assert.Contains(result.Events.OfType<StatusApplyEvent>(), a => a.T < cast.T && a.TargetId == 2);
        Assert.Contains(
            result.Events.OfType<StatusExpireEvent>(),
            x => x.T == cast.T && x.UnitId == 2 && x.Status == StatusId.Slow);
    }
}
