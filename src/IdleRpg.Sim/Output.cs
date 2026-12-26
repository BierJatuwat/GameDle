using System.Globalization;
using System.Text;
using System.Text.Json;

namespace IdleRpg.Sim;

public static class Output
{
    public static string Json(IReadOnlyList<CellReport> cells) =>
        JsonSerializer.Serialize(cells, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = true,
        });

    public static string Csv(IReadOnlyList<CellReport> cells)
    {
        var text = new StringBuilder(
            "build,preset,stage,fights,winRateBp,medianClearMs,hpLeftBp,mpLeftBp,damagePerSecond,damageShareBp,uses\n");
        foreach (var c in cells)
        {
            text.Append(string.Create(CultureInfo.InvariantCulture,
                $"{c.Build},{c.Preset},{c.Stage},{c.Fights},{c.WinRateBp},{c.MedianClearMs},{c.HpLeftBp},{c.MpLeftBp},{c.DamagePerSecond},"));
            text.AppendJoin(';', c.DamageShare.Select(s => $"{s.Source}={s.ShareBp}")).Append(',');
            text.AppendJoin(';', c.Uses.Select(u => $"{u.Skill}={u.Count}")).Append('\n');
        }

        return text.ToString();
    }

    public static string Table(IReadOnlyList<CellReport> cells)
    {
        var text = new StringBuilder();
        text.Append("build            preset  win%   clear(s)  hp%   mp%   dps   damage share / uses per fight\n");
        foreach (var c in cells)
        {
            var clear = c.MedianClearMs is { } ms ? Number(ms / 1000m, "0.0") : "-";
            text.Append($"{c.Build,-16} {c.Preset,-7} {Number(c.WinRateBp / 100m, "0.0"),5}  {clear,8}  ")
                .Append($"{c.HpLeftBp / 100,3}   {c.MpLeftBp / 100,3}  {c.DamagePerSecond,4}   ")
                .AppendJoin(' ', c.DamageShare.Select(s => $"{s.Source}={s.ShareBp / 100}%"))
                .Append(" | ")
                .AppendJoin(' ', c.Uses.Select(u => $"{u.Skill}={Number((decimal)u.Count / c.Fights, "0.0")}"))
                .Append('\n');
        }

        return text.ToString();
    }

    public static string Verdict(IReadOnlyList<GateCheck> checks)
    {
        var text = new StringBuilder();
        foreach (var c in checks)
        {
            var measure = c.UsedDamagePerSecond ? "damage per second (a win rate is under 50%)" : "median clear time";
            text.Append(c.Passed ? "PASS" : "FAIL")
                .Append($"  {c.Preset,-6} {c.Faster} vs {c.Slower}: {Number(c.GainBp / 100m, "0.0")}% faster, ")
                .Append($"needs {c.NeededBp / 100}%, by {measure}\n");
        }

        return text.Append(checks.All(c => c.Passed) ? "GATE: PASS\n" : "GATE: FAIL\n").ToString();
    }

    private static string Number(decimal value, string format) =>
        value.ToString(format, CultureInfo.InvariantCulture);
}
