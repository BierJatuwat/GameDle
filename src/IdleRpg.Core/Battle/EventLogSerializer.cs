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

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Quote(string value) =>
        "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n") + "\"";
}
