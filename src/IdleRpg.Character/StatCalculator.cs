using System;
using System.Collections.Generic;

namespace IdleRpg.Core;

public interface IUnitStatCalculator
{
    /// <summary>Stats from the class levels in the order they were taken.</summary>
    UnitStats Calculate(IReadOnlyList<ClassId> classLevels);
}

/// <summary>
/// Temporary (docs/character/03 section 8): the first level's class gives the base block, every later level
/// adds its class's per-level block.
/// </summary>
public sealed class BaseStatCalculator : IUnitStatCalculator
{
    private readonly ClassBaseStats _data;

    public BaseStatCalculator(ClassBaseStats data) => _data = data;

    public UnitStats Calculate(IReadOnlyList<ClassId> classLevels)
    {
        if (classLevels.Count == 0)
        {
            throw new ArgumentException("A character needs at least one class level.", nameof(classLevels));
        }

        var first = _data.Classes[classLevels[0]].Base;
        int hp = first.MaxHp, mp = first.MaxMp, pAtk = first.PAtk, mAtk = first.MAtk;
        for (var i = 1; i < classLevels.Count; i++)
        {
            var step = _data.Classes[classLevels[i]].PerLevel;
            hp = checked(hp + step.MaxHp);
            mp = checked(mp + step.MaxMp);
            pAtk = checked(pAtk + step.PAtk);
            mAtk = checked(mAtk + step.MAtk);
        }

        var common = _data.Common;
        return new UnitStats(
            hp, pAtk, mAtk, common.AccuracyBp, first.EvasionBp, first.Armor, first.MagicResist,
            common.CritChanceBp, common.CritDamageBp, first.AttackRange, common.AttackIntervalMs,
            common.MoveMsPerHex, mp, common.MpRegenBpPerSec, common.StatusPowerBp, common.StatusResistBp);
    }
}
