using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Sim;

public sealed record BalanceOptions(ulong Seed, int BuildsPerLevel, int Fights, int Threads)
{
    public IReadOnlyList<int> Levels { get; init; } = new[] { 1, 3, 5, 10 };

    public int MaxStage { get; init; } = 100;

    /// <summary>Builds per composition in the class pair study, per role and per gauge use.</summary>
    public int StudyBuilds { get; init; } = 30;
}

/// <summary>MaxStages follows the presets in the report; Score is their sum.</summary>
public sealed record BuildResult(
    string Id, int Level, string Classes, IReadOnlyList<int> MaxStages, int Score,
    IReadOnlyList<string> Skills, IReadOnlyList<string> Subclasses);

/// <summary>One group in a targeted study, such as a pair of classes.</summary>
public sealed record StudyRow(string Study, string Group, int Builds, decimal Value);

public sealed record BalanceData(
    ulong Seed, int BuildsPerLevel, int Fights, IReadOnlyList<string> Presets,
    IReadOnlyList<BuildResult> Builds, IReadOnlyList<StudyRow> Studies);

/// <summary>Looks for builds that are far too strong or weak (task 19). Changes no numbers.</summary>
public sealed class Balance
{
    public const string PairStudy = "pair";
    public const string GaugeStudy = "sorcererGauge";

    private readonly GameData _data;
    private readonly BuildGenerator _generator;
    private readonly UnitFactory _units;
    private readonly StageFactory _stages;

    public Balance(GameData data)
    {
        _data = data;
        _generator = new BuildGenerator(data);
        _units = new UnitFactory(
            data.Skills, data.ClassStats, data.ClassTiers, data.Combat, new BaseStatCalculator(data.ClassStats),
            data.Companions);
        _stages = new StageFactory(data.Stage, data.Enemies, data.ClassStats.Common, data.Combat);
    }

    private IReadOnlyList<string> Presets => _data.Stage.Presets.Select(p => p.Id).ToList();

    /// <summary>The random sample: at each total level, pure builds of every class and mixed ones.</summary>
    public IReadOnlyList<(string Id, int Level, CharacterBuild Build)> Sample(BalanceOptions options)
    {
        var builds = new List<(string, int, CharacterBuild)>();
        foreach (var level in options.Levels)
        {
            for (var i = 0; i < options.BuildsPerLevel; i++)
            {
                var id = $"L{level}-{i:000}";
                var rng = Rng(options, level, i);
                // Every other build is mixed, once there are two levels to mix.
                var history = level >= 2 && i % 2 == 1
                    ? BuildGenerator.MixedHistory(rng, level)
                    : BuildGenerator.History(rng, (BuildGenerator.Classes[i / 2 % BuildGenerator.Classes.Count], level));
                builds.Add((id, level, _generator.Build(rng, id, history)));
            }
        }

        return builds;
    }

    public BalanceData Run(BalanceOptions options, Action<string>? progress = null)
    {
        progress?.Invoke("random sample");
        var sample = Sample(options);
        var results = Measure(options, sample);
        var studies = new List<StudyRow>();
        progress?.Invoke("class pairs");
        studies.AddRange(Pairs(options));
        progress?.Invoke("sorcerer gauge uses");
        studies.AddRange(GaugeUses(options));
        progress?.Invoke("roles");
        studies.AddRange(Roles(options));
        return new BalanceData(options.Seed, options.BuildsPerLevel, options.Fights, Presets, results, studies);
    }

    private static Pcg32 Rng(BalanceOptions options, int group, int index) =>
        new(options.Seed, (ulong)group * 1_000_000UL + (ulong)index);

