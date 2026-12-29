using IdleRpg.Core;

namespace IdleRpg.Sim;

public sealed partial class Balance
{
    /// <summary>
    /// Rows are "plannedStyle-L5" and so on; the group is "Class:style:measure", where the measure is
    /// "score", a preset, or "skills" for how many are equipped.
    /// </summary>
    public const string PlannedStudy = "plannedStyle";

    /// <summary>Pure builds that spend their points toward a heavy or a light loadout.</summary>
    public IEnumerable<StudyRow> PlannedStyles(BalanceOptions options)
    {
        options = options with { Queue = Work(options) };
        var classes = BuildGenerator.Classes;
        var queued = new List<(string Study, string Group, IReadOnlyList<int> Skills, Task<BuildResult[]> Results)>();
        foreach (var level in new[] { 5, 10 })
        {
            for (var c = 0; c < classes.Count; c++)
            {
                foreach (var style in Enum.GetValues<PlannedStyle>())
                {
                    var builds = Enumerable.Range(0, options.StudyBuilds).Select(i =>
                    {
                        var build = _generator.Planned(
                            Rng(options, 1600 + (level * 20) + c, i), "planned", classes[c], level, style);
                        // Its own stream, so both styles of a number get the same stats.
                        return ("planned", level, Statted(options, Rng(options, 1900 + (level * 20) + c, i), level, build));
                    }).ToList();
                    queued.Add((
                        $"{PlannedStudy}-L{level}", $"{classes[c]}:{style.ToString().ToLowerInvariant()}",
                        builds.Select(b => b.Item3.Loadout.Count).ToList(), MeasureAsync(options, builds)));
                }
            }
        }

        foreach (var (study, group, skills, measured) in queued)
        {
            var results = measured.GetAwaiter().GetResult();
            yield return new StudyRow(study, $"{group}:score", skills.Count, Mean(results.Select(r => r.Score)));
            for (var p = 0; p < Presets.Count; p++)
            {
                yield return new StudyRow(
                    study, $"{group}:{Presets[p]}", skills.Count, Mean(results.Select(r => r.MaxStages[p])));
            }

            yield return new StudyRow(study, $"{group}:skills", skills.Count, Mean(skills));
        }
    }
}
