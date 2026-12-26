namespace IdleRpg.Core;

/// <summary>What the Sneak Attack subclasses add.</summary>
internal static class RogueUses
{
    public static void Register(GaugeRegistry registry)
    {
        registry.Register("venom", new Venom());
        registry.Register("cripple", new Cripple());
        registry.Register("phantom", new Phantom());
    }

    // The value is the number of poison stacks.
    private sealed class Venom : IGaugeUseHandler
    {
        public bool CanUse(GaugeContext context) => context.ActionTarget is { Alive: true };

        public bool Wants(GaugeContext context) =>
            context.ActionTarget is { } target && target.PoisonStacks < context.Use.Param("belowStacks");

        public void Apply(GaugeContext context, int valueBp)
        {
            for (var i = 0; i < valueBp; i++)
            {
                context.Battle.TryApplyStatus(
                    context.Owner, context.ActionTarget!, StatusId.Poison, context.UseId, 0, 0, Bp.One);
            }
        }
    }

    private sealed class Cripple : IGaugeUseHandler
    {
        public bool CanUse(GaugeContext context) => context.ActionTarget is { Alive: true };

        public bool Wants(GaugeContext context) =>
            context.ActionTarget is { } target && context.Battle.ClosingOnFriend(context.Owner, target);

        public void Apply(GaugeContext context, int valueBp) => context.Battle.TryApplyStatus(
            context.Owner, context.ActionTarget!, StatusId.Slow, context.UseId,
            context.Use.Param("durationMs"), valueBp, Bp.One);
    }

    // The value is how long the unit stays hidden.
    private sealed class Phantom : IGaugeUseHandler
    {
        public bool CanUse(GaugeContext context) => true;

        public bool Wants(GaugeContext context) =>
            context.Battle.AdjacentEnemies(context.Owner) >= context.Use.Param("adjacentEnemies");

        public void Apply(GaugeContext context, int valueBp)
        {
            context.Battle.Withdraw(context.Owner);
            context.Battle.TryApplyStatus(
                context.Owner, context.Owner, StatusId.Stealth, context.UseId, valueBp, 0, Bp.One);
        }
    }
}
