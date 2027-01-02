using System.Collections.Generic;
using System.Linq;

namespace IdleRpg.Core;

/// <summary>
/// What the weapon in hand adds to skills that attack with it (task 52). Those struck only because of the
/// weapon take the damage and nothing else.
/// </summary>
internal sealed partial class Battle
{
    private static WeaponTrait? TraitFor(BattleUnit unit, SkillDef? skill) =>
        skill != null && unit.Spec.WeaponTrait is { } trait && skill.AttacksWith(trait.Weapon) ? trait : null;

    // An aimed circle reaches one tile farther with a weapon that reaches behind.
    private static int AimBonus(BattleUnit unit, SkillDef skill) =>
        TraitFor(unit, skill)?.Kind == WeaponTraitKind.Pierce && skill.Targeting is { Range: > 0 } t
            && t.Shape.Type == ShapeType.Circle
            ? 1 : 0;

    // The tiles a wider or longer area has that the skill's own does not; null when it is no such area.
    private IReadOnlyList<HexCell>? AreaExtra(BattleUnit unit, SkillDef skill, CastAim aim)
    {
        if (TraitFor(unit, skill) is not { Kind: WeaponTraitKind.Sweep or WeaponTraitKind.Pierce } trait
            || skill.Targeting is not { } targeting || targeting.Affects != Affects.Enemies)
        {
            return null;
        }

        var shape = targeting.Shape;
        IEnumerable<HexCell> wider;
        switch (shape.Type)
        {
            case ShapeType.Circle when trait.Kind == WeaponTraitKind.Sweep:
                wider = aim.Cells.SelectMany(Around);
                break;
            case ShapeType.Cone:
                wider = HexShapes.Cone(_board, unit.Cell, aim.Facing, shape.Depth + 1);
                break;
            case ShapeType.Line when trait.Kind == WeaponTraitKind.Sweep:
                wider = aim.Cells.SelectMany(c => new[] { c.Neighbor(aim.Facing + 1), c.Neighbor(aim.Facing + 5) });
                break;
            case ShapeType.Line:
                wider = HexShapes.Line(_board, unit.Cell, aim.Facing, shape.Length + 1);
                break;
            case ShapeType.Circle:
                return System.Array.Empty<HexCell>();
            default:
                return null;
        }

        var extra = wider.Where(c => _board.Contains(c) && c != unit.Cell && !aim.Cells.Contains(c)).Distinct().ToList();
        extra.Sort(HexCell.CompareByRowCol);
        return extra;
    }

    private static IEnumerable<HexCell> Around(HexCell cell)
    {
        for (var d = 0; d < HexCell.DirectionCount; d++)
        {
            yield return cell.Neighbor(d);
        }
    }

    // Beside the target and the attacker for a sweep; the tile behind the target for a pierce.
    private IReadOnlyList<HexCell> TargetExtra(BattleUnit unit, BattleUnit target, WeaponTrait trait)
    {
        var cells = trait.Kind == WeaponTraitKind.Sweep
            ? Around(target.Cell)
                .Where(c => _board.Contains(c) && c != unit.Cell && c.DistanceTo(unit.Cell) == 1)
                .ToList()
            : HexShapes.Line(_board, target.Cell, unit.Cell.DirectionTo(target.Cell), 1).ToList();
        cells.Sort(HexCell.CompareByRowCol);
        return cells;
    }

    private void WeaponReach(
        BattleUnit unit, EquippedSkill skill, WeaponTrait trait, IReadOnlyList<HexCell> cells,
        IReadOnlyList<BattleUnit> already, GaugeAction? cast)
    {
        if (cells.Count == 0 || !unit.Alive)
        {
            return;
        }

        _events.Add(new WeaponReachEvent(_now, unit.Id, skill.Def.Id, cells));
        var others = Enemies(unit)
            .Where(e => !e.HasStatus(StatusId.Stealth) && cells.Contains(e.Cell) && !already.Contains(e))
            .OrderBy(e => e.Id)
            .ToArray();
        if (others.Length == 0)
        {
            return;
        }

        var action = _action;
        _action = new GaugeAction(unit, countsHits: false)
        {
            Direct = false,
            DamageBonusBp = cast?.DamageBonusBp ?? 0,
            CritBonusBp = cast?.CritBonusBp ?? 0,
        };
        foreach (var other in others)
        {
            var context = new EffectContext(this, unit, other, skill, cells)
            {
                TargetCount = 1,
                ScaleBp = trait.Bp,
                Collateral = true,
            };
            foreach (var effect in skill.Def.Effects.OfType<DamageEffect>())
            {
                if (!unit.Alive || other.Hp <= 0 || context.Missed)
                {
                    break;
                }

                _effects.Find(effect)?.Apply(context, effect);
            }
        }

        _action = action;
    }
}
