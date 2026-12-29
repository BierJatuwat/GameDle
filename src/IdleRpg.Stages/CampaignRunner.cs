using System;
using System.Collections.Generic;
using System.Linq;

namespace IdleRpg.Core;

/// <summary>One stage of a campaign run, counted from 0.</summary>
public sealed record CampaignStageRun(int Index, BattleInput Input, BattleResult Result);

/// <summary>Completed is false when a stage was lost, which ends the run.</summary>
public sealed record CampaignRun(IReadOnlyList<CampaignStageRun> Stages, bool Completed);

/// <summary>
/// Fights a campaign's stages in order with one party. A win heals by the stage's share of max HP,
/// and a fallen member gets up with at least 1; cooldowns and gauges start over every fight.
/// </summary>
public sealed class CampaignRunner
{
    private readonly StageFactory _factory;
    private readonly IReadOnlyList<Encounter> _encounters;
    private readonly Func<BattleInput, BattleResult> _fight;

    public CampaignRunner(
        StageFactory factory, IReadOnlyList<Encounter> encounters, Func<BattleInput, BattleResult> fight)
    {
        _factory = factory;
        _encounters = encounters;
        _fight = fight;
    }

    /// <param name="party">What PartySetup made.</param>
    public CampaignRun Run(Campaign campaign, IReadOnlyList<UnitSpec> party, ulong seed)
    {
        var size = party.Count(p => !p.Tags.Contains(UnitTag.Companion));
        if (size < campaign.PartyMin || size > campaign.PartyMax)
        {
            throw new ArgumentException($"แคมเปญนี้รับปาร์ตี้ {campaign.PartyMin}–{campaign.PartyMax} ตัว");
        }

        var seeds = new Pcg32(seed);
        var runs = new List<CampaignStageRun>();
        for (var i = 0; i < campaign.Stages.Count; i++)
        {
            var stage = campaign.Stages[i];
            var encounter = _encounters.First(e => e.Id == stage.Encounter);
            var one = ((ulong)seeds.NextUInt() << 32) | seeds.NextUInt();
            var input = _factory.CreateEncounter(encounter, stage.Level, party, one);
            var result = _fight(input);
            runs.Add(new CampaignStageRun(i, input, result));
            if (result.Outcome != BattleOutcome.Victory)
            {
                return new CampaignRun(runs, false);
            }

            // Characters take the first ids, then companions.
            party = party.OrderBy(p => p.Tags.Contains(UnitTag.Companion) ? 1 : 0)
                .Select((unit, n) => unit with
                {
                    StartHp = (int)Math.Max(1, Math.Min(
                        result.Stats[n].MaxHp, result.Stats[n].HpLeft + Bp.Mul(result.Stats[n].MaxHp, stage.HealAfterBp))),
                })
                .ToList();
        }

        return new CampaignRun(runs, true);
    }
}
