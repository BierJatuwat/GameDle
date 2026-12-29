using System.Collections.Generic;
using System.Linq;

namespace IdleRpg.Core;

/// <summary>What a route holds at a stage number.</summary>
public static class RoutePlan
{
    /// <summary>
    /// The stage of the route that stands for this number: itself, or past the last segment the one
    /// at the same place as the last segment goes round again.
    /// </summary>
    public static int Mapped(Route route, int stage)
    {
        var last = route.Segments[route.Segments.Count - 1];
        return stage <= last.To ? stage : last.From + (stage - last.From) % (last.To - last.From + 1);
    }

    /// <summary>The choices at a stage: its override when it has one, otherwise its segment's.</summary>
    public static IReadOnlyList<RouteChoice> Choices(Route route, int stage)
    {
        var at = Mapped(route, stage);
        return route.Overrides.FirstOrDefault(o => o.Stage == at)?.Choices
            ?? route.Segments.First(s => s.From <= at && at <= s.To).Choices;
    }
}
