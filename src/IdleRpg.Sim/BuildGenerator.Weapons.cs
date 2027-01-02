using IdleRpg.Core;

namespace IdleRpg.Sim;

// Builds that differ in nothing but what the two hands hold (task 52).
public sealed partial class BuildGenerator
{
    /// <summary>
    /// A random build of a line with every two-weapon passive its classes have, one copy for each set of hands.
    /// Everything but the hands is the same in all of them; the stats can wear any of the weapons asked about.
    /// A set of hands the build may not hold is left out.
    /// </summary>
    public IReadOnlyDictionary<string, CharacterBuild> Armed(
        Pcg32 rng, string name, string line, IReadOnlyDictionary<string, (ItemDef Main, ItemDef? Other)> hands,
        IReadOnlyList<string>? wanted = null)
    {
        var history = LineHistory(rng, line);
        var passives = _data.Skills.Where(s => s.OffHand is not null).Select(s => s.Id).ToList();
        var build = Assemble(
            rng, name, history, Array.Empty<string>(), passives.Concat(wanted ?? Array.Empty<string>()).ToList());
        var positions = Wearing.Positions(_data.Items).ToList();
        var main = positions.First(p => p.Slot.HoldsWeapon && !p.Slot.TakesSecondWeapon).Key;
        var other = positions.First(p => p.Slot.TakesSecondWeapon).Key;
        var rest = build.Equipment.Where(p => p.Key != main && p.Key != other)
            .ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        var worn = rest.Values.Select(p => _data.Items.Find(p.DefId)!)
            .Concat(hands.Values.SelectMany(h => h.Other is null ? new[] { h.Main } : new[] { h.Main, h.Other }));
        var stats = StatSpread.Random(rng, _data.Stats, TopCharacterLevel, StatStep, Needed(worn));

        var rolls = rng.NextInt(0, int.MaxValue - 1);
        CharacterBuild Holding((ItemDef Main, ItemDef? Other) held)
        {
            var items = new Dictionary<string, ItemDef>(StringComparer.Ordinal) { [main] = held.Main };
            if (held.Other is not null)
            {
                items[other] = held.Other;
            }

            var equipment = rest.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
            foreach (var (key, piece) in Pieces(new Pcg32((ulong)rolls), name, items))
            {
                equipment[key] = piece;
            }

            return build with { Stats = stats, Equipment = equipment };
        }

        // The skills are chosen once, on the first set of hands, and kept; room a pair adds is filled after.
        var chooser = rng.NextInt(0, int.MaxValue - 1);
        var first = Settle(new Pcg32((ulong)chooser), Holding(hands.Values.First()), null);
        var made = new Dictionary<string, CharacterBuild>(StringComparer.Ordinal);
        if (first is null)
        {
            return made;
        }

        foreach (var (label, held) in hands)
        {
            if (Settle(new Pcg32((ulong)chooser), Holding(held), first.Loadout) is { } settled
                && Problems(settled).Count == 0)
            {
                made[label] = settled;
            }
        }

        return made;
    }
}
