using IdleRpg.Core;

namespace IdleRpg.Sim;

public sealed partial class Balance
{
    public const string MobilityStudy = "mobility";

    public static IReadOnlyList<string> MobilitySkills { get; } =
        new[] { "charge", "crashing-leap", "tumble", "misty-step", "rescue", "dimension-door" };

    /// <summary>
    /// Enemy area casts the unit got out of with a mobility skill and was still outside of when they
    /// went off.
    /// </summary>
    public static int CountDodges(IReadOnlyList<BattleEvent> events, int unit) => CountEscapes(events, unit).Dodges;

    /// <summary>Casts the unit dodged and then walked back into, standing there when they went off.</summary>
    public static int CountWalkedBack(IReadOnlyList<BattleEvent> events, int unit) =>
        CountEscapes(events, unit).WalkedBack;

    private static (int Dodges, int WalkedBack) CountEscapes(IReadOnlyList<BattleEvent> events, int unit)
    {
        var enemies = new HashSet<int>();
        var casts = new SortedDictionary<int, (IReadOnlyList<HexCell> Cells, bool Left, bool Back)>();
        var cell = default(HexCell);
        var dodges = 0;
        var walkedBack = 0;
        foreach (var e in events)
        {
            switch (e)
            {
                case SpawnEvent spawn:
                    if (spawn.UnitId == unit)
                    {
                        cell = spawn.Cell;
                    }
                    else if (spawn.Side == Side.Enemy)
                    {
                        enemies.Add(spawn.UnitId);
                    }

                    break;
                case MoveEvent move when move.UnitId == unit:
                    cell = move.To;
                    // A push has no duration: only its own steps count.
                    foreach (var id in casts.Keys.ToList())
                    {
                        var (cells, left, back) = casts[id];
                        casts[id] = (cells, left,
                            back || (left && move.DurationMs > 0 && !cells.Contains(move.From) && cells.Contains(move.To)));
                    }

                    break;
                case JumpEvent jump when jump.UnitId == unit:
                    cell = jump.To;
                    break;
                case MobilityEvent moved when moved.UnitId == unit:
                    cell = moved.To;
                    foreach (var id in casts.Keys.ToList())
                    {
                        var (cells, left, back) = casts[id];
                        casts[id] = (cells, left || (cells.Contains(moved.From) && !cells.Contains(moved.To)), back);
                    }

                    break;
                case CastStartEvent start when enemies.Contains(start.UnitId) && start.Cells.Count > 0:
                    casts[start.UnitId] = (start.Cells, false, false);
                    break;
                case CastInterruptedEvent stopped:
                    casts.Remove(stopped.UnitId);
                    break;
                case CastEvent done when casts.TryGetValue(done.UnitId, out var cast):
                    if (cast.Left && !cast.Cells.Contains(cell))
                    {
                        dodges++;
                    }
                    else if (cast.Back && cast.Cells.Contains(cell))
                    {
                        walkedBack++;
                    }

                    casts.Remove(done.UnitId);
                    break;
            }
        }

        return (dodges, walkedBack);
    }

    // Every sampled build that equips the skill, fought again at the highest stage it wins.
    private IEnumerable<StudyRow> Mobility(
        BalanceOptions options, IReadOnlyList<(string Id, int Level, CharacterBuild Build)> sample,
        IReadOnlyList<BuildResult> results)
    {
        options = options with { Queue = Work(options) };
        var presets = Presets;
        var queued = new List<(string Skill, Task<(int Fights, int Used, int Uses, int Dodges, int Back, int BackSingle)[]> Counts)>();
        foreach (var skill in MobilitySkills)
        {
            var having = Enumerable.Range(0, sample.Count)
                .Where(i => results[i].Skills.Contains(skill, StringComparer.Ordinal))
                .ToList();
            if (having.Count == 0)
            {
                continue;
            }

            queued.Add((skill, Work(options).Add(having.Count, i =>
            {
                var build = sample[having[i]].Build;
                var party = _units.CreateParty(build, build.StartCell!.Value);
                var total = (Fights: 0, Used: 0, Uses: 0, Dodges: 0, Back: 0, BackSingle: 0);
                for (var p = 0; p < presets.Count; p++)
                {
                    var stage = Math.Max(1, results[having[i]].MaxStages[p]);
                    for (var f = 0; f < options.Fights; f++)
                    {
                        options.Queue?.Cancel.ThrowIfCancellationRequested();
                        var events = Fight(party, presets[p], stage, options.Seed + (ulong)f).Events;
                        // The character has id 1.
                        var uses = events.OfType<CastEvent>().Count(c => c.UnitId == 1 && c.SkillId == skill);
                        var back = CountWalkedBack(events, 1);
                        total = (
                            total.Fights + 1, total.Used + (uses > 0 ? 1 : 0), total.Uses + uses,
                            total.Dodges + CountDodges(events, 1), total.Back + back,
                            total.BackSingle + (presets[p] == "single" ? back : 0));
                    }
                }

                return total;
            })));
        }

        foreach (var (skill, task) in queued)
        {
            var counts = task.GetAwaiter().GetResult();
            var having = counts.Length;
            var fights = counts.Sum(c => c.Fights);
            decimal Per(int value, int scale) => decimal.Round((decimal)value * scale / fights, 2);
            yield return new StudyRow(MobilityStudy, $"{skill}:uses", having, Per(counts.Sum(c => c.Uses), 1));
            yield return new StudyRow(MobilityStudy, $"{skill}:used", having, Per(counts.Sum(c => c.Used), 100));
            yield return new StudyRow(MobilityStudy, $"{skill}:dodges", having, Per(counts.Sum(c => c.Dodges), 1));
            yield return new StudyRow(MobilityStudy, $"{skill}:walkedBack", having, counts.Sum(c => c.Back));
            yield return new StudyRow(
                MobilityStudy, $"{skill}:walkedBackSingle", having, counts.Sum(c => c.BackSingle));
        }
    }
}
