using System.Diagnostics;
using System.Globalization;
using System.Text;
using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Sim;

/// <summary>
/// The weapons set against each other (task 52): random legal builds at the top level, each fought once with
/// every set of hands and nothing else changed, against every enemy group.
/// </summary>
public static class WeaponStudy
{
    private static readonly string[] Melee = { "ดาบ+โล่", "ดาบ+ดาบ", "มีด+มีด", "ค้อน+โล่", "หอก+โล่", "ดาบใหญ่", "ดาบใหญ่คู่" };
    private const string Bow = "ธนู";
    private static readonly string[] Lines = { "Fighter", "Rogue", "Fighter+Rogue" };
    private static readonly string[] Casters = { "Sorcerer", "Cleric", "Bard" };
    private static readonly string[] CasterHands = { "ดาบใหญ่", "ไม้เท้า", "ไม้กายสิทธิ์" };

    private sealed record Entry(string Line, int Build, string Hands, int[] Stages);

    // Both items of a kind are used, half the builds each; a pair takes the other one in the second hand.
    private static Dictionary<string, (ItemDef Main, ItemDef? Other)> Hands(GameData data, int build, bool caster)
    {
        ItemDef Of(string weapon, int turn)
        {
            var all = data.Items.Items.Where(i => i.Weapon == weapon).ToList();
            return all[(build + turn) % all.Count];
        }

        if (caster)
        {
            return new Dictionary<string, (ItemDef, ItemDef?)>
            {
                ["ดาบใหญ่"] = (Of("greatsword", 0), null),
                ["ไม้เท้า"] = (Of("staff", 0), null),
                ["ไม้กายสิทธิ์"] = (Of("wand", 0), null),
            };
        }

        // The shield is the off-hand piece that asks for VIT.
        var shield = data.Items.Items.First(i => i.Slot == "offhand" && i.Requires.ContainsKey(StatId.Vit));
        return new Dictionary<string, (ItemDef, ItemDef?)>
        {
            ["ดาบ+โล่"] = (Of("sword", 0), shield),
            ["ดาบ+ดาบ"] = (Of("sword", 0), Of("sword", 1)),
            ["มีด+มีด"] = (Of("dagger", 0), Of("dagger", 1)),
            ["ค้อน+โล่"] = (Of("hammer", 0), shield),
            ["หอก+โล่"] = (Of("spear", 0), shield),
            ["ดาบใหญ่"] = (Of("greatsword", 0), null),
            ["ดาบใหญ่คู่"] = (Of("greatsword", 0), Of("greatsword", 1)),
            [Bow] = (Of("bow", 0), null),
        };
    }

    public static string Run(GameData data, BalanceOptions options, int builds, Action<string> say)
    {
        var watch = Stopwatch.StartNew();
        var generator = new BuildGenerator(data);
        var scorer = new BuildScorer(data);
        var presets = scorer.Presets.ToList();
        var work = new List<(string Line, int Build, string Hands, IReadOnlyList<UnitSpec> Party)>();
        var lines = Lines.Concat(Casters).ToList();
        for (var l = 0; l < lines.Count; l++)
        {
            var caster = Casters.Contains(lines[l]);
            for (var b = 0; b < builds; b++)
            {
                var rng = new Pcg32(options.Seed * 1000003UL + (ulong)(l * 10000 + b));
                var made = generator.Armed(rng, $"w-{l}-{b}", lines[l], Hands(data, b, caster));
                work.AddRange(made.Select(m => (lines[l], b, m.Key, scorer.Party(m.Value))));
            }
        }

        var measured = new Entry[work.Count];
        var done = 0;
        Parallel.For(0, work.Count, new ParallelOptions { MaxDegreeOfParallelism = options.Threads }, i =>
        {
            var (line, build, hands, party) = work[i];
            var stages = presets.Select(p => scorer.Measure(options, party, p).Stage).ToArray();
            measured[i] = new Entry(line, build, hands, stages);
            var count = Interlocked.Increment(ref done);
            if (count % 200 == 0)
            {
                say($"{watch.Elapsed.TotalSeconds:0}s {count}/{work.Count}");
            }
        });

        return Report(measured, presets, options, builds, watch.Elapsed)
            + Combos(data, options, generator, scorer, presets, builds);
    }

