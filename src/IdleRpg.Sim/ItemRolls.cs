using IdleRpg.Core;

namespace IdleRpg.Sim;

/// <summary>Which values the worn items take: the worst or best for the wearer, the middle, or a throw.</summary>
public enum RollMode
{
    Low,
    Middle,
    High,
    Seeded,
}

/// <summary>
/// Gives the same pieces with the same rows other roll positions (task 43). Only positions change: the
/// values still come from the game's own item rules.
/// </summary>
public static class ItemRolls
{
    // A stream of its own, away from the builds' and the report's.
    private const ulong Stream = 3_000UL * 1_000_000UL;

    private const int Worst = 0;
    private const int Best = ItemInstance.Positions - 1;
    private const int Middle = ItemInstance.Positions / 2;

    // The numbers the wearer wants smaller. Everything else an item rolls is better when larger.
    private static readonly string[] LowerIsBetter = { "moveMsPerHex", "attackIntervalMs", "damageTakenBp" };

    /// <summary>
    /// Whether a higher position is the better one for the wearer. A base value swings by its size, so a
    /// penalty is heaviest at the highest position; a row goes from its lowest number to its highest.
    /// </summary>
    public static bool HigherIsBetter(ItemEffect effect, bool isBase)
    {
        var stat = effect switch
        {
            FlatBonus flat => flat.Stat,
            ModifierBonus modifier => modifier.Stat,
            _ => null,
        };
        var wantsMore = stat is null || !LowerIsBetter.Contains(stat);
        return isBase && effect.Value < 0 ? !wantsMore : wantsMore;
    }

    /// <summary>The build with every worn piece at these values. The seed matters only when seeded.</summary>
    public static CharacterBuild With(ItemCatalog catalog, CharacterBuild build, RollMode mode, ulong seed = 0)
    {
        if (build.Equipment.Count == 0)
        {
            return build;
        }

        var rng = new Pcg32(seed, Stream);
        var worn = new Dictionary<string, ItemInstance>(build.Equipment, StringComparer.Ordinal);
        // In slot order, so that a seed gives a position the same throws whatever order it was put on in.
        foreach (var (key, _) in Wearing.Positions(catalog))
        {
            if (!worn.TryGetValue(key, out var piece) || catalog.Find(piece.DefId) is not { } item)
            {
                continue;
            }

            int At(bool higherIsBetter) => mode switch
            {
                RollMode.Low => higherIsBetter ? Worst : Best,
                RollMode.High => higherIsBetter ? Best : Worst,
                RollMode.Middle => Middle,
                _ => rng.NextInt(0, ItemInstance.Positions - 1),
            };

            // The base values first and then the rows, as the game rolls a new piece.
            var values = piece.Base
                .Select((_, i) => At(i >= item.Base.Count || HigherIsBetter(item.Base[i], isBase: true)))
                .ToList();
            var rows = piece.Rows
                .Select(r => r with
                {
                    Position = At(item.Rows.FirstOrDefault(d => d.Id == r.RowId) is not { } row
                        || HigherIsBetter(row.Effect, isBase: false)),
                })
                .ToList();
            worn[key] = piece with { Base = values, Rows = rows };
        }

        return build with { Equipment = worn };
    }
}
