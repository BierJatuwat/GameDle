using System;
using System.Collections.Generic;

namespace IdleRpg.Core;

public sealed record CompanionSkillDef(
    string Id, string Name, SkillCategory? Category, int CooldownMs, TargetingDef Targeting,
    IReadOnlyList<EffectDef> Effects)
{
    public IReadOnlyList<string> Tags { get; init; } = new[] { "physical" };
}

/// <summary>A point of a share that grows with the owner's character level.</summary>
public sealed record LevelBp(int Level, int Bp);

/// <summary>One line of companion. HP, attack and defences are shares of the owner's.</summary>
public sealed record CompanionDef(
    string Id, string Name, Behavior Behavior, int HpBp, int AtkBp, int ArmorBp, int MagicResistBp,
    int AttackRange, IReadOnlyList<CompanionSkillDef> Skills)
{
    /// <summary>Max is an attacker that strikes with whichever attack its owner has more of.</summary>
    public AtkType Attack { get; init; } = AtkType.P;

    /// <summary>The attack share by character level; empty when AtkBp holds at every level.</summary>
    public IReadOnlyList<LevelBp> AtkByLevel { get; init; } = Array.Empty<LevelBp>();
}

public sealed record CompanionRules(int ReturnMs, int MaxSkills, IReadOnlyList<CompanionDef> Types)
{
    public static CompanionRules None { get; } = new CompanionRules(0, 0, Array.Empty<CompanionDef>());
}

/// <summary>Ties a unit to its owner: the index among the player's characters, in input order.</summary>
public sealed record CompanionLink(
    int Owner, int HpBp, int AtkBp, int ArmorBp, int MagicResistBp, int ReturnMs)
{
    public AtkType Attack { get; init; } = AtkType.P;
}
