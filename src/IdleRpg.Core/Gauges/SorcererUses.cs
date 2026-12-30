using System.Linq;

namespace IdleRpg.Core;

/// <summary>Metamagic's subclass uses. Each changes the spell being cast.</summary>
internal static class SorcererUses
{
    public static void Register(GaugeRegistry registry)
    {
        registry.Register("twinSpell", new Twinned());
        registry.Register("quickenSpell", new Quickened());
        registry.Register("heightenSpell", new Heightened());
    }

    private sealed class Twinned : IGaugeUseHandler
    {
        public bool CanUse(GaugeContext context) => Battle.SingleEnemySpell(context.Spell!);

        public bool Wants(GaugeContext context) =>
            context.Battle.EnemiesInRange(context.Owner, context.Spell!.Targeting!.Range)
                >= context.Use.Param("minTargets");

        public void Apply(GaugeContext context, int valueBp) => context.Battle.Twin(context.Owner, valueBp);
    }

    // Quickened waits on a cooldown of its own, or a spell with its whole cooldown cut would be
    // cast again at once, without end.
    private sealed class Quickened : IGaugeUseHandler
    {
        public bool CanUse(GaugeContext context) =>
            context.Spell!.CooldownMs > 0 && context.Battle.QuickenReady(context.Owner);

        public bool Wants(GaugeContext context) =>
            context.Spell!.CooldownMs >= context.Use.Param("minCooldownMs");

        public void Apply(GaugeContext context, int valueBp)
        {
            context.Battle.CutCooldown(context.Owner, context.Spell!, valueBp);
            context.Battle.RestQuicken(context.Owner, context.Use.Param("cooldownMs"));
        }
    }

    private sealed class Heightened : IGaugeUseHandler
    {
        // There must be a chance left to raise.
        public bool CanUse(GaugeContext context) =>
            context.Spell!.Category == SkillCategory.Control
            || context.Spell.Effects.OfType<StatusEffect>().Any(s => s.ChanceBp.At(1) < Bp.One);

        public bool Wants(GaugeContext context) => context.Spell!.Category == SkillCategory.Control;

        public void Apply(GaugeContext context, int valueBp) => context.Battle.Heighten(context.Owner, valueBp);
    }
}
