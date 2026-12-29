using System.Collections.Generic;
using System.Text.Json;
using IdleRpg.Core;

namespace IdleRpg.Data.Parsing;

internal static class WeaponParser
{
    public static IReadOnlyList<WeaponDef> Parse(JsonContext context, JsonElement root) =>
        JsonObject.RootList(context, root, Weapon).AsReadOnly();

    private static WeaponDef Weapon(JsonObject o) =>
        new WeaponDef(
            o.String("id"), o.String("name"), o.Bool("twoHanded"), o.Int("attackRange"),
            o.Enum<AtkType>("basicAttackAtk"), o.Enum<Behavior>("behavior"), o.Enum<StatId>("pAtkStat"))
        {
            CrowdedPenaltyBp = o.Int("crowdedPenaltyBp"),
            Group = o.String("group"),
            ItemOnly = o.OptionalBool("itemOnly"),
        };
}
