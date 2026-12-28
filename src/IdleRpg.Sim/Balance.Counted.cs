using IdleRpg.Core;

namespace IdleRpg.Sim;

/// <summary>The presets with counted enemies (task 29). None of them is part of the score.</summary>
public sealed partial class Balance
{
    /// <summary>Rows are "counted-L5" and so on; the group is "Class:preset", squad included.</summary>
    public const string CountedStudy = "counted";

    /// <summary>Rows are "countedStat-L10"; the group is "Class:preset:stat".</summary>
    public const string CountedStatStudy = "countedStat";

    /// <summary>
    /// The group is "skill:preset:with", "skill:preset:swapped" or "skill:preset:removed": the same
    /// builds with the skill, with another in its place, and with the slot left empty.
    /// </summary>
    public const string ControlStudy = "control";

    public static IReadOnlyList<string> ControlSkills { get; } = new[] { "sleep", "hold-person", "knock-out" };

    // The presets every control skill is also measured on, beside the counted ones.
    private static readonly string[] ControlReference = { "swarm", "squad", "duo", "single" };

    private const string Reference = "squad";

    private static readonly int[] CountedLevels = { 5, 10 };

    private IReadOnlyList<string> CountedPresets =>
        _data.Stage.Presets.Where(p => p.Composition.Any(c => c.Count > 0)).Select(p => p.Id).ToList();

    public IEnumerable<StudyRow> CountedStudies(BalanceOptions options) =>
        CountedPresets.Count == 0
            ? Enumerable.Empty<StudyRow>()
            : ByClassAndPreset(options).Concat(CountedStats(options)).Concat(Controls(options));

    private List<CharacterBuild> PureBuilds(BalanceOptions options, int level, int classIndex)
    {
        var classId = BuildGenerator.Classes[classIndex];
        return Enumerable.Range(0, options.StudyBuilds).Select(i =>
        {
            var rng = Rng(options, 1100 + (level * 10) + classIndex, i);
            return _generator.Build(rng, "counted", BuildGenerator.History(rng, (classId, level)));
        }).ToList();
    }

    private IEnumerable<StudyRow> ByClassAndPreset(BalanceOptions options)
    {
        var presets = CountedPresets.Prepend(Reference).ToList();
        foreach (var level in CountedLevels)
        {
            for (var c = 0; c < BuildGenerator.Classes.Count; c++)
            {
                var stages = Stages(options, PureBuilds(options, level, c), presets);
                for (var p = 0; p < presets.Count; p++)
                {
                    yield return new StudyRow(
                        $"{CountedStudy}-L{level}", $"{BuildGenerator.Classes[c]}:{presets[p]}", stages.Length,
                        Mean(stages.Select(s => s[p])));
                }
            }
        }
    }

    // Every point in one stat, on each counted preset.
    private IEnumerable<StudyRow> CountedStats(BalanceOptions options)
    {
        const int level = 10;
        var presets = CountedPresets;
        for (var c = 0; c < BuildGenerator.Classes.Count; c++)
        {
            var plain = PureBuilds(options, level, c);
            foreach (var stat in Enum.GetValues<StatId>().Cast<StatId?>().Prepend(null))
            {
                var builds = stat is { } id
                    ? plain.Select(b => _generator.WithStats(b, options.CharacterLevels[level], new[] { id })).ToList()
                    : plain;
                var stages = Stages(options, builds, presets);
                for (var p = 0; p < presets.Count; p++)
                {
                    var group = $"{BuildGenerator.Classes[c]}:{presets[p]}:{stat?.ToString().ToLowerInvariant() ?? NoStat}";
                    yield return new StudyRow(
                        $"{CountedStatStudy}-L{level}", group, stages.Length, Mean(stages.Select(s => s[p])));
                }
            }
        }
    }

    private IEnumerable<StudyRow> Controls(BalanceOptions options)
    {
        var known = _data.Stage.Presets.Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        var presets = ControlReference.Where(known.Contains).Concat(CountedPresets).ToList();
        for (var s = 0; s < ControlSkills.Count; s++)
        {
            var skill = ControlSkills[s];
            var with = new List<CharacterBuild>();
            var swapped = new List<CharacterBuild>();

            // Random builds of class level 5 and 10 until enough of them equip the skill.
            for (var i = 0; i < options.StudyBuilds * 200 && with.Count < options.StudyBuilds * 2; i++)
            {
                var rng = Rng(options, 1300 + s, i);
                var level = CountedLevels[i % CountedLevels.Length];
                var history = i % 4 < 2
                    ? BuildGenerator.MixedHistory(rng, level)
                    : BuildGenerator.History(rng, (BuildGenerator.Classes[i / 4 % BuildGenerator.Classes.Count], level));
                var build = _generator.Build(rng, "control", history);
                if (build.Loadout.All(l => l.SkillId != skill))
                {
                    continue;
                }

                if (_generator.Swap(Rng(options, 1400 + s, i), build, skill) is { } other)
                {
                    with.Add(build);
                    swapped.Add(other);
                }
            }

            if (with.Count == 0)
            {
                continue;
            }

            var removed = with
                .Select(b => b with { Loadout = b.Loadout.Where(l => l.SkillId != skill).ToList() })
                .ToList();
            foreach (var (mode, builds) in new[] { ("with", with), ("swapped", swapped), ("removed", removed) })
            {
                var stages = Stages(options, builds, presets);
                for (var p = 0; p < presets.Count; p++)
                {
                    yield return new StudyRow(
                        ControlStudy, $"{skill}:{presets[p]}:{mode}", stages.Length, Mean(stages.Select(x => x[p])));
                }
            }
        }
    }

    // The highest stage of every build on every preset asked for.
    private int[][] Stages(BalanceOptions options, IReadOnlyList<CharacterBuild> builds, IReadOnlyList<string> presets)
    {
        var stages = new int[builds.Count][];
        Parallel.For(0, builds.Count, new ParallelOptions { MaxDegreeOfParallelism = options.Threads }, i =>
        {
            var party = _units.CreateParty(builds[i], builds[i].StartCell!.Value);
            stages[i] = presets.Select(p => MaxStage(options, party, p)).ToArray();
        });
        return stages;
    }
}
