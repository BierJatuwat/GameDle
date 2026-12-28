using System.Text;

namespace IdleRpg.Sim;

public static partial class BalanceReport
{
    /// <summary>The counted presets on their own, for the report and the enemies command.</summary>
    public static void Counted(StringBuilder text, BalanceData data)
    {
        List<StudyRow> Of(string study) => data.Studies.Where(s => s.Study == study).ToList();
        decimal At(List<StudyRow> rows, string group) => rows.First(r => r.Group == group).Value;

        var byClass = data.Studies.Where(s => s.Study.StartsWith(Balance.CountedStudy + "-", StringComparison.Ordinal))
            .ToList();
        if (byClass.Count == 0)
        {
            return;
        }

        var classes = byClass.Select(r => r.Group.Split(':')[0]).Distinct().ToList();
        var presets = byClass.Select(r => r.Group.Split(':')[1]).Distinct().ToList();

        text.Append("## preset กำหนดจำนวน (ไม่นับในคะแนน)\n\n");
        text.Append("ด่านสูงสุดเฉลี่ยของ build คลาสเดียว · ในวงเล็บคือต่างจาก squad กี่ % (ติดลบ = ยากกว่า)\n\n");
        foreach (var study in byClass.Select(r => r.Study).Distinct())
        {
            var rows = Of(study);
            text.Append($"### class level {study.Split('L')[1]} (build ต่อคลาส: {N(rows[0].Builds)})\n\n");
            Table(text, presets.Prepend("คลาส").ToArray(), classes.Append("เฉลี่ย").Select(c =>
            {
                decimal Value(string preset) => c == "เฉลี่ย"
                    ? decimal.Round(classes.Average(x => At(rows, $"{x}:{preset}")), 1)
                    : At(rows, $"{c}:{preset}");
                var squad = Value(presets[0]);
                return (IReadOnlyList<string>)presets.Select((p, i) =>
                        i == 0 || squad == 0 ? N(Value(p)) : $"{N(Value(p))} ({Signed((Value(p) - squad) * 100 / squad)}%)")
                    .Prepend(c).ToList();
            }));
        }

        var stats = data.Studies.Where(s => s.Study.StartsWith(Balance.CountedStatStudy + "-", StringComparison.Ordinal))
            .ToList();
        if (stats.Count > 0)
        {
            var names = stats.Select(r => r.Group.Split(':')[2]).Distinct().ToList();
            text.Append($"## ผลของ stat บน preset กำหนดจำนวน (class level 10, build: {N(stats[0].Builds)})\n\n");
            Table(text, names.Prepend("คลาส").Prepend("preset").ToArray(), presets.Skip(1).SelectMany(p =>
                classes.Select(c => (IReadOnlyList<string>)names.Select(n => N(At(stats, $"{c}:{p}:{n}")))
                    .Prepend(c).Prepend(p).ToList())));
        }

        var control = Of(Balance.ControlStudy);
        if (control.Count > 0)
        {
            var skills = control.Select(r => r.Group.Split(':')[0]).Distinct().ToList();
            var on = control.Select(r => r.Group.Split(':')[1]).Distinct().ToList();
            text.Append("## สกิลควบคุมต่อ preset\n\n");
            text.Append("ด่านที่ได้หรือเสียเมื่อใส่สกิลนี้ เทียบกับ build เดียวกันที่ใส่สกิลอื่นแทน (แทน) และที่ปล่อยช่องว่าง (ถอด)\n\n");
            Table(text, on.Prepend("สกิล").ToArray(), skills.SelectMany(s => new[] { ("swapped", "แทน"), ("removed", "ถอด") }
                .Select(mode => (IReadOnlyList<string>)on
                    .Select(p => Signed(At(control, $"{s}:{p}:with") - At(control, $"{s}:{p}:{mode.Item1}")))
                    .Prepend($"{s} ({mode.Item2}, n={N(control.First(r => r.Group.StartsWith(s + ":", StringComparison.Ordinal)).Builds)})")
                    .ToList())));
        }
    }

    private static string Signed(decimal value) =>
        decimal.Round(value, 1).ToString("+0.0;-0.0;0.0", System.Globalization.CultureInfo.InvariantCulture);
}
