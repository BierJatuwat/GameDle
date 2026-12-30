using System.Collections.Generic;

namespace IdleRpg.Core;

public sealed record CommonStats(
    int AccuracyBp, int CritChanceBp, int CritDamageBp, int StatusPowerBp, int StatusResistBp,
    int AttackIntervalMs, int MoveMsPerHex);

public sealed record BaseStatBlock(
    int MaxHp, int PAtk, int MAtk, int EvasionBp, int Armor, int MagicResist, int AttackRange);

public sealed record PerLevelStats(int MaxHp, int PAtk, int MAtk);

public sealed record ClassStats(
    BaseStatBlock Base, PerLevelStats PerLevel, AtkType BasicAttackAtk, Behavior DefaultBehavior);

public sealed record ClassBaseStats(
    CommonStats Common, IReadOnlyDictionary<ClassId, ClassStats> Classes)
{
    /// <summary>The classes as the data lists them. Ties between classes go by this.</summary>
    public IReadOnlyList<ClassId> Order { get; init; } = System.Array.Empty<ClassId>();
}
