using System.Collections.Generic;

namespace IdleRpg.Core;

/// <summary>What a skill is aimed at. Primary is null for area skills.</summary>
internal sealed record CastAim(BattleUnit? Primary, IReadOnlyList<BattleUnit> Targets, IReadOnlyList<HexCell> Cells, int Facing)
{
    /// <summary>Where a mobility skill moves to, or brings an ally to.</summary>
    public HexCell? Destination { get; init; }
}

internal sealed record PendingCast(int SkillIndex, EquippedSkill Skill, CastAim Aim, int ResolveAt);

internal sealed class ActiveShield
{
    public ActiveShield(int casterId, string sourceId, int amount, int expiresAt)
    {
        CasterId = casterId;
        SourceId = sourceId;
        Amount = amount;
        ExpiresAt = expiresAt;
    }

    public int CasterId { get; }

    public string SourceId { get; }

    public int Amount { get; set; }

    public int ExpiresAt { get; }

    /// <summary>What the skill that made it does when it breaks.</summary>
    public IReadOnlyList<SkillTrait> Traits { get; init; } = System.Array.Empty<SkillTrait>();
}
