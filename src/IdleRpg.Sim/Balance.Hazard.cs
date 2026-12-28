using IdleRpg.Core;

namespace IdleRpg.Sim;

public sealed partial class Balance
{
    /// <summary>A preset to test dangerous ground with; it is not part of the score.</summary>
    public const string HazardPreset = "hazard";

    /// <summary>Rows are "hazard-L5" and so on; the group is a class (pure builds) or "mixed".</summary>
    public const string HazardStudy = "hazard";

    private const string Mixed = "mixed";

    // The highest hazard stage of every sampled build, by level and class.
    private IEnumerable<StudyRow> Hazard(
        BalanceOptions options, IReadOnlyList<(string Id, int Level, CharacterBuild Build)> sample)
    {
        if (_data.Stage.Presets.All(p => p.Id != HazardPreset))
        {
            yield break;
        }

        var stages = new int[sample.Count];
        Parallel.For(0, sample.Count, new ParallelOptions { MaxDegreeOfParallelism = options.Threads }, i =>
        {
            var build = sample[i].Build;
            stages[i] = MaxStage(options, _units.CreateParty(build, build.StartCell!.Value), HazardPreset);
        });

        foreach (var level in sample.Select(s => s.Level).Distinct().OrderBy(l => l))
        {
            var rows = Enumerable.Range(0, sample.Count).Where(i => sample[i].Level == level).ToList();
            var groups = BuildGenerator.Classes
                .Select(c => (Name: c.ToString(), Builds: rows.Where(i => sample[i].Build.ClassLevels.All(x => x == c))))
                .Append((Name: Mixed, Builds: rows.Where(i => sample[i].Build.ClassLevels.Distinct().Count() > 1)));
            foreach (var (name, builds) in groups)
            {
                var values = builds.Select(i => stages[i]).ToList();
                if (values.Count > 0)
                {
                    yield return new StudyRow($"{HazardStudy}-L{level}", name, values.Count, Mean(values));
                }
            }
        }
    }
}