    // Skills that strike many times or set themselves ready again, with the heaviest pair of hands and,
    // to tell the pair's part from the skills' own, with sword and shield on the same build.
    private static string Combos(
        GameData data, BalanceOptions options, BuildGenerator generator, BuildScorer scorer,
        IReadOnlyList<string> presets, int builds)
    {
        var risky = new[] { "whirlwind", "rampage", "thousand-cuts" };
        // Each with what must be learnt first.
        var wanted = new[] { "power-strike", "execute", "thousand-cuts", "cleave", "whirlwind", "rampage" };
        var compared = new[] { "ดาบใหญ่คู่", "ดาบ+โล่" };
        var casts = new Dictionary<(string, string), int>();
        var loops = new Dictionary<(string, string), int>();
        var equipped = new Dictionary<(string, string), int>();
        var ends = compared.ToDictionary(h => h, _ => (Fights: 0, Timeouts: 0, Longest: 0));
        static void Count(Dictionary<(string, string), int> of, string hands, string skill) =>
            of[(hands, skill)] = of.GetValueOrDefault((hands, skill)) + 1;

        for (var b = 0; b < builds; b++)
        {
            var rng = new Pcg32(options.Seed * 1000003UL + (ulong)(90000 + b));
            var armed = generator.Armed(rng, $"c-{b}", "Fighter", Hands(data, b, false), wanted);
            if (compared.Any(h => !armed.ContainsKey(h)))
            {
                continue;
            }

            foreach (var hands in compared)
            {
                // The three themselves are what is equipped, whatever the build chose, in every build that
                // learnt them and has the room.
                var build = armed[hands];
                var queue = new List<LoadoutEntry>();
                foreach (var id in risky.Where(r => build.LevelOf(r) > 0))
                {
                    var with = build with { Loadout = queue.Append(new LoadoutEntry(id)).ToList() };
                    if (generator.Problems(with).Count == 0)
                    {
                        queue = with.Loadout.ToList();
                    }
                }

                build = build with { Loadout = queue };
                var party = scorer.Party(build);
                foreach (var skill in party[0].Skills.Where(s => risky.Contains(s.Def.Id)))
                {
                    Count(equipped, hands, skill.Def.Id);
                }

                // Both an easy stage, where kills come fast, and one where the fight runs long.
                foreach (var stage in new[] { 20, 60 })
                {
                    foreach (var preset in presets)
                    {
                        var result = scorer.Fight(party, preset, stage, options.Seed + (ulong)b);
                        var (fights, timeouts, longest) = ends[hands];
                        ends[hands] = (
                            fights + 1,
                            timeouts + result.Events.OfType<EndEvent>().Count(e => e.Reason == EndReason.Timeout),
                            Math.Max(longest, result.Events.Count));
                        foreach (var cast in result.Events.OfType<CastEvent>()
                            .Where(c => c.UnitId == 1 && risky.Contains(c.SkillId)))
                        {
                            Count(casts, hands, cast.SkillId);
                        }

                        foreach (var loop in WatchList.Loops(
                            WatchRules.Default, party[0], result.Events, build.Name, preset))
                        {
                            if (risky.Contains(loop.Skill))
                            {
                                Count(loops, hands, loop.Skill);
                            }
                        }
                    }
                }
            }
        }

        var text = new StringBuilder();
        text.AppendLine();
        text.AppendLine("## คอมโบเสี่ยงกับดาบใหญ่คู่");
        text.AppendLine();
        text.AppendLine("Fighter ล้วนที่เรียน Whirlwind, Rampage และ Thousand Cuts เท่าที่แต้มและความจุให้ สู้ด่าน 20 และ 60 กับทุกกลุ่ม "
            + "เทียบกับ build เดียวกันที่ถือดาบ+โล่");
        text.AppendLine();
        text.AppendLine($"| มือ | ไฟต์ | หมดเวลา | event สูงสุดต่อไฟต์ | {string.Join(" | ", risky.Select(r => $"{r}: ใส่ / ร่าย / ไฟต์ที่ loop"))} |");
        text.AppendLine($"|---|---:|---:|---:|{string.Concat(risky.Select(_ => "---:|"))}");
        foreach (var hands in compared)
        {
            var cells = risky.Select(r => $"{equipped.GetValueOrDefault((hands, r))} / "
                + $"{casts.GetValueOrDefault((hands, r))} / {loops.GetValueOrDefault((hands, r))}");
            var (fights, timeouts, longest) = ends[hands];
            text.AppendLine($"| {hands} | {fights} | {timeouts} | {longest} | {string.Join(" | ", cells)} |");
        }

        return text.ToString();
    }

    private static decimal Mean(IReadOnlyList<decimal> values) => values.Count == 0 ? 0 : values.Sum() / values.Count;

    // The mean and half the width of its 95% interval.
    private static string Interval(IReadOnlyList<decimal> values)
    {
        if (values.Count < 2)
        {
            return "–";
        }

        var mean = Mean(values);
        var variance = values.Sum(v => (v - mean) * (v - mean)) / (values.Count - 1);
        var half = 1.96m * (decimal)Math.Sqrt((double)(variance / values.Count));
        return $"{Number(mean)} ± {Number(half)}";
    }

    private static string Number(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);

    private static decimal Average(Entry e) => (decimal)e.Stages.Sum() / e.Stages.Length;

    // Build by build, how far the first set of hands is ahead of the second, over the groups given.
    private static List<decimal> Gaps(
        IReadOnlyList<Entry> all, string line, string one, string other, Func<Entry, decimal> value)
    {
        var second = all.Where(e => e.Line == line && e.Hands == other).ToDictionary(e => e.Build);
        return all.Where(e => e.Line == line && e.Hands == one && second.ContainsKey(e.Build))
            .Select(e => value(e) - value(second[e.Build]))
            .ToList();
    }

