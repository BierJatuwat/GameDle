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
            Pattern = Pattern(o),
            ArmorPierceBp = o.OptionalInt("armorPierceBp"),
            Trait = Trait(o),
        };

    private static WeaponTrait? Trait(JsonObject owner)
    {
        if (!owner.Has("trait") || owner.Object("trait") is not { } o)
        {
            return null;
        }

        return new WeaponTrait(owner.String("id"), o.Enum<WeaponTraitKind>("kind"), o.Int("bp"));
    }

    private static AttackPattern? Pattern(JsonObject owner)
    {
        if (!owner.Has("pattern") || owner.Object("pattern") is not { } o)
        {
            return null;
        }

        var type = o.Enum<PatternType>("type");
        var pattern = new AttackPattern(type, o.Int("scaleBp"), type == PatternType.Line ? o.Int("cells") : 0);
        if (type == PatternType.Line && pattern.Cells < 2)
        {
            o.Error("cells", "a line is at least 2 cells long");
        }

        o.Finish();
        return pattern;
    }
}
