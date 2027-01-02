using System;
using System.Collections.Generic;

namespace IdleRpg.Core;

/// <summary>
/// A character's values at the start of a fight, kept at every step of the way there. The unit factory fights
/// with <see cref="Final"/>, and the screens tell where it came from by the steps, so there is one path only.
/// </summary>
/// <param name="Plain">The class levels alone.</param>
/// <param name="Armed">With the weapon held.</param>
/// <param name="Attacked">With the items' own attack, which the stats then multiply.</param>
/// <param name="Raised">With the points put into stats, the items' stat bonuses among them.</param>
/// <param name="Final">With the flat amounts of items that are on for the whole fight.</param>
public sealed record UnitStages(
    UnitStats Plain, UnitStats Armed, UnitStats Attacked, UnitStats Raised, UnitStats Final)
{
    /// <param name="worn">The build with the items on (EquipmentRules.Worn).</param>
    public static UnitStages Of(
        IUnitStatCalculator calculator, StatConfig? rules, IReadOnlyList<WeaponDef> weapons, CharacterBuild worn,
        EquipmentEffects equipment)
    {
        var plain = calculator.Calculate(worn.ClassLevels);
        var weapon = WeaponRules.Held(weapons, worn);
        var armed = weapon is null ? plain : plain with { AttackRange = weapon.AttackRange };
        var attacked = EquipmentRules.Attacks(equipment, armed);
        var raised = attacked;
        if (worn.Stats != StatAllocation.None || EquipmentRules.Converts(equipment))
        {
            // The validator refuses a build with stats when there are no rules for them.
            raised = rules is null
                ? attacked
                : StatRules.Apply(
                    rules, attacked, worn.Stats,
                    EquipmentRules.Attack(equipment, ItemStats.PAtk, weapon?.PAtkStat ?? StatId.Str),
                    EquipmentRules.Attack(equipment, ItemStats.MAtk, StatId.Int));
        }

        return new UnitStages(plain, armed, attacked, raised, EquipmentRules.Flats(equipment, raised));
    }
}