    private BuildResult[] Measure(
        BalanceOptions options, IReadOnlyList<(string Id, int Level, CharacterBuild Build)> builds)
    {
        var presets = Presets;
        var results = new BuildResult[builds.Count];
        Parallel.For(0, builds.Count, new ParallelOptions { MaxDegreeOfParallelism = options.Threads }, i =>
        {
            var (id, level, build) = builds[i];
            var party = _units.CreateParty(build, build.StartCell!.Value);
            var stages = presets.Select(p => MaxStage(options, party, p)).ToList();
            var passives = build.LearnedSkillIds()
                .Where(s => _data.Skills.First(d => d.Id == s).Kind == SkillKind.Passive);
            results[i] = new BuildResult(
                id, level, Describe(build), stages, stages.Sum(),
                build.Loadout.Select(l => l.SkillId).Concat(passives).OrderBy(s => s, StringComparer.Ordinal).ToList(),
                build.Subclasses.OrderBy(s => s.Key).SelectMany(s => s.Value).ToList());
        });
        return results;
    }

    private static string Describe(CharacterBuild build) =>
        string.Join(" / ", build.ClassLevels.GroupBy(c => c).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()}"));

    /// <summary>
    /// The highest stage won at least half the time, 0 if not even the first. Found by doubling then
    /// halving, which assumes later stages are never easier.
    /// </summary>
    public int MaxStage(BalanceOptions options, IReadOnlyList<UnitSpec> party, string preset)
    {
        if (!Passes(options, party, preset, 1))
        {
            return 0;
        }

        var won = 1;
        var lost = options.MaxStage + 1;
        for (var step = 1; won + step < lost; step *= 2)
        {
            if (Passes(options, party, preset, won + step))
            {
                won += step;
            }
            else
            {
                lost = won + step;
                break;
            }
        }

        while (lost - won > 1)
        {
            var middle = (won + lost) / 2;
            if (Passes(options, party, preset, middle))
            {
                won = middle;
            }
            else
            {
                lost = middle;
            }
        }

        return won;
    }

    // Stops as soon as half is reached or can no longer be.
    private bool Passes(BalanceOptions options, IReadOnlyList<UnitSpec> party, string preset, int stage)
    {
        var wins = 0;
        for (var i = 0; i < options.Fights; i++)
        {
            if (Fight(party, preset, stage, options.Seed + (ulong)i).Outcome == BattleOutcome.Victory)
            {
                wins++;
            }

            if (wins * 2 >= options.Fights)
            {
                return true;
            }

            if ((i + 1 - wins) * 2 > options.Fights)
            {
                return false;
            }
        }

        return false;
    }

    private BattleResult Fight(IReadOnlyList<UnitSpec> party, string preset, int stage, ulong seed) =>
        BattleEngine.Run(_stages.Create(stage, preset, party, seed));

    private static decimal Mean(IEnumerable<int> values)
    {
        var list = values.ToList();
        return list.Count == 0 ? 0 : decimal.Round((decimal)list.Sum() / list.Count, 1);
    }

    // Each class alone at level 10 and each pair at 5 and 5.
    private IEnumerable<StudyRow> Pairs(BalanceOptions options)
    {
        var classes = BuildGenerator.Classes;
        var groups = classes.Select(c => (Name: c.ToString(), Parts: new[] { (c, 10) }))
            .Concat(classes.SelectMany((a, i) => classes.Skip(i + 1)
                .Select(b => (Name: $"{a}+{b}", Parts: new[] { (a, 5), (b, 5) }))))
            .ToList();
        for (var g = 0; g < groups.Count; g++)
        {
            var builds = Enumerable.Range(0, options.StudyBuilds).Select(i =>
            {
                var rng = Rng(options, 100 + g, i);
                var build = _generator.Build(rng, "pair", BuildGenerator.History(rng, groups[g].Parts));
                return ("pair", 10, build);
            }).ToList();
            yield return new StudyRow(
                PairStudy, groups[g].Name, builds.Count, Mean(Measure(options, builds).Select(r => r.Score)));
        }
    }

