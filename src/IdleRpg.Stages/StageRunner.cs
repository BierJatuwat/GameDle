using System;
using System.Collections.Generic;
using System.Linq;

namespace IdleRpg.Core;

/// <summary>One fight of a run: the stage fought, how it went and where to go next.</summary>
public sealed record StageRun(int Stage, BattleInput Input, BattleResult Result, int NextStage);

/// <summary>
/// Fights stage after stage. A win restores part of HP and MP and moves on; a loss steps back and
/// restores everything. Cooldowns and gauges start over every fight.
/// </summary>
public sealed class StageRunner
{
    private readonly StageFactory _factory;
    private readonly BetweenStages _between;
    private readonly string _presetId;
    private readonly Pcg32 _seeds;
    private readonly Func<BattleInput, BattleResult> _fight;
    private IReadOnlyList<UnitSpec> _players;

    public StageRunner(
        StageFactory factory, BetweenStages between, string presetId, IReadOnlyList<UnitSpec> players,
        ulong seed, Func<BattleInput, BattleResult> fight, int startStage = 1)
    {
        _factory = factory;
        _between = between;
        _presetId = presetId;
        _players = players;
        _fight = fight;
        _seeds = new Pcg32(seed);
        Stage = startStage;
    }

    /// <summary>The stage the next fight is on.</summary>
    public int Stage { get; private set; }

    public StageRun RunNext()
    {
        var seed = ((ulong)_seeds.NextUInt() << 32) | _seeds.NextUInt();
        var stage = Stage;
        var input = _factory.Create(stage, _presetId, _players, seed);
        var result = _fight(input);

        if (result.Outcome == BattleOutcome.Victory)
        {
            // Player units take the first ids, in the same order they are listed by group.
            var ordered = _players.OrderBy(p => p.Tags.Contains(UnitTag.Companion) ? 1 : 0).ToList();
            _players = ordered.Select((player, i) => Recover(player, result.Stats[i])).ToList();
            Stage = stage + 1;
        }
        else
        {
            _players = _players.Select(p => p with { StartHp = null, StartMp = null }).ToList();
            Stage = Math.Max(1, stage - _between.LoseStageBack);
        }

        return new StageRun(stage, input, result, Stage);
    }

    private UnitSpec Recover(UnitSpec player, UnitBattleStats end) =>
        player with
        {
            StartHp = (int)Math.Min(end.MaxHp, end.HpLeft + Bp.Mul(end.MaxHp, _between.WinHealBp)),
            StartMp = (int)Math.Min(end.MaxMp, end.Mp + Bp.Mul(end.MaxMp, _between.WinMpBp)),
        };
}
