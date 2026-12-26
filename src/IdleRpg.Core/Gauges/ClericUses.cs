namespace IdleRpg.Core;

/// <summary>Channel Divinity's uses.</summary>
internal static class ClericUses
{
    public static void Register(GaugeRegistry registry)
    {
        registry.Register("life", new Life());
        registry.Register("light", new Light());
        registry.Register("protection", new Protection());
    }

    private sealed class Life : IGaugeUseHandler
    {
        public bool CanUse(GaugeContext context) => true;

        public bool Wants(GaugeContext context) => context.Battle.FriendHurt(
            context.Owner, context.Use.Param("radius"), context.Use.Param("hpBelowBp"));

        public void Apply(GaugeContext context, int valueBp) =>
            context.Battle.HealAround(context.Owner, context.Use.Param("radius"), valueBp, context.UseId);
    }

    private sealed class Light : IGaugeUseHandler
    {
        public bool CanUse(GaugeContext context) => context.Battle.LivingEnemies(context.Owner) > 0;

        public bool Wants(GaugeContext context) =>
            context.Battle.LivingEnemies(context.Owner) == 1
            || context.Battle.Crowd(context.Owner, context.Use.Param("radius")).Count
                >= context.Use.Param("minTargets");

        public void Apply(GaugeContext context, int valueBp)
        {
            var radius = context.Use.Param("radius");
            var centre = context.Battle.Crowd(context.Owner, radius).Centre!;
            context.Battle.Burst(context.Owner, centre.Cell, radius, valueBp, context.UseId);
        }
    }

    private sealed class Protection : IGaugeUseHandler
    {
        public bool CanUse(GaugeContext context) => true;

        public bool Wants(GaugeContext context) => context.Battle.EnemyCastingBig(context.Owner);

        public void Apply(GaugeContext context, int valueBp) => context.Battle.ShieldThreatened(
            context.Owner, valueBp, context.Use.Param("durationMs"), context.UseId);
    }
}