    // The same Sorcerers with one gauge use opened ahead of Empowered, at tier V.
    private IEnumerable<StudyRow> GaugeUses(BalanceOptions options)
    {
        foreach (var use in new[] { "empowered", "twinned", "quickened", "heightened" })
        {
            var builds = Enumerable.Range(0, options.StudyBuilds).Select(i =>
            {
                var rng = Rng(options, 200, i);
                var history = BuildGenerator.History(rng, (ClassId.Sorcerer, 10));
                // The same random picks whatever the use, so only the use differs.
                var build = _generator.Build(
                    rng, "gauge", history, subclasses: new Dictionary<ClassId, IReadOnlyList<string>>());
                var picked = use == "empowered" ? Array.Empty<string>() : new[] { use };
                build = build with
                {
                    Subclasses = new Dictionary<ClassId, IReadOnlyList<string>> { [ClassId.Sorcerer] = picked },
                    GaugeUses = picked.Append("empowered").Select(u => new GaugeUseChoice(u)).ToList(),
                };
                return ("gauge", 10, build);
            }).ToList();
            yield return new StudyRow(
                GaugeStudy, use, builds.Count, Mean(Measure(options, builds).Select(r => r.Score)));
        }
    }

    private sealed record Role(string Name, SkillCategory[] Focus, ClassId[] Specialists);

    private static readonly Role[] RoleList =
    {
        new("damage", new[] { SkillCategory.SingleDamage, SkillCategory.AoeDamage, SkillCategory.Finisher },
            new[] { ClassId.Sorcerer, ClassId.Rogue, ClassId.Fighter }),
        new("heal", new[] { SkillCategory.Heal }, new[] { ClassId.Cleric }),
        new("defense", new[] { SkillCategory.Defense }, new[] { ClassId.Fighter, ClassId.Cleric }),
        new("control", new[] { SkillCategory.Control }, new[] { ClassId.Sorcerer }),
    };

    // A pure class built toward one role, measured by what that role does in a squad fight.
    private IEnumerable<StudyRow> Roles(BalanceOptions options)
    {
        const string preset = "squad";
        // Stage 8 is long enough to show a role; 25 is past anyone, so time alive measures toughness.
        foreach (var level in new[] { 5, 10 })
        {
            foreach (var role in RoleList)
            {
                foreach (var classId in role.Specialists.Prepend(ClassId.Bard))
                {
                    var values = new decimal[options.StudyBuilds];
                    var stage = role.Name == "defense" ? 25 : 8;
                    Parallel.For(
                        0, options.StudyBuilds, new ParallelOptions { MaxDegreeOfParallelism = options.Threads }, i =>
                        {
                            var rng = Rng(options, 300 + level, i);
                            var build = _generator.Build(
                                rng, "role", BuildGenerator.History(rng, (classId, level)), role.Focus);
                            var party = _units.CreateParty(build, build.StartCell!.Value);
                            long amount = 0;
                            long time = 0;
                            for (var fight = 0; fight < options.Fights; fight++)
                            {
                                var result = Fight(party, preset, stage, options.Seed + (ulong)fight);
                                amount += Amount(role.Name, result);
                                time += result.DurationMs;
                            }

                            // Toughness is mean time alive; the others are per second of fight.
                            values[i] = role.Name == "defense"
                                ? decimal.Round((decimal)amount / options.Fights / 1000, 3)
                                : time == 0 ? 0 : decimal.Round((decimal)amount * 1000 / time, 3);
                        });
                    yield return new StudyRow(
                        $"role-{role.Name}-L{level}", classId.ToString(), values.Length,
                        decimal.Round(values.Sum() / values.Length, 2));
                }
            }
        }
    }

    // The hero is unit 1. Control counts milliseconds of status put on enemies.
    private static long Amount(string role, BattleResult result)
    {
        const int hero = 1;
        switch (role)
        {
            case "damage":
                return result.Stats[hero - 1].DamageDealt;
            case "heal":
                return result.Events.Sum(e => e switch
                {
                    HealEvent h when h.UnitId == hero => (long)h.Amount,
                    ShieldGainEvent s when s.UnitId == hero => s.Amount,
                    _ => 0,
                });
            case "control":
                return result.Events.Sum(e => e is StatusApplyEvent s && s.UnitId == hero && s.TargetId != hero
                    ? (long)s.DurationMs
                    : 0);
            default:
                return result.Events.OfType<DeathEvent>().FirstOrDefault(d => d.UnitId == hero)?.T
                    ?? result.DurationMs;
        }
    }
}
