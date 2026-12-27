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
    public static int CountDodges(IReadOnlyList<BattleEvent> events, int unit)
    {
        var enemies = new HashSet<int>();
        var casts = new SortedDictionary<int, (IReadOnlyList<HexCell> Cells, bool Left)>();
        var cell = default(HexCell);
        var dodges = 0;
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
                    break;
                case JumpEvent jump when jump.UnitId == unit:
                    cell = jump.To;
                    break;
                case MobilityEvent moved when moved.UnitId == unit:
                    cell = moved.To;
                    foreach (var id in casts.Keys.ToList())
                    {
                        var (cells, left) = casts[id];
                        casts[id] = (cells, left || (cells.Contains(moved.From) && !cells.Contains(moved.To)));
                    }

                    break;
                case CastStartEvent start when enemies.Contains(start.UnitId) && start.Cells.Count > 0:
                    casts[start.UnitId] = (start.Cells, false);
                    break;
                case CastInterruptedEvent stopped:
                    casts.Remove(stopped.UnitId);
                    break;
                case CastEvent done when casts.TryGetValue(done.UnitId, out var cast):
                    if (cast.Left && !cast.Cells.Contains(cell))
                    {
                        dodges++;
                    }

                    casts.Remove(done.UnitId);
                    break;
            }
        }

        return dodges;
    }

    // Every sampled build that equips the skill, fought again at the highest stage it wins.
    private IEnumerable<StudyRow> Mobility(
        BalanceOptions options, IReadOnlyList<(string Id, int Level, CharacterBuild Build)> sample,
        IReadOnlyList<BuildResult> results)
    {
        var presets = Presets;
        foreach (var skill in MobilitySkills)
        {
            var having = Enumerable.Range(0, sample.Count)
                .Where(i => results[i].Skills.Contains(skill, StringComparer.Ordinal))
                .ToList();
            if (having.Count == 0)
            {
                continue;
            }

            var counts = new (int Fights, int Used, int Uses, int Dodges)[having.Count];
            Parallel.For(0, having.Count, new ParallelOptions { MaxDegreeOfParallelism = options.Threads }, i =>
            {
                var build = sample[having[i]].Build;
                var party = _units.CreateParty(build, build.StartCell!.Value);
                var total = (Fights: 0, Used: 0, Uses: 0, Dodges: 0);
                for (var p = 0; p < presets.Count; p++)
                {
                    var stage = Math.Max(1, results[having[i]].MaxStages[p]);
                    for (var f = 0; f < options.Fights; f++)
                    {
                        var events = Fight(party, presets[p], stage, options.Seed + (ulong)f).Events;
                        // The character has id 1.
                        var uses = events.OfType<CastEvent>().Count(c => c.UnitId == 1 && c.SkillId == skill);
                        total = (
                            total.Fights + 1, total.Used + (uses > 0 ? 1 : 0), total.Uses + uses,
                            total.Dodges + CountDodges(events, 1));
                    }
                }

                counts[i] = total;
            });

            var fights = counts.Sum(c => c.Fights);
            decimal Per(int value, int scale) => decimal.Round((decimal)value * scale / fights, 2);
            yield return new StudyRow(MobilityStudy, $"{skill}:uses", having.Count, Per(counts.Sum(c => c.Uses), 1));
            yield return new StudyRow(MobilityStudy, $"{skill}:used", having.Count, Per(counts.Sum(c => c.Used), 100));
            yield return new StudyRow(MobilityStudy, $"{skill}:dodges", having.Count, Per(counts.Sum(c => c.Dodges), 1));
        }
    }
}
