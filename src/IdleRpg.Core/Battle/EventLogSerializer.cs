using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace IdleRpg.Core;

/// <summary>One line per event with a fixed field order, for comparing runs byte for byte.</summary>
public static class EventLogSerializer
{
    public static string Serialize(IReadOnlyList<BattleEvent> events)
    {
        var text = new StringBuilder();
        foreach (var e in events)
        {
            Write(text, e);
            text.Append('\n');
        }

        return text.ToString();
    }

    private static void Write(StringBuilder text, BattleEvent e)
    {
        Field(text, "t", e.T);
        switch (e)
        {
            case SpawnEvent s:
                Type(text, "spawn");
                Field(text, "unit", s.UnitId);
                Field(text, "side", s.Side == Side.Player ? "player" : "enemy");
                Field(text, "name", Quote(s.Name));
                Field(text, "cell", s.Cell);
                Field(text, "facing", s.Facing);
                Field(text, "hp", s.Hp);
                Field(text, "maxHp", s.MaxHp);
                break;
            case MoveEvent m:
                Type(text, "move");
                Field(text, "unit", m.UnitId);
                Field(text, "from", m.From);
                Field(text, "to", m.To);
                Field(text, "ms", m.DurationMs);
                Field(text, "facing", m.Facing);
                break;
            case BasicAttackEvent a:
                Type(text, "basicAttack");
                Field(text, "unit", a.UnitId);
                Field(text, "target", a.TargetId);
                Field(text, "facing", a.Facing);
                break;
            case OffHandAttackEvent o:
                Type(text, "offHandAttack");
                Field(text, "unit", o.UnitId);
                Field(text, "target", o.TargetId);
                Field(text, "facing", o.Facing);
                break;
            case MissEvent miss:
                Type(text, "miss");
                Field(text, "unit", miss.UnitId);
                Field(text, "target", miss.TargetId);
                Field(text, "source", Quote(miss.SourceId));
                break;
            case DamageEvent d:
                Type(text, "damage");
                Field(text, "unit", d.UnitId);
                Field(text, "target", d.TargetId);
                Field(text, "source", Quote(d.SourceId));
                Field(text, "amount", d.Amount);
                Field(text, "absorbed", d.Absorbed);
                Field(text, "hpLeft", d.HpLeft);
                Field(text, "crit", d.Crit ? "1" : "0");
                Field(text, "atk", d.AtkType == AtkType.M ? "M" : "P");
                if (d.ShieldLeft > 0)
                {
                    Field(text, "shield", d.ShieldLeft);
                }

                break;
            case CastStartEvent c:
                Type(text, "castStart");
                Field(text, "unit", c.UnitId);
                Field(text, "skill", Quote(c.SkillId));
                Field(text, "ms", c.CastMs);
                Field(text, "target", c.TargetId);
                Field(text, "facing", c.Facing);
                Field(text, "cells", c.Cells);
                break;
            case CastInterruptedEvent i:
                Type(text, "castInterrupted");
                Field(text, "unit", i.UnitId);
                Field(text, "skill", Quote(i.SkillId));
                Field(text, "reason", i.Reason == CastInterruptReason.Death ? "death"
                    : i.Reason == CastInterruptReason.NoTarget ? "noTarget" : "interrupted");
                break;
            case CastEvent cast:
                Type(text, "cast");
                Field(text, "unit", cast.UnitId);
                Field(text, "skill", Quote(cast.SkillId));
                Field(text, "target", cast.TargetId);
                Field(text, "facing", cast.Facing);
                Field(text, "cells", cast.Cells);
                break;
            case WeaponReachEvent reach:
                Type(text, "weaponReach");
                Field(text, "unit", reach.UnitId);
                Field(text, "skill", Quote(reach.SkillId));
                Field(text, "cells", reach.Cells);
                break;
            case AutoCastEvent auto:
                Type(text, "autoCast");
                Field(text, "unit", auto.UnitId);
                Field(text, "source", Quote(auto.SkillId));
                Field(text, "target", auto.TargetId);
                Field(text, "facing", auto.Facing);
                Field(text, "cells", auto.Cells);
                Field(text, "reason", auto.Reason == AutoCastReason.Copy ? "copy" : "item");
                break;
            case HealEvent h:
                Type(text, "heal");
                Field(text, "unit", h.UnitId);
                Field(text, "target", h.TargetId);
                Field(text, "source", Quote(h.SourceId));
                Field(text, "amount", h.Amount);
                Field(text, "hp", h.Hp);
                break;
            case ShieldGainEvent g:
                Type(text, "shieldGain");
                Field(text, "unit", g.UnitId);
                Field(text, "target", g.TargetId);
                Field(text, "source", Quote(g.SourceId));
                Field(text, "amount", g.Amount);
                Field(text, "ms", g.DurationMs);
                Field(text, "shield", g.ShieldTotal);
                break;
            case ShieldBreakEvent sb:
                Type(text, "shieldBreak");
                Field(text, "unit", sb.UnitId);
                Field(text, "source", Quote(sb.SourceId));
                Field(text, "expired", sb.Expired ? "1" : "0");
                Field(text, "shield", sb.ShieldTotal);
                break;
            case JumpEvent j:
                Type(text, "jump");
                Field(text, "unit", j.UnitId);
                Field(text, "from", j.From);
                Field(text, "to", j.To);
                Field(text, "facing", j.Facing);
                break;
            case MobilityEvent m:
                Type(text, "mobility");
                Field(text, "unit", m.UnitId);
                Field(text, "source", Quote(m.SkillId));
                Field(text, "style", Quote(m.Style.ToString().ToLowerInvariant()));
                Field(text, "from", m.From);
                Field(text, "to", m.To);
                Field(text, "facing", m.Facing);
                break;
            case DeathEvent death:
                Type(text, "death");
                Field(text, "unit", death.UnitId);
                break;
            case WaveEvent w:
                Type(text, "wave");
                Field(text, "wave", w.Wave);
                Field(text, "count", w.Count);
                break;
            case StatusApplyEvent sa:
                Type(text, "statusApply");
                Field(text, "unit", sa.UnitId);
                Field(text, "target", sa.TargetId);
                Field(text, "status", Name(sa.Status));
                Field(text, "source", Quote(sa.SourceId));
                Field(text, "ms", sa.DurationMs);
                Field(text, "value", sa.ValueBp);
                Field(text, "stacks", sa.Stacks);
                break;
            case StatusResistEvent sr:
                Type(text, "statusResist");
                Field(text, "unit", sr.UnitId);
                Field(text, "target", sr.TargetId);
                Field(text, "status", Name(sr.Status));
                Field(text, "source", Quote(sr.SourceId));
                Field(text, "immune", sr.Immune ? "1" : "0");
                break;
            case StatusExpireEvent sx:
                Type(text, "statusExpire");
                Field(text, "unit", sx.UnitId);
                Field(text, "status", Name(sx.Status));
                Field(text, "stacks", sx.Stacks);
                break;
            case ModifierApplyEvent ma:
                Type(text, "modifierApply");
                Field(text, "unit", ma.UnitId);
                Field(text, "target", ma.TargetId);
                Field(text, "source", Quote(ma.SourceId));
                Field(text, "stat", Quote(ma.Stat));
                Field(text, "value", ma.ValueBp);
                Field(text, "ms", ma.DurationMs);
                break;
            case ModifierExpireEvent mx:
                Type(text, "modifierExpire");
                Field(text, "unit", mx.UnitId);
                Field(text, "source", Quote(mx.SourceId));
                Field(text, "stat", Quote(mx.Stat));
                break;
            case AreaCreateEvent ac:
                Type(text, "areaCreate");
                Field(text, "unit", ac.UnitId);
                Field(text, "source", Quote(ac.SourceId));
                Field(text, "area", ac.AreaId);
                Field(text, "cells", ac.Cells);
                Field(text, "ms", ac.DurationMs);
                break;
            case AreaExpireEvent ax:
                Type(text, "areaExpire");
                Field(text, "unit", ax.UnitId);
                Field(text, "source", Quote(ax.SourceId));
                Field(text, "area", ax.AreaId);
                break;
            case GaugeChangeEvent gc:
                Type(text, "gaugeChange");
                Field(text, "unit", gc.UnitId);
                Field(text, "gauge", Quote(gc.GaugeId));
                Field(text, "value", gc.Value);
                Field(text, "max", gc.Max);
                break;
            case GaugeUseEvent gu:
                Type(text, "gaugeUse");
                Field(text, "unit", gu.UnitId);
                Field(text, "gauge", Quote(gu.GaugeId));
                Field(text, "use", Quote(gu.UseId));
                break;
            case InterceptEvent ic:
                Type(text, "intercept");
                Field(text, "unit", ic.UnitId);
                Field(text, "target", ic.TargetId);
                Field(text, "source", Quote(ic.SourceId));
                break;
            case EndEvent end:
                Type(text, "end");
                Field(text, "outcome", end.Outcome == BattleOutcome.Victory ? "victory" : "defeat");
                Field(text, "reason", end.Reason == EndReason.Timeout ? "timeout" : "elimination");
                break;
            default:
                throw new ArgumentException("Unknown event type " + e.GetType().Name, nameof(e));
        }
    }

    private static void Type(StringBuilder text, string type) => Field(text, "type", type);

    private static void Field(StringBuilder text, string name, string value)
    {
        if (text.Length > 0 && text[text.Length - 1] != '\n')
        {
            text.Append(' ');
        }

        text.Append(name).Append('=').Append(value);
    }

    private static void Field(StringBuilder text, string name, int value) =>
        Field(text, name, Number(value));

    private static void Field(StringBuilder text, string name, HexCell cell) =>
        Field(text, name, Number(cell.Col) + "," + Number(cell.Row));

    private static void Field(StringBuilder text, string name, IReadOnlyList<HexCell> cells)
    {
        var value = new StringBuilder();
        foreach (var cell in cells)
        {
            if (value.Length > 0)
            {
                value.Append(';');
            }

            value.Append(Number(cell.Col)).Append(',').Append(Number(cell.Row));
        }

        Field(text, name, value.ToString());
    }

    // Enum names are stable ASCII; lower-case the first letter as in the data files.
    private static string Name(StatusId status)
    {
        var name = status.ToString();
        return char.ToLowerInvariant(name[0]) + name.Substring(1);
    }

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Quote(string value) =>
        "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n") + "\"";
}
