using System.Linq;

namespace IdleRpg.Core;

/// <summary>What an Inspiration charge can do.</summary>
internal static class BardUses
{
    public static void Register(GaugeRegistry registry)
    {
        registry.Register("inspire", new Inspire());
        registry.Register("cuttingWords", new CuttingWords());
        registry.Register("rally", new Rally());
        registry.Register("bravado", new Bravado());
    }

    private static int Second(GaugeContext context) =>
        (int)Bp.Mul(context.Use.Value2Bp[context.Tier - 1], context.StrengthBp);

    private static void Modify(GaugeContext context, BattleUnit target, string stat, int valueBp) =>
        context.Battle.AddModifier(
            context.Owner, target, context.UseId, stat, valueBp, context.Use.Param("durationMs"));

    private sealed class Inspire : IGaugeUseHandler
    {
        public bool CanUse(GaugeContext context) => true;

        public bool Wants(GaugeContext context) => Targets(context).Count > 0;

        public void Apply(GaugeContext context, int valueBp)
        {
            // With a player's own condition nobody may be winding up; the charge then goes to the owner.
            var targets = Targets(context);
            if (targets.Count == 0)
            {
                targets.Add(context.Owner);
            }

            foreach (var target in targets.Take(context.Reach))
            {
                Modify(context, target, Stat.DamageDealt, valueBp + context.Owner.Sum(Stat.InspireBonus));
                Modify(context, target, Stat.Accuracy, Second(context));
            }
        }

        private static System.Collections.Generic.List<BattleUnit> Targets(GaugeContext context) =>
            context.Battle.FriendsAboutToStrike(context.Owner, context.Use.Param("bigCooldownMs"), context.UseId);
    }

    private sealed class CuttingWords : IGaugeUseHandler
    {
        public bool CanUse(GaugeContext context) =>
            context.Battle.BigCastersOpenToCutting(context.Owner).Count > 0;

        public void Apply(GaugeContext context, int valueBp)
        {
            foreach (var target in context.Battle.BigCastersOpenToCutting(context.Owner).Take(context.Reach))
            {
                Modify(context, target, Stat.DamageDealt, -valueBp);
                Modify(context, target, Stat.Accuracy, -Second(context));
                context.Battle.MarkCut(target, context.Use.Param("immuneMs"));
            }
        }
    }

    private sealed class Rally : IGaugeUseHandler
    {
        public bool CanUse(GaugeContext context) => true;

        public bool Wants(GaugeContext context) => Targets(context).Count > 0;

        public void Apply(GaugeContext context, int valueBp)
        {
            foreach (var target in Targets(context).Take(context.Reach))
            {
                context.Battle.Rally(
                    context.Owner, target, valueBp, context.Use.Param("durationMs"), context.UseId);
            }
        }

        private static System.Collections.Generic.List<BattleUnit> Targets(GaugeContext context) =>
            context.Battle.FriendsInDanger(context.Owner, context.Use.Param("hpBelowBp"), context.UseId);
    }

    private sealed class Bravado : IGaugeUseHandler
    {
        public bool CanUse(GaugeContext context) => true;

        public bool Wants(GaugeContext context) =>
            context.Battle.AdjacentEnemies(context.Owner) > 0
            && !context.Owner.Modifiers.Any(m => m.SourceId == context.UseId);

        public void Apply(GaugeContext context, int valueBp)
        {
            foreach (var target in context.Battle.SelfAndClosest(context.Owner).Take(context.Reach))
            {
                Modify(context, target, Stat.AttackSpeed, valueBp);
                Modify(context, target, Stat.Evasion, Second(context));
            }
        }
    }
}
