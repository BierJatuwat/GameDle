using System;
using System.Collections.Generic;
using System.Linq;

namespace IdleRpg.Core;

/// <summary>One fight of a run: the stage fought, how it went and where to go next.</summary>
public sealed record StageRun(int Stage, BattleInput Input, BattleResult Result, int NextStage);

/// <summary>
/// Fights stage after stage. A win restores part of HP and moves on; a loss steps back and
/// restores everything. Cooldowns and gauges start over every fight.
/// </summary>
public sealed class StageRunner
{
    private readonly BetweenStages _between;
    private readonly Func<int, IReadOnlyList<UnitSpec>, ulong, BattleInput> _create;
    private readonly Pcg32 _seeds;
    private readonly Func<BattleInput, BattleResult> _fight;
    private IReadOnlyList<UnitSpec> _players;

    public StageRunner(
        StageFactory factory, BetweenStages between, string presetId, IReadOnlyList<UnitSpec> players,
        ulong seed, Func<BattleInput, BattleResult> fight, int startStage = 1)
        : this(between, (stage, party, one) => factory.Create(stage, presetId, party, one), players, seed, fight,
            startStage)
    {
    }

    private StageRunner(
        BetweenStages between, Func<int, IReadOnlyList<UnitSpec>, ulong, BattleInput> create,
        IReadOnlyList<UnitSpec> players, ulong seed, Func<BattleInput, BattleResult> fight, int startStage)
    {
        _between = between;
        _create = create;
        _players = players;
        _fight = fight;
        _seeds = new Pcg32(seed);
        Stage = startStage;
    }

    /// <summary>
    /// Walks a route. Picks names the choice taken at a stage number; a stage without one takes the first.
    /// </summary>
    public static StageRunner OnRoute(
        StageFactory factory, BetweenStages between, Route route, IReadOnlyList<Encounter> encounters,
        IReadOnlyDictionary<int, int> picks, IReadOnlyList<UnitSpec> players, ulong seed,
        Func<BattleInput, BattleResult> fight, int startStage = 1) =>
        new(between, (stage, party, one) =>
        {
            var choices = RoutePlan.Choices(route, stage);
            var pick = picks.TryGetValue(stage, out var i) && i >= 0 && i < choices.Count ? i : 0;
            var choice = choices[pick];
            var encounter = encounters.First(e => e.Id == choice.Encounter);
            return factory.CreateEncounter(encounter, stage + choice.LevelOffset, party, one);
        }, players, seed, fight, startStage);

    /// <summary>The stage the next fight is on.</summary>
    public int Stage { get; private set; }

    public StageRun RunNext()
    {
        var seed = ((ulong)_seeds.NextUInt() << 32) | _seeds.NextUInt();
        var stage = Stage;
        var input = _create(stage, _players, seed);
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
            _players = _players.Select(p => p with { StartHp = null }).ToList();
            Stage = Math.Max(1, stage - _between.LoseStageBack);
        }

        return new StageRun(stage, input, result, Stage);
    }

    private UnitSpec Recover(UnitSpec player, UnitBattleStats end) =>
        player with
        {
            StartHp = (int)Math.Min(end.MaxHp, end.HpLeft + Bp.Mul(end.MaxHp, _between.WinHealBp)),
        };
}
