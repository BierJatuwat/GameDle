namespace IdleRpg.Core;

/// <summary>Momentum's subclass uses.</summary>
internal static class FighterUses
{
    public static void Register(GaugeRegistry registry)
    {
        registry.Register("champion", new Champion());
        registry.Register("breaker", new Breaker());
        registry.Register("guardian", new Guardian());
    }

    private sealed class Champion : IGaugeUseHandler
    {
        public bool CanUse(GaugeContext context) => true;

        public bool Wants(GaugeContext context) => context.Battle.SingleSkillReady(context.Owner);

        public void Apply(GaugeContext context, int valueBp) => context.Owner.NextSkillCritBp = valueBp;
    }

    // The value is how long the knockdown lasts.
    private sealed class Breaker : IGaugeUseHandler
    {
        public bool CanUse(GaugeContext context) => context.Battle.BigCasterInReach(context.Owner) is not null;

        public void Apply(GaugeContext context, int valueBp)
        {
            var target = context.Battle.BigCasterInReach(context.Owner)!;
            context.Battle.TryApplyStatus(
                context.Owner, target, StatusId.Knockdown, context.UseId, valueBp, 0, Bp.One);
        }
    }

    private sealed class Guardian : IGaugeUseHandler
    {
        public bool CanUse(GaugeContext context) => true;

        public bool Wants(GaugeContext context) =>
            (long)context.Owner.Hp * Bp.One < (long)context.Owner.MaxHp * context.Use.Param("hpBelowBp");

        public void Apply(GaugeContext context, int valueBp) => context.Battle.AddModifier(
            context.Owner, context.Owner, context.UseId, Stat.DamageTaken, -valueBp, context.Use.Param("durationMs"));
    }
}