    private static string Report(
        IReadOnlyList<Entry> all, IReadOnlyList<string> presets, BalanceOptions options, int builds, TimeSpan time)
    {
        var text = new StringBuilder();
        var hands = Melee.Append(Bow).ToList();
        text.AppendLine($"seed {options.Seed} · สายละ {builds} build · {options.Fights} ไฟต์ต่อด่าน · "
            + $"ใช้เวลา {time.TotalMinutes.ToString("0.0", CultureInfo.InvariantCulture)} นาที");
        text.AppendLine();
        text.AppendLine("## ด่านเฉลี่ยรวม 12 กลุ่ม (ช่วงเชื่อมั่น 95%)");
        text.AppendLine();
        text.AppendLine($"| มือ | {string.Join(" | ", Lines)} |");
        text.AppendLine($"|---|{string.Concat(Lines.Select(_ => "---:|"))}");
        foreach (var h in hands)
        {
            var cells = Lines.Select(l =>
            {
                var of = all.Where(e => e.Line == l && e.Hands == h).Select(Average).ToList();
                return of.Count == 0 ? "ถือไม่ได้" : $"{Interval(of)} ({of.Count})";
            });
            text.AppendLine($"| {h} | {string.Join(" | ", cells)} |");
        }

        // Per group: each build set against its own sword and shield, so that who may hold what does not decide.
        var table = presets.Select((_, p) => hands.ToDictionary(h => h, h => Mean(Lines
            .SelectMany(l => Gaps(all, l, h, "ดาบ+โล่", e => e.Stages[p])).ToList()))).ToList();
        text.AppendLine();
        text.AppendLine("## ต่อกลุ่มศัตรู: ด่านที่ต่างจากดาบ+โล่ของ build เดียวกัน (เฉลี่ยทั้งสามสาย)");
        text.AppendLine();
        text.AppendLine($"| กลุ่ม | {string.Join(" | ", hands)} | ดีที่สุด |");
        text.AppendLine($"|---|{string.Concat(hands.Select(_ => "---:|"))}---|");
        for (var p = 0; p < presets.Count; p++)
        {
            var best = hands.OrderByDescending(h => table[p][h]).First();
            text.AppendLine($"| {presets[p]} | {string.Join(" | ", hands.Select(h => Number(table[p][h])))} | {best} |");
        }

        text.AppendLine();
        text.AppendLine("## เป้า");
        text.AppendLine();
        text.AppendLine("| เป้า | ค่าที่วัดได้ | ผล |");
        text.AppendLine("|---|---|---|");

        var first = Gaps(all, "Fighter", "ดาบใหญ่", "ดาบ+โล่", Average);
        text.AppendLine($"| 1. Fighter ล้วน: ดาบใหญ่ − ดาบ+โล่ อยู่ใน 0 ถึง 1.5 | {Interval(first)} | "
            + $"{Passed(Mean(first) >= 0 && Mean(first) <= 1.5m)} |");

        decimal Fighter(string h) => Mean(all.Where(e => e.Line == "Fighter" && e.Hands == h).Select(Average).ToList());
        var next = hands.Where(h => h != "ดาบใหญ่คู่").OrderByDescending(Fighter).First();
        var second = Gaps(all, "Fighter", "ดาบใหญ่คู่", next, Average);
        text.AppendLine($"| 2. ดาบใหญ่คู่ดีกว่าแบบรองลงมา ({next}) ไม่เกิน 2 | {Interval(second)} | "
            + $"{Passed(Mean(second) <= 2m)} |");

        var near = Melee.ToDictionary(h => h, h => table.Count(row => row[h] >= row.Values.Max() - 1m));
        text.AppendLine($"| 3. อาวุธประชิดทุกชนิดดีที่สุดหรือห่างไม่เกิน 1 ด่าน อย่างน้อย 2 กลุ่ม | "
            + $"{string.Join(" · ", near.Select(n => $"{n.Key} {n.Value}"))} | {Passed(near.Values.All(n => n >= 2))} |");

        var wins = hands.ToDictionary(h => h, h => table.Count(row => row[h] >= row.Values.Max()));
        text.AppendLine($"| 4. ไม่มีอาวุธดีที่สุดเกิน 7 กลุ่ม | "
            + $"{string.Join(" · ", wins.Where(w => w.Value > 0).Select(w => $"{w.Key} {w.Value}"))} | "
            + $"{Passed(wins.Values.All(w => w <= 7))} |");

        var casters = new List<string>();
        var fine = true;
        foreach (var line in Casters)
        {
            var best = CasterHands.Skip(1).OrderByDescending(h =>
                Mean(all.Where(e => e.Line == line && e.Hands == h).Select(Average).ToList())).First();
            var gap = Gaps(all, line, "ดาบใหญ่", best, Average);
            casters.Add($"{line}: ดาบใหญ่ − {best} = {Interval(gap)}");
            fine &= gap.Count > 0 && Mean(gap) <= 0;
        }

        text.AppendLine($"| 5. นักเวทถือดาบใหญ่ไม่ดีกว่าไม้เท้าหรือไม้กายสิทธิ์ | {string.Join(" · ", casters)} | {Passed(fine)} |");
        return text.ToString();
    }

    private static string Passed(bool yes) => yes ? "ผ่าน" : "**ไม่ผ่าน**";
}
