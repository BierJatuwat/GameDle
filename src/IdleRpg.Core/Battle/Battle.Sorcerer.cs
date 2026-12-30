using System.Collections.Generic;
using System.Linq;

namespace IdleRpg.Core;

/// <summary>Sorcerer tiers: how Metamagic changes a spell, and Twin Soul.</summary>
internal sealed partial class Battle
{
    /// <summary>The spell a full gauge is being spent on.</summary>
    private SkillDef? _spell;

    internal SkillDef? CurrentSpell => _spell;

    private BattleUnit? _spellTarget;

    /// <summary>Whether a damage bonus would change anything the spell being cast does.</summary>
    internal bool SpellDealsDamage => _spell is { } spell && spell.Effects.Any(DealsDamage);

    private bool DealsDamage(EffectDef effect) => effect switch
    {
        DamageEffect => true,
        OverTimeEffect o => o.Kind == OverTimeKind.Damage,
        AreaEffect a => a.Effects.Any(DealsDamage),
        CustomEffect { Handler: RandomHitsHandler.Name or GrandFinaleHandler.Name } => true,
        // Only the blow against a boss is damage; the kill is not.
        CustomEffect { Handler: WordKillHandler.Name } => _spellTarget?.IsBoss == true,
        _ => false,
    };

    internal static bool SingleEnemySpell(SkillDef skill) =>
        skill.Targeting is { Affects: Affects.Enemies, Shape.Type: ShapeType.Single };

    internal int EnemiesInRange(BattleUnit unit, int range) =>
        Enemies(unit).Count(e => e.Cell.DistanceTo(unit.Cell) <= range);

    internal void Twin(BattleUnit unit, int strengthBp)
    {
        if (_action?.Unit == unit)
        {
            _action.TwinBp = strengthBp;
        }
    }

    internal void Heighten(BattleUnit unit, int bonusBp)
    {
        if (_action?.Unit == unit)
        {
            _action.StatusChanceBonusBp = bonusBp;
        }
    }

    internal int ActionStatusBonusBp(BattleUnit unit) => _action?.Unit == unit ? _action.StatusChanceBonusBp : 0;

    internal void CutCooldown(BattleUnit unit, SkillDef skill, int cutBp)
    {
        for (var i = 0; i < unit.Spec.Skills.Count; i++)
        {
            if (unit.Spec.Skills[i].Def.Id == skill.Id)
            {
                var cut = (int)Bp.Mul(skill.CooldownAt(unit.Spec.Skills[i].Level), cutBp);
                unit.SkillReadyAt[i] -= cut - cut % _config.TickMs;
            }
        }
    }

    internal bool QuickenReady(BattleUnit unit) => _now >= unit.QuickenReadyAt;

    internal void RestQuicken(BattleUnit unit, int ms) => unit.QuickenReadyAt = _now + ms;

    private BattleUnit? TwinTarget(BattleUnit caster, EquippedSkill skill, BattleUnit first) =>
        _units.FirstOrDefault(u => u != first && IsAffected(caster, u, Affects.Enemies)
            && !u.HasStatus(StatusId.Stealth)
            && u.Cell.DistanceTo(caster.Cell) <= skill.Def.Targeting!.Range);

    // A buff cast on oneself also reaches the companion, or else the closest friend, at a share.
    private void ShareBuff(
        BattleUnit caster, EquippedSkill skill, List<(EffectDef Effect, IEffectHandler Handler)> effects)
    {
        if (caster.Passive("twinSoul") is not { } twin
            || skill.Def.Targeting?.Affects != Affects.Self
            || skill.Def.Category is not (SkillCategory.Buff or SkillCategory.Defense))
        {
            return;
        }

        var others = _units.Where(u => u.Alive && u != caster && u.Side == caster.Side);
        var friend = ChoosesAllies(caster) && PurposeOf(skill.Def) is { } purpose
            ? Ranked(caster, purpose, skill.Def.Id, others).FirstOrDefault()
            : others.OrderBy(u => u.Spec.Tags.Contains(UnitTag.Companion) ? 0 : 1)
                .ThenBy(u => u.Cell.DistanceTo(caster.Cell))
                .ThenBy(u => u.Id)
                .FirstOrDefault();
        if (friend is null)
        {
            return;
        }

        var context = new EffectContext(this, caster, friend, skill, new[] { friend.Cell })
        {
            ScaleBp = twin.Def.Param("shareBp"),
            Shared = true,
        };
        foreach (var (effect, handler) in effects)
        {
            handler.Apply(context, effect);
        }
    }
}
