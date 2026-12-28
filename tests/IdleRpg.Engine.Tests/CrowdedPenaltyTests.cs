using IdleRpg.Core;
using static IdleRpg.Tests.BattleSetup;

namespace IdleRpg.Tests;

/// <summary>Task 25: a bow hits for less with an enemy beside its holder.</summary>
public class CrowdedPenaltyTests
{
    private static int FirstHit(HexCell enemy, AtkType type, int penaltyBp)
    {
        var stats = Stats(hp: 100000, atk: 100, range: 4, accuracyBp: 100000) with { CritChanceBp = 0 };
        var hero = Player(At(3, 3), stats) with { BasicAttackAtk = type, CrowdedPenaltyBp = penaltyBp };
        var dummy = Enemy(enemy, Stats(hp: 100000, atk: 1, range: 20, intervalMs: 1_000_000));
        var exact = Config with { VarianceMinBp = 10000, VarianceMaxBp = 10000, HitMaxBp = 10000 };
        return BattleEngine.Run(Input(new[] { hero, dummy }) with { Config = exact })
            .Events.OfType<DamageEvent>().First(d => d.UnitId == 1).Amount;
    }

    [Fact]
    public void A_direct_P_hit_loses_the_penalty_only_with_an_enemy_beside()
    {
        var beside = At(3, 3).Neighbor(0);
        var far = At(3, 6);

        Assert.Equal(60, FirstHit(far, AtkType.P, 2000));
        Assert.Equal(48, FirstHit(beside, AtkType.P, 2000));
        Assert.Equal(60, FirstHit(beside, AtkType.P, 0));
        Assert.Equal(60, FirstHit(beside, AtkType.M, 2000));
    }
}
