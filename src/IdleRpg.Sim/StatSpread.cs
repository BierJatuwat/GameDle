using IdleRpg.Core;

namespace IdleRpg.Sim;

/// <summary>Ways to put a character's stat points in, in steps of a chosen size (task 43).</summary>
public static class StatSpread
{
    private static readonly StatId[] All = Enum.GetValues<StatId>();

    /// <summary>
    /// Every allocation the rules allow whose stats are each a multiple of the step, including those that
    /// leave points over. In a fixed order.
    /// </summary>
    public static IEnumerable<StatAllocation> Every(StatConfig rules, int characterLevel, int step)
    {
        if (step < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(step), "A step is 1 or more.");
        }

        IEnumerable<StatAllocation> From(int index, StatAllocation sofar, int left)
        {
            if (index == All.Length)
            {
                yield return sofar;
                yield break;
            }

            for (var value = 0; value <= rules.StatCap && StatRules.Cost(rules, value) <= left; value += step)
            {
                var rest = left - StatRules.Cost(rules, value);
                foreach (var found in From(index + 1, sofar.With(All[index], value), rest))
                {
                    yield return found;
                }
            }
        }

        return From(0, StatAllocation.None, StatRules.Budget(rules, characterLevel));
    }

    /// <summary>
    /// The needed amounts first, then the rest on one to three stats a step at a time, then whatever is
    /// left point by point until no stat can take another. The needed amounts have to be affordable.
    /// </summary>
    public static StatAllocation Random(
        Pcg32 rng, StatConfig rules, int characterLevel, int step, StatAllocation needed)
    {
        var stats = needed;
        var left = StatRules.Budget(rules, characterLevel) - StatRules.Spent(rules, needed);
        if (left < 0)
        {
            throw new ArgumentException("The needed stats cost more than the level gives.", nameof(needed));
        }

        var order = All.ToList();
        for (var i = order.Count - 1; i > 0; i--)
        {
            var j = rng.NextInt(0, i);
            (order[i], order[j]) = (order[j], order[i]);
        }

        var focus = order.Take(rng.NextInt(1, 3)).ToList();

        // To the next multiple of the step, so that the result stays on the steps where it can.
        int Next(StatId stat) => Math.Min(rules.StatCap, ((stats.Of(stat) / step) + 1) * step);
        int Price(StatId stat) => StatRules.Cost(rules, Next(stat)) - StatRules.Cost(rules, stats.Of(stat));
        bool Fits(StatId stat) => stats.Of(stat) < rules.StatCap && Price(stat) <= left;

        while (true)
        {
            var open = focus.Where(Fits).ToList();
            if (open.Count == 0)
            {
                open = order.Where(Fits).ToList();
            }

            if (open.Count == 0)
            {
                break;
            }

            var pick = open[rng.NextInt(0, open.Count - 1)];
            left -= Price(pick);
            stats = stats.With(pick, Next(pick));
        }

        // Focus first, then the others in their shuffled order.
        while (focus.Concat(order).Where(s => StatRules.NextCost(rules, stats.Of(s)) is { } cost && cost <= left)
            .Cast<StatId?>().FirstOrDefault() is { } one)
        {
            left -= StatRules.NextCost(rules, stats.Of(one))!.Value;
            stats = stats.With(one, stats.Of(one) + 1);
        }

        return stats;
    }
}
