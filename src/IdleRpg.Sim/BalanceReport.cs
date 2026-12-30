using System.Globalization;
using System.Text;
using System.Text.Json;
using IdleRpg.Core;

namespace IdleRpg.Sim;

/// <summary>Writes the balance run as Markdown, and compares two saved runs. No clock, no machine names.</summary>
public static partial class BalanceReport
{
    private const int ListLength = 20;
    private const int SkillListLength = 15;
    private const int MinSkillBuilds = 20;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    public static string Save(BalanceData data) => JsonSerializer.Serialize(data, Json);

    public static BalanceData Load(string json) =>
        JsonSerializer.Deserialize<BalanceData>(json, Json)
        ?? throw new ArgumentException("Not a balance data file.");

    private static string N(decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    private static decimal Mean(IReadOnlyCollection<int> values) =>
        values.Count == 0 ? 0 : decimal.Round((decimal)values.Sum() / values.Count, 1);

    private static decimal Median(IReadOnlyList<int> values)
    {
        var sorted = values.OrderBy(v => v).ToList();
        var middle = sorted.Count / 2;
        return sorted.Count % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2m;
    }

    private static void Table(StringBuilder text, IReadOnlyList<string> head, IEnumerable<IReadOnlyList<string>> rows)
    {
        text.Append("| ").Append(string.Join(" | ", head)).Append(" |\n");
        text.Append('|').Append(string.Concat(head.Select(_ => "---|"))).Append('\n');
        foreach (var row in rows)
        {
            text.Append("| ").Append(string.Join(" | ", row)).Append(" |\n");
        }

        text.Append('\n');
    }

    private static bool IsPure(BuildResult build) => !build.Classes.Contains('/');

    private static bool Has(BuildResult build, string classId) =>
        build.Classes.Split('/').Contains(classId, StringComparer.Ordinal);

    /// <summary>Where each build stands among builds of its level: 0 weakest, 100 strongest.</summary>
    public static IReadOnlyDictionary<string, decimal> Percentiles(IReadOnlyList<BuildResult> builds)
    {
        var result = new Dictionary<string, decimal>(StringComparer.Ordinal);
        foreach (var level in builds.GroupBy(b => b.Level))
        {
            var scores = level.Select(b => b.Score).ToList();
            foreach (var build in level)
            {
                var below = scores.Count(s => s < build.Score);
                var same = scores.Count(s => s == build.Score);
                result[build.Id] = decimal.Round((below + same / 2m) * 100 / scores.Count, 1);
            }
        }

        return result;
    }

    public static string Markdown(BalanceData data, string notes)
    {
        var text = new StringBuilder();
        var percentiles = Percentiles(data.Builds);
        var levels = data.Builds.Select(b => b.Level).Distinct().OrderBy(l => l).ToList();

        text.Append("# รายงาน balance\n\n");
        text.Append($"seed {data.Seed} · สุ่ม {data.BuildsPerLevel} build ต่อ level · {data.Fights} ไฟต์ต่อด่าน\n\n");
        text.Append(data.RandomStats
            ? "build สุ่มมี stat เน้น 1–3 ตัว (ยกเว้นการทดลอง stat)\n\n"
            : "build สุ่มไม่มี stat (ยกเว้นการทดลอง stat)\n\n");
        if (data.Quick)
        {
            text.Append("**โหมดเร็ว:** ออกจากด่านเมื่อ 5 ไฟต์แรกออกผลเหมือนกันหมด · เทียบได้กับรายงานโหมดเร็วด้วยกันเท่านั้น\n\n");
        }

        if (data.Only is { } only)
        {
            text.Append($"**รันเฉพาะ:** {string.Join(", ", only)}\n\n");
        }

        text.Append("**ด่านสูงสุด** คือด่านสูงสุดที่ชนะ ≥ 50% (0 = แพ้ตั้งแต่ด่าน 1) ");
        text.Append($"**คะแนน** คือผลรวมด่านสูงสุดของ preset {string.Join(", ", data.Presets)} ");
        text.Append("เทียบกันได้เฉพาะใน level เดียวกัน\n\n");
        if (notes.Length > 0)
        {
            text.Append(notes.Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd('\n')).Append("\n\n");
        }

        ByClass(text, data, levels);
        PureAgainstMixed(text, data, levels);
        Studies(text, data);
        Hazard(text, data, levels);
        Counted(text, data);
        Weapons(text, data);
        Stats(text, data, Balance.StatStudy, "## ผลของ stat\n\n",
            "build คลาสเดียวชุดเดียวกัน ใส่แต้มทั้งหมดลง stat เดียวเทียบกับไม่ใส่ · ");
        Stats(text, data, Balance.StatRefitStudy, "## ผลของ stat เมื่อจัดสกิลใหม่ตามความจุ\n\n",
            "คลาสเดียวและผสมคลาส (multi = ทั้งหมด, multiSpell = สายเวทล้วน, multiBlend = เวทผสมกายภาพ) จัดสกิลใหม่หลังใส่ stat · ");
        Styles(text, data);
        Planned(text, data);
        DamagePerCapacity(text, data);
        Skills(text, data, percentiles);
        Ranking(text, data, levels);
        return text.ToString();
    }

    private static void ByClass(StringBuilder text, BalanceData data, List<int> levels)
    {
        text.Append("## คะแนนต่อคลาส\n\n");
        foreach (var level in levels)
        {
            var builds = data.Builds.Where(b => b.Level == level).ToList();
            text.Append($"### Level {level}\n\n");
            var head = new List<string> { "คลาส", "คลาสเดียว: n", "ต่ำสุด", "กลาง", "สูงสุด", "เฉลี่ย" };
            head.AddRange(data.Presets);
            head.Add("ผสมที่มีคลาสนี้: เฉลี่ย");
            // The classes of the builds, in the order they were first fielded.
            var classes = data.Builds.SelectMany(b => b.Classes.Split('/')).Distinct();
            Table(text, head, classes.Select(c =>
            {
                var pure = builds.Where(b => IsPure(b) && Has(b, c)).ToList();
                var mixed = builds.Where(b => !IsPure(b) && Has(b, c)).Select(b => b.Score).ToList();
                var row = new List<string> { c, pure.Count.ToString(CultureInfo.InvariantCulture) };
                var scores = pure.Select(b => b.Score).ToList();
                row.Add(pure.Count == 0 ? "-" : N(scores.Min()));
                row.Add(pure.Count == 0 ? "-" : N(Median(scores)));
                row.Add(pure.Count == 0 ? "-" : N(scores.Max()));
                row.Add(pure.Count == 0 ? "-" : N(Mean(scores)));
                row.AddRange(data.Presets.Select((_, i) =>
                    pure.Count == 0 ? "-" : N(Mean(pure.Select(b => b.MaxStages[i]).ToList()))));
                row.Add(mixed.Count == 0 ? "-" : N(Mean(mixed)));
                return (IReadOnlyList<string>)row;
            }));
        }
    }

    private static void PureAgainstMixed(StringBuilder text, BalanceData data, List<int> levels)
    {
        text.Append("## คลาสเดียวเทียบผสม\n\n");
        Table(text, new[] { "level", "เดี่ยว: n", "เฉลี่ย", "สูงสุด", "ผสม: n", "เฉลี่ย", "สูงสุด" }, levels.Select(level =>
        {
            var row = new List<string> { N(level) };
            foreach (var pure in new[] { true, false })
            {
                var scores = data.Builds.Where(b => b.Level == level && IsPure(b) == pure).Select(b => b.Score).ToList();
                row.Add(N(scores.Count));
                row.Add(scores.Count == 0 ? "-" : N(Mean(scores)));
                row.Add(scores.Count == 0 ? "-" : N(scores.Max()));
            }

            return (IReadOnlyList<string>)row;
        }));
    }

    private static void Hazard(StringBuilder text, BalanceData data, List<int> levels)
    {
        var rows = data.Studies.Where(s => s.Study.StartsWith(Balance.HazardStudy + "-", StringComparison.Ordinal))
            .ToList();
        if (rows.Count == 0)
        {
            return;
        }

        text.Append("## preset hazard (ไม่นับในคะแนน)\n\n");
        text.Append("ด่านสูงสุดเฉลี่ยของ build ในชุดสุ่มเมื่อเจอ scorcher (จำนวน build ในวงเล็บ)\n\n");
        var groups = rows.Select(r => r.Group).Distinct().ToList();
        Table(text, groups.Prepend("level").ToArray(), levels.Select(level =>
            (IReadOnlyList<string>)groups.Select(g =>
            {
                var row = rows.FirstOrDefault(r => r.Study == $"{Balance.HazardStudy}-L{level}" && r.Group == g);
                return row is null ? "-" : $"{N(row.Value)} ({N(row.Builds)})";
            }).Prepend(N(level)).ToList()));
    }

    private static void Weapons(StringBuilder text, BalanceData data)
    {
        var rows = data.Studies.Where(s => s.Study.StartsWith(Balance.WeaponStudy + "-", StringComparison.Ordinal))
            .ToList();
        if (rows.Count == 0)
        {
            return;
        }

        text.Append("## อาวุธ (weapon)\n\n");
        text.Append("build คลาสเดียว ลงแต้มตามอาวุธที่ถือ: อาวุธเดิมลง STR หมด เทียบกับธนูลง DEX หมด · ด่านสูงสุดเฉลี่ยต่อ preset · คอลัมน์สุดท้ายคือจำนวนสกิลไม่ซ้ำที่ build กลุ่มนั้นได้ใช้จริง\n\n");
        var presets = rows.Select(r => r.Group.Split(':')[2]).Distinct().ToList();
        foreach (var level in rows.GroupBy(r => r.Study))
        {
            text.Append($"### class level {level.Key.Split('L')[1]} (build: {N(level.First().Builds)})\n\n");
            Table(text, presets.Prepend("อาวุธ").Prepend("คลาส").Append("สกิลที่ใช้").ToArray(),
                level.GroupBy(r => string.Join(':', r.Group.Split(':').Take(2))).Select(group =>
                {
                    var row = group.Key.Split(':')
                        .Select((part, i) => i == 0 ? part : part == Balance.OwnWeapon ? "เดิม + STR" : "ธนู + DEX")
                        .ToList();
                    row.AddRange(group.Select(r => N(r.Value)));
                    row.Add(N(group.First().SkillsUsed));
                    return (IReadOnlyList<string>)row;
                }));
        }
    }

    private static void Planned(StringBuilder text, BalanceData data)
    {
        var rows = data.Studies.Where(s => s.Study.StartsWith(Balance.PlannedStudy + "-", StringComparison.Ordinal))
            .ToList();
        if (rows.Count == 0)
        {
            return;
        }

        text.Append("## แบบการลงแต้ม (plannedStyle)\n\n");
        text.Append("คลาสเดียว ไม่ใช้ธนู เลือกเป้าหมายก่อนแล้วลงแต้มตาม: heavy สกิลดาเมจท้ายต้น 3 ตัว, ");
        text.Append("light สกิลต้นต้น 8 ตัว · คะแนน, ด่านสูงสุดเฉลี่ยต่อ preset และจำนวนสกิลที่ใส่\n\n");
        var measures = rows.Select(r => r.Group.Split(':')[2]).Distinct().ToList();
        foreach (var level in rows.GroupBy(r => r.Study))
        {
            text.Append($"### class level {level.Key.Split('L')[1]} (build: {N(level.First().Builds)})\n\n");
            var head = new List<string> { "คลาส", "สาย" };
            head.AddRange(measures.Select(m => m == "score" ? "คะแนน" : m == "skills" ? "จำนวนสกิล" : m));
            Table(text, head, level.GroupBy(r => string.Join(':', r.Group.Split(':').Take(2))).Select(group =>
            {
                var row = group.Key.Split(':').ToList();
                row.AddRange(group.Select(r => N(r.Value)));
                return (IReadOnlyList<string>)row;
            }));
        }
    }

    private static void Studies(StringBuilder text, BalanceData data)
    {
        text.Append("## จุดเสี่ยง\n\n");
        List<StudyRow> Of(string study) => data.Studies.Where(s => s.Study == study).ToList();

        var pairs = Of(Balance.PairStudy);
        if (pairs.Count > 0)
        {
            var alone = pairs.Where(p => !p.Group.Contains('+')).ToDictionary(p => p.Group, p => p.Value, StringComparer.Ordinal);
            text.Append("### สายผสม 5/5 เทียบคลาสเดียว 10 (คะแนนเฉลี่ย)\n\n");
            text.Append("ชนิด atk: Fighter, Rogue = P · Sorcerer, Cleric = M · Bard = ค่าที่สูงกว่า\n\n");
            Table(text, new[] { "คู่", "ชนิด", "คะแนน", "% ของคลาสเดี่ยวเฉลี่ยสองฝั่ง" }, pairs
                .Where(p => p.Group.Contains('+'))
                .OrderByDescending(p => p.Value).ThenBy(p => p.Group, StringComparer.Ordinal)
                .Select(p =>
                {
                    var sides = p.Group.Split('+');
                    var kind = string.Join("+", sides.Select(AtkKind).OrderByDescending(k => k, StringComparer.Ordinal));
                    var baseline = (alone[sides[0]] + alone[sides[1]]) / 2;
                    return (IReadOnlyList<string>)new[]
                    {
                        p.Group, kind, N(p.Value), baseline == 0 ? "-" : N(decimal.Round(p.Value * 100 / baseline, 0)),
                    };
                }));
            Table(text, new[] { "คลาสเดียว 10", "คะแนน" }, alone.OrderByDescending(a => a.Value)
                .ThenBy(a => a.Key, StringComparer.Ordinal)
                .Select(a => (IReadOnlyList<string>)new[] { a.Key, N(a.Value) }));
        }

        var gauges = Of(Balance.GaugeStudy);
        if (gauges.Count > 0)
        {
            text.Append("### Sorcerer 10 (ขั้น V): วิธีใช้ gauge\n\n");
            text.Append("build ชุดเดียวกัน ต่างกันแค่วิธีใช้ที่เปิดก่อน Empowered\n\n");
            var baseline = gauges.First(g => g.Group == "empowered").Value;
            Table(text, new[] { "วิธีใช้", "คะแนน", "% ของ empowered อย่างเดียว" }, gauges.Select(g =>
                (IReadOnlyList<string>)new[]
                {
                    g.Group, N(g.Value), baseline == 0 ? "-" : N(decimal.Round(g.Value * 100 / baseline, 0)),
                }));
        }

        var roles = data.Studies.Where(s => s.Study.StartsWith("role-", StringComparison.Ordinal)).ToList();
        if (roles.Count > 0)
        {
            var stages = string.Join(", ", Of(Balance.RoleStageStudy).Select(s => $"{s.Group} = ด่าน {N(s.Value)}"));
            text.Append("### Bard เทียบตัวจริงในแต่ละหน้าที่ (เป้า 75%)\n\n");
            text.Append("คลาสเดียว เน้นสกิลของหน้าที่นั้น ใน `squad` ด่านใกล้ขีดจำกัดของ level ");
            text.Append($"(ค่ากลางด่านสูงสุดของ build ธรรมดา: {stages})\n\n");
            text.Append("- damage, heal, control เป็นค่าต่อวินาที · control คือมิลลิวินาทีของสถานะที่ใส่ศัตรูต่อวินาที ×1000\n");
            text.Append("- healTotal รวมส่วนที่ล้นเพราะ HP เต็มและโล่ที่ไม่ถูกใช้ · healEffective คือที่ฟื้นหรือรับไว้จริง\n");
            text.Append("- controlHard คือสถานะที่ห้ามขยับ · controlOther คือสถานะและดีบัฟอื่น\n");
            text.Append("- defense คือวินาทีที่อยู่รอด โดยศัตรูเลือดไม่หมด (ตัดที่ 120 วิ) · ");
            text.Append("defenseCapped คือ % ไฟต์ที่ยังรอดตอนหมดเวลา\n\n");
            Table(text, new[] { "หน้าที่", "level", "Bard", "ตัวจริง", "Bard ได้ %" }, roles
                .GroupBy(r => r.Study)
                .Select(group =>
                {
                    var bard = group.First(r => r.Group == "Bard").Value;
                    var others = group.Where(r => r.Group != "Bard").ToList();
                    var best = others.Max(r => r.Value);
                    var parts = group.Key.Split('-');
                    return (IReadOnlyList<string>)new[]
                    {
                        parts[1], parts[2][1..], N(bard),
                        string.Join(", ", others.Select(r => $"{r.Group} {N(r.Value)}")),
                        best == 0 || parts[1] == "defenseCapped" ? "-" : N(decimal.Round(bard * 100 / best, 0)),
                    };
                }));
        }

        var moves = Of(Balance.MobilityStudy);
        if (moves.Count > 0)
        {
            text.Append("### สกิล mobility\n\n");
            text.Append("build ในชุดสุ่มที่ใส่สกิลนั้น สู้ที่ด่านสูงสุดที่ผ่านได้ของแต่ละชุดศัตรู · ");
            text.Append("หลบท่าใหญ่ = ออกจากพื้นที่ที่ศัตรูล็อกไว้ด้วยสกิลเคลื่อนที่ และยังอยู่นอกพื้นที่ตอนท่าลง · ");
            text.Append("เดินกลับไปโดน = หลบออกแล้วเดินกลับเข้าพื้นที่จนยืนอยู่ตอนท่าลง (นับเป็นครั้งรวมทุกไฟต์)\n\n");
            Table(
                text, new[] { "สกิล", "n", "ใช้ต่อไฟต์", "% ไฟต์ที่ได้ใช้", "หลบท่าใหญ่ต่อไฟต์", "เดินกลับไปโดน", "เฉพาะ single" },
                moves.GroupBy(s => s.Group.Split(':')[0]).Select(group =>
                {
                    StudyRow Row(string what) => group.First(s => s.Group == $"{group.Key}:{what}");
                    return (IReadOnlyList<string>)new[]
                    {
                        group.Key, N(Row("uses").Builds), N(Row("uses").Value), N(Row("used").Value),
                        N(Row("dodges").Value), N(Row("walkedBack").Value), N(Row("walkedBackSingle").Value),
                    };
                }));
        }

        var swaps = Of(Balance.SwapStudy);
        if (swaps.Count > 0)
        {
            text.Append("### สลับทีละสกิล (build เดิม ต่างแค่สกิลนั้น)\n\n");
            text.Append("แต้มของสกิลที่เอาออกย้ายไปสกิลอื่น ช่องของมันให้สกิลใช้งานตัวอื่น ");
            text.Append("แต้มที่สกิลอื่นต้องพึ่งยังคงไว้ · ต่างเป็นลบแปลว่าสกิลนั้นแย่กว่าตัวที่มาแทน\n\n");
            Table(
                text, new[] { "สกิล", "n", "มี", "สลับออก", "มี - สลับออก", "% build ที่ดีขึ้นเมื่อสลับออก" },
                swaps.GroupBy(s => s.Group.Split(':')[0]).Select(group =>
                {
                    StudyRow Row(string what) => group.First(s => s.Group == $"{group.Key}:{what}");
                    var with = Row("with");
                    var without = Row("without");
                    return (IReadOnlyList<string>)new[]
                    {
                        group.Key, N(with.Builds), N(with.Value), N(without.Value), N(with.Value - without.Value),
                        N(Row("betterWithout").Value),
                    };
                }));
        }
    }

    // One table per level: the score with no stats, then with every point in each stat alone.
    private static void Stats(StringBuilder text, BalanceData data, string study, string title, string about)
    {
        var rows = data.Studies.Where(s => s.Study.StartsWith(study + "-", StringComparison.Ordinal)).ToList();
        if (rows.Count == 0)
        {
            return;
        }

        text.Append(title);
        text.Append(about);
        text.Append("ตัวเลขคือคะแนนเฉลี่ย ในวงเล็บคือ % ที่เปลี่ยนจากไม่ใส่\n\n");
        foreach (var level in rows.GroupBy(r => r.Study))
        {
            var stats = level.Select(r => r.Group.Split(':')[1]).Distinct().Where(s => s != "none").ToList();
            text.Append($"### class level {level.Key.Split('L')[1]}\n\n");
            var head = new List<string> { "คลาส", "ไม่ใส่" };
            head.AddRange(stats.Select(s => s.ToUpperInvariant()));
            Table(text, head, level.GroupBy(r => r.Group.Split(':')[0]).Select(group =>
            {
                var values = group.ToDictionary(r => r.Group.Split(':')[1], r => r.Value, StringComparer.Ordinal);
                var none = values["none"];
                var row = new List<string> { group.Key, N(none) };
                row.AddRange(stats.Select(s => none == 0
                    ? N(values[s])
                    : $"{N(values[s])} ({(values[s] >= none ? "+" : "")}{N(decimal.Round((values[s] - none) * 100 / none, 0))}%)"));
                return (IReadOnlyList<string>)row;
            }));
        }
    }

    private static void Styles(StringBuilder text, BalanceData data)
    {
        var rows = data.Studies.Where(s => s.Study.StartsWith(Balance.StyleStudy + "-", StringComparison.Ordinal)).ToList();
        if (rows.Count == 0)
        {
            return;
        }

        text.Append("## แบบการจัดชุด\n\n");
        text.Append("build ชุดเดียวกัน แต้มเท่ากัน ต่างกันแค่วิธีเติมความจุ (คะแนนเฉลี่ย) · ");
        text.Append("mixed สุ่มสกิลและขั้น, wide สกิลถูกหลายตัว, tall สกิลแพงขั้นสูง\n\n");
        var styles = rows.Select(r => r.Group.Split(':')[1]).Distinct().ToList();
        var head = new List<string> { "class level", "คลาส" };
        head.AddRange(styles);
        Table(text, head, rows.GroupBy(r => (r.Study, Class: r.Group.Split(':')[0])).Select(group =>
        {
            var row = new List<string> { group.Key.Study.Split('L')[^1], group.Key.Class };
            row.AddRange(styles.Select(s => N(group.First(r => r.Group.EndsWith(":" + s, StringComparison.Ordinal)).Value)));
            return (IReadOnlyList<string>)row;
        }));
    }

    private static void DamagePerCapacity(StringBuilder text, BalanceData data)
    {
        var rows = data.Studies.Where(s => s.Study.StartsWith(Balance.DpsStudy + "-", StringComparison.Ordinal)).ToList();
        if (rows.Count == 0)
        {
            return;
        }

        var skills = rows.GroupBy(r => r.Group)
            .Select(g => (
                Id: g.Key,
                Ranks: g.OrderBy(r => r.Study, StringComparer.Ordinal).ToList(),
                Best: g.Max(r => r.Builds == 0 ? 0 : decimal.Round(r.Value / r.Builds, 2))))
            .OrderByDescending(s => s.Best).ThenBy(s => s.Id, StringComparer.Ordinal)
            .ToList();
        text.Append("## ดาเมจเป้าเดี่ยวต่อความจุ\n\n");
        text.Append("สกิลเลเวล 20 ตัวเดียว ไม่มี passive, gauge หรือ synergy ตีเป้าที่ไม่ตายและไม่ตีกลับ ");
        text.Append("DPS นับเฉพาะดาเมจของสกิลนั้น (ไม่นับตีปกติ) · สกิลวงกว้างจึงดูต่ำกว่าจริงเมื่อมีหลายเป้า · ");
        text.Append("0 แปลว่าสถานการณ์นี้ไม่ทำให้สกิลออก\n\n");
        var head = new List<string> { "สกิล", "DPS ต่อความจุที่ดีที่สุด" };
        head.AddRange(Enumerable.Range(0, skills.Max(s => s.Ranks.Count)).Select(i => $"ขั้น {i}: DPS (ความจุ)"));
        Table(text, head, skills.Select(s =>
        {
            var row = new List<string> { s.Id, N(s.Best) };
            row.AddRange(s.Ranks.Select(r => $"{N(r.Value)} ({r.Builds})"));
            return (IReadOnlyList<string>)row;
        }));
    }

    private static string AtkKind(string classId) => classId switch
    {
        "Fighter" or "Rogue" => "P",
        "Sorcerer" or "Cleric" => "M",
        _ => "max",
    };

    private static void Skills(StringBuilder text, BalanceData data, IReadOnlyDictionary<string, decimal> percentiles)
    {
        var top = data.Builds.Where(b => percentiles[b.Id] >= 95).ToList();
        var bottom = data.Builds.Where(b => percentiles[b.Id] <= 5).ToList();
        var all = data.Builds.SelectMany(b => b.Skills.Concat(b.Subclasses).Select(s => (Skill: s, Build: b)))
            .GroupBy(x => x.Skill, x => x.Build, StringComparer.Ordinal)
            .Select(g => (
                Id: g.Key,
                Builds: g.Count(),
                Top: top.Count(b => g.Contains(b)),
                Bottom: bottom.Count(b => g.Contains(b)),
                Mean: decimal.Round(g.Sum(b => percentiles[b.Id]) / g.Count(), 1)))
            .ToList();

        text.Append("## สกิลใน build บน 5% และล่าง 5%\n\n");
        text.Append($"บน 5% มี {top.Count} build, ล่าง 5% มี {bottom.Count} build (คิดแยกตาม level แล้วรวม) ");
        text.Append("นับสกิลที่ใส่ในช่อง passive ที่เรียน และวิธีใช้ gauge ที่เลือก ");
        text.Append("**percentile เฉลี่ย** 50 คือกลางๆ\n\n");

        var head = new[] { "สกิล", "อยู่ใน build", "บน 5%", "ล่าง 5%", "percentile เฉลี่ย" };
        IReadOnlyList<string> Row((string Id, int Builds, int Top, int Bottom, decimal Mean) s) =>
            new[] { s.Id, N(s.Builds), N(s.Top), N(s.Bottom), N(s.Mean) };

        var known = all.Where(s => s.Builds >= MinSkillBuilds).ToList();
        text.Append($"### สกิลที่มากับ build แรง (ใช้อย่างน้อย {MinSkillBuilds} build)\n\n");
        Table(text, head, known.OrderByDescending(s => s.Mean).ThenBy(s => s.Id, StringComparer.Ordinal)
            .Take(SkillListLength).Select(Row));
        text.Append("### สกิลที่มากับ build อ่อน\n\n");
        Table(text, head, known.OrderBy(s => s.Mean).ThenBy(s => s.Id, StringComparer.Ordinal)
            .Take(SkillListLength).Select(Row));
    }

    private static void Ranking(StringBuilder text, BalanceData data, List<int> levels)
    {
        text.Append("## อันดับ build\n\n");
        text.Append("**ถนัด** คือ preset ที่ build นั้นสูงกว่าค่าเฉลี่ยของ level เดียวกันมากที่สุด\n\n");
        foreach (var level in levels)
        {
            var builds = data.Builds.Where(b => b.Level == level).ToList();
            var means = data.Presets.Select((_, i) => Mean(builds.Select(b => b.MaxStages[i]).ToList())).ToList();
            var ranked = builds.OrderByDescending(b => b.Score).ThenBy(b => b.Id, StringComparer.Ordinal).ToList();
            var head = new List<string> { "อันดับ", "build", "คลาส", "คะแนน" };
            head.AddRange(data.Presets);
            head.AddRange(new[] { "ถนัด", "สกิลและวิธีใช้" });

            IReadOnlyList<string> Row(BuildResult b)
            {
                var row = new List<string> { N(ranked.IndexOf(b) + 1), b.Id, b.Classes, N(b.Score) };
                row.AddRange(b.MaxStages.Select(s => N(s)));
                var best = Enumerable.Range(0, data.Presets.Count).MaxBy(i => b.MaxStages[i] - means[i]);
                row.Add(data.Presets[best]);
                row.Add(string.Join(", ", b.Skills.Concat(b.Subclasses)));
                return row;
            }

            text.Append($"### Level {level}: บนสุด {ListLength}\n\n");
            Table(text, head, ranked.Take(ListLength).Select(Row));
            text.Append($"### Level {level}: ล่างสุด {ListLength}\n\n");
            Table(text, head, ranked.Skip(Math.Max(0, ranked.Count - ListLength)).Select(Row));
        }
    }

    // The studies a report holds, by the part of each row's study name before its level.
    private static IEnumerable<string> Topics(BalanceData data) =>
        data.Studies.Select(s => s.Study.Split('-')[0])
            .Concat(data.Builds.Count > 0 ? new[] { Balance.SampleName } : Array.Empty<string>())
            .Distinct(StringComparer.Ordinal);

    // Numbers from runs that measured differently would read as changes to the game.
    private static void Refuse(string what, string before, string after)
    {
        if (before != after)
        {
            throw new ArgumentException($"เทียบไม่ได้: {what} ต่างกัน (ก่อน {before}, หลัง {after})");
        }
    }

    /// <summary>What changed between two runs, to see the effect of editing numbers.</summary>
    public static string Compare(BalanceData before, BalanceData after)
    {
        Refuse("โหมด", before.Quick ? "เร็ว" : "ละเอียด", after.Quick ? "เร็ว" : "ละเอียด");
        Refuse("build ต่อ level", $"{before.BuildsPerLevel}", $"{after.BuildsPerLevel}");
        Refuse("ไฟต์ต่อด่าน", $"{before.Fights}", $"{after.Fights}");
        Refuse("ขนาดการทดลอง (--study-builds)", $"{before.StudyBuilds}", $"{after.StudyBuilds}");
        var text = new StringBuilder("# เทียบรายงาน balance\n\n");
        if (before.Seed != after.Seed || !before.Presets.SequenceEqual(after.Presets)
            || before.RandomStats != after.RandomStats)
        {
            text.Append("**เตือน:** สองรายงานใช้ค่าการรันต่างกัน ตัวเลขเทียบกันตรงๆ ไม่ได้\n\n");
        }

        var oneSided = Topics(before).Union(Topics(after))
            .Except(Topics(before).Intersect(Topics(after)))
            .OrderBy(t => t, StringComparer.Ordinal)
            .ToList();
        if (oneSided.Count > 0)
        {
            text.Append($"การทดลองที่มีฝั่งเดียว ข้ามไป: {string.Join(", ", oneSided)}\n\n");
        }

        var old = before.Builds.ToDictionary(b => b.Id, StringComparer.Ordinal);
        var same = after.Builds.Where(b => old.ContainsKey(b.Id)).ToList();
        var changed = same.Where(b => b.Score != old[b.Id].Score).ToList();
        text.Append($"build ที่เทียบได้ {same.Count} · คะแนนเปลี่ยน {changed.Count}\n\n");

        text.Append("## คะแนนเฉลี่ยต่อคลาส (คลาสเดียว)\n\n");
        Table(text, new[] { "level", "คลาส", "ก่อน", "หลัง", "ต่าง" },
            same.Where(IsPure).GroupBy(b => (b.Level, b.Classes.Split(' ')[0]))
                .OrderBy(g => g.Key.Level).ThenBy(g => g.Key.Item2, StringComparer.Ordinal)
                .Select(g =>
                {
                    var a = Mean(g.Select(b => old[b.Id].Score).ToList());
                    var b = Mean(g.Select(x => x.Score).ToList());
                    return (IReadOnlyList<string>)new[] { N(g.Key.Level), g.Key.Item2, N(a), N(b), N(b - a) };
                }));

        text.Append("## จุดเสี่ยง\n\n");
        var oldStudies = before.Studies.ToDictionary(s => (s.Study, s.Group), s => s.Value);
        Table(text, new[] { "การทดลอง", "กลุ่ม", "ก่อน", "หลัง", "ต่าง" }, after.Studies
            .Where(s => oldStudies.TryGetValue((s.Study, s.Group), out var v) && v != s.Value)
            .Select(s => (IReadOnlyList<string>)new[]
            {
                s.Study, s.Group, N(oldStudies[(s.Study, s.Group)]), N(s.Value),
                N(s.Value - oldStudies[(s.Study, s.Group)]),
            }));

        text.Append("## build ที่เปลี่ยนมากที่สุด\n\n");
        Table(text, new[] { "build", "คลาส", "ก่อน", "หลัง", "ต่าง" }, changed
            .OrderByDescending(b => Math.Abs(b.Score - old[b.Id].Score)).ThenBy(b => b.Id, StringComparer.Ordinal)
            .Take(ListLength)
            .Select(b => (IReadOnlyList<string>)new[]
            {
                b.Id, b.Classes, N(old[b.Id].Score), N(b.Score), N(b.Score - old[b.Id].Score),
            }));
        return text.ToString();
    }
}
