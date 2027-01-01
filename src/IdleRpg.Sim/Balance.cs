using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Sim;

public sealed record BalanceOptions(ulong Seed, int BuildsPerLevel, int Fights, int Threads)
{
    public IReadOnlyList<int> Levels { get; init; } = new[] { 1, 3, 5, 10 };

    public int MaxStage { get; init; } = 100;

    /// <summary>Asked between fights: whoever started the measurement wants no more of it.</summary>
    public CancellationToken Stop { get; init; }

    /// <summary>Builds per composition in the class pair study, per role and per gauge use.</summary>
    public int StudyBuilds { get; init; } = 30;

    /// <summary>Gives every random build stats on one to three of them; off, none has any.</summary>
    public bool RandomStats { get; init; }

    /// <summary>
    /// Leaves a stage as soon as its first five fights all end the same way. Quicker, and a few
    /// numbers move by a little, so such a report is compared only with another like it.
    /// </summary>
    public bool Quick { get; init; }

    /// <summary>The studies to run, by the names in <see cref="Balance.StudyNames"/>; null runs all.</summary>
    public IReadOnlyList<string>? Only { get; init; }

    // The queue of the run under way, so that all its studies share the same threads.
    internal WorkQueue? Queue { get; init; }

    /// <summary>Character level that goes with each total class level.</summary>
    public IReadOnlyDictionary<int, int> CharacterLevels { get; init; } =
        new Dictionary<int, int> { [1] = 10, [3] = 26, [5] = 41, [10] = 80 };
}

/// <summary>MaxStages follows the presets in the report; Score is their sum.</summary>
public sealed record BuildResult(
    string Id, int Level, string Classes, IReadOnlyList<int> MaxStages, int Score,
    IReadOnlyList<string> Skills, IReadOnlyList<string> Subclasses);

/// <summary>One group in a targeted study, such as a pair of classes.</summary>
public sealed record StudyRow(string Study, string Group, int Builds, decimal Value)
{
    /// <summary>The weapon study only: different skills its builds used with that weapon.</summary>
    public int SkillsUsed { get; init; }
}

public sealed record BalanceData(
    ulong Seed, int BuildsPerLevel, int Fights, IReadOnlyList<string> Presets,
    IReadOnlyList<BuildResult> Builds, IReadOnlyList<StudyRow> Studies)
{
    public bool RandomStats { get; init; }

    // The three below are missing from older files, which were all thorough, complete and of 30.
    public bool Quick { get; init; }

    public int StudyBuilds { get; init; } = 30;

    /// <summary>The studies asked for, or null for all of them.</summary>
    public IReadOnlyList<string>? Only { get; init; }
}

/// <summary>Looks for builds that are far too strong or weak (task 19). Changes no numbers.</summary>
public sealed partial class Balance
{
    public const string PairStudy = "pair";
    public const string GaugeStudy = "sorcererGauge";
    public const string SwapStudy = "swap";
    public const string RoleStageStudy = "roleStage";

    /// <summary>Rows are "stat-L5" and so on; the group is "Class:none" or "Class:str".</summary>
    public const string StatStudy = "stat";

    /// <summary>
    /// Like <see cref="StatStudy"/>, but each build equips again after the stat goes in, so what INT
    /// adds to capacity is used. Groups are a class, or "multi", "multiSpell" and "multiBlend".
    /// </summary>
    public const string StatRefitStudy = "statRefit";

    private const string NoStat = "none";

    /// <summary>Rows are "loadoutStyle-L5" and so on; the group is "Class:mixed".</summary>
    public const string StyleStudy = "loadoutStyle";

    /// <summary>Rows are "dps-rank0" and so on; Builds holds the capacity cost, Value the damage a second.</summary>
    public const string DpsStudy = "dps";

    private const int DpsSkillLevel = 20;

    private const int DpsClassLevels = 10;

    /// <summary>Skills whose worth is measured by swapping each one out of builds that have it.</summary>
    public static IReadOnlyList<string> SwappedSkills { get; } =
        new[]
        {
            "sleep", "hold-person", "font-of-magic", "elemental-affinity", "thunderwave",
            "charge", "crashing-leap", "tumble", "misty-step", "rescue", "dimension-door",
        };

    // Enemies in a toughness run never run out.
    private const int EndlessHp = 100_000_000;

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
            data.Companions, data.Stats, data.Weapons);
        _stages = new StageFactory(data.Stage, data.Enemies, data.ClassStats.Common, data.Combat);
    }

    // The presets a score adds up: neither the hazard one nor those with counted enemies, so that
    // a score compares with older reports.
    private IReadOnlyList<string> Presets =>
        _data.Stage.Presets.Select(p => p.Id).Where(p => p != HazardPreset && !CountedPresets.Contains(p)).ToList();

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
                    ? _generator.MixedHistory(rng, level)
                    : BuildGenerator.History(rng, (_generator.Classes[i / 2 % _generator.Classes.Count], level));
                builds.Add((id, level, Statted(options, rng, level, _generator.Build(rng, id, history))));
            }
        }

        return builds;
    }

    public const string SampleName = "sample";

    private const string RoleName = "role";

    private const string CountedName = CountedStudy;

    /// <summary>What --only takes. The order is the order of the rows in balance.json.</summary>
    public static IReadOnlyList<string> StudyNames { get; } = new[]
    {
        SampleName, PairStudy, GaugeStudy, RoleName, SwapStudy, MobilityStudy, HazardStudy, CountedName, WeaponStudy,
        StatStudy, StatRefitStudy, StyleStudy, PlannedStudy, DpsStudy,
    };

    /// <summary>
    /// Every study, or those in <see cref="BalanceOptions.Only"/> with what they need. All their work
    /// goes through one queue. Cancelling throws, and nothing is returned.
    /// </summary>
    public BalanceData Run(
        BalanceOptions options, Action<BalanceProgress>? progress = null, CancellationToken cancel = default)
    {
        var only = options.Only;
        if (only?.FirstOrDefault(name => !StudyNames.Contains(name)) is { } unknown)
        {
            throw new ArgumentException($"Unknown study '{unknown}'. Studies: {string.Join(", ", StudyNames)}.");
        }

        bool Wanted(string name) => only is null || only.Contains(name);
        var queue = new WorkQueue(options.Threads, cancel, progress);
        options = options with { Queue = queue };

        // Swaps and mobility start from how the random sample did; hazard only needs its builds.
        var measure = Wanted(SampleName) || Wanted(SwapStudy) || Wanted(MobilityStudy);
        var sample = measure || Wanted(HazardStudy) ? Sample(options) : Array.Empty<(string, int, CharacterBuild)>();
        var results = measure ? MeasureAsync(options, sample) : Task.FromResult(Array.Empty<BuildResult>());

        var studies = new (string Name, Func<IEnumerable<StudyRow>> Rows)[]
        {
            (PairStudy, () => Pairs(options)),
            (GaugeStudy, () => GaugeUses(options)),
            (RoleName, () => Roles(options)),
            (SwapStudy, () => Swaps(options, sample, results.GetAwaiter().GetResult())),
            (MobilityStudy, () => Mobility(options, sample, results.GetAwaiter().GetResult())),
            (HazardStudy, () => Hazard(options, sample)),
            (CountedName, () => CountedStudies(options)),
            (WeaponStudy, () => Weapons(options)),
            (StatStudy, () => StatEffects(options)),
            (StatRefitStudy, () => StatRefits(options)),
            (StyleStudy, () => Styles(options)),
            (PlannedStudy, () => PlannedStyles(options)),
            (DpsStudy, () => DamagePerCapacity(options)),
        };

        // Each study has a thread of its own that only queues work and waits for it.
        var running = studies.Where(study => Wanted(study.Name)).Select(study => Task.Factory.StartNew(
            () =>
            {
                var rows = study.Rows().ToList();
                queue.Finished(study.Name);
                return rows;
            },
            cancel, TaskCreationOptions.LongRunning, TaskScheduler.Default)).ToArray();
        // Everything is waited for, so that nothing is still running once a cancel is thrown.
        Task.WhenAll(running.Append<Task>(results)).GetAwaiter().GetResult();
        var measured = results.Result;
        var found = running.SelectMany(task => task.Result).ToList();

        return new BalanceData(options.Seed, options.BuildsPerLevel, options.Fights, Presets, measured, found)
        {
            RandomStats = options.RandomStats,
            Quick = options.Quick,
            StudyBuilds = options.StudyBuilds,
            Only = only is null ? null : StudyNames.Where(only.Contains).ToList(),
        };
    }

    private static WorkQueue Work(BalanceOptions options) => options.Queue ?? new WorkQueue(options.Threads);

    // Called after the build's own picks, so the same seed gives the same picks with or without stats.
    private CharacterBuild Statted(BalanceOptions options, Pcg32 rng, int level, CharacterBuild build) =>
        options.RandomStats ? _generator.WithRandomStats(rng, build, options.CharacterLevels[level]) : build;

    /// <summary>The same single-class builds with no stats, then with every point in one stat at a time.</summary>
    public IEnumerable<StudyRow> StatEffects(BalanceOptions options)
    {
        options = options with { Queue = Work(options) };
        var classes = _generator.Classes;
        var queued = new List<(string Study, string Group, Task<BuildResult[]> Results)>();
        foreach (var level in new[] { 5, 10 })
        {
            for (var c = 0; c < classes.Count; c++)
            {
                var plain = Enumerable.Range(0, options.StudyBuilds).Select(i =>
                {
                    var rng = Rng(options, 600 + (level * 10) + c, i);
                    return _generator.Build(rng, "stat", BuildGenerator.History(rng, (classes[c], level)));
                }).ToList();
                foreach (var stat in Enum.GetValues<StatId>().Cast<StatId?>().Prepend(null))
                {
                    var builds = plain.Select(build => ("stat", level, stat is { } id
                        ? _generator.WithStats(build, options.CharacterLevels[level], new[] { id })
                        : build)).ToList();
                    var group = $"{classes[c]}:{stat?.ToString().ToLowerInvariant() ?? NoStat}";
                    queued.Add(($"{StatStudy}-L{level}", group, MeasureAsync(options, builds)));
                }
            }
        }

        foreach (var row in Scores(queued))
        {
            yield return row;
        }
    }

    // One row per queued group: the mean score of its builds.
    private static IEnumerable<StudyRow> Scores(IEnumerable<(string Study, string Group, Task<BuildResult[]> Results)> queued)
    {
        foreach (var (study, group, results) in queued)
        {
            var measured = results.GetAwaiter().GetResult();
            yield return new StudyRow(study, group, measured.Length, Mean(measured.Select(r => r.Score)));
        }
    }

    /// <summary>Single-class and multiclass builds with every point in one stat, skills re-equipped.</summary>
    public IEnumerable<StudyRow> StatRefits(BalanceOptions options)
    {
        options = options with { Queue = Work(options) };
        var classes = _generator.Classes;
        var queued = new List<(string Study, string Group, Task<BuildResult[]> Results)>();
        foreach (var level in new[] { 5, 10 })
        {
            var sets = new List<(string Group, List<(int Seed, int Index, CharacterBuild Build)> Builds)>();
            for (var c = 0; c < classes.Count; c++)
            {
                var seed = 700 + (level * 10) + c;
                sets.Add((classes[c].ToString(), Enumerable.Range(0, options.StudyBuilds).Select(i =>
                {
                    var rng = Rng(options, seed, i);
                    return (seed, i, _generator.Build(rng, "stat", BuildGenerator.History(rng, (classes[c], level))));
                }).ToList()));
            }

            var mixedSeed = 900 + level;
            var mixed = Enumerable.Range(0, options.StudyBuilds * classes.Count).Select(i =>
            {
                var rng = Rng(options, mixedSeed, i);
                return (mixedSeed, i, _generator.Build(rng, "stat", _generator.MixedHistory(rng, level)));
            }).ToList();
            sets.Add(("multi", mixed));
            sets.Add(("multiSpell", mixed.Where(m => m.Item3.ClassLevels.All(IsCaster)).ToList()));
            sets.Add(("multiBlend", mixed.Where(m => m.Item3.ClassLevels.Any(IsCaster)
                && !m.Item3.ClassLevels.All(IsCaster)).ToList()));

            foreach (var (group, plain) in sets.Where(s => s.Builds.Count > 0))
            {
                foreach (var stat in Enum.GetValues<StatId>().Cast<StatId?>().Prepend(null))
                {
                    var builds = plain.Select(p => ("stat", level, _generator.Reequip(
                        Rng(options, p.Seed + 1000, p.Index),
                        _generator.WithStats(
                            p.Build, options.CharacterLevels[level],
                            stat is { } id ? new[] { id } : Array.Empty<StatId>())))).ToList();
                    queued.Add((
                        $"{StatRefitStudy}-L{level}", $"{group}:{stat?.ToString().ToLowerInvariant() ?? NoStat}",
                        MeasureAsync(options, builds)));
                }
            }
        }

        foreach (var row in Scores(queued))
        {
            yield return row;
        }
    }

    private static bool IsCaster(ClassId id) =>
        id == StudyClasses.Sorcerer || id == StudyClasses.Cleric || id == StudyClasses.Bard;

    private static Pcg32 Rng(BalanceOptions options, int group, int index) =>
        new(options.Seed, (ulong)group * 1_000_000UL + (ulong)index);

    private Task<BuildResult[]> MeasureAsync(
        BalanceOptions options, IReadOnlyList<(string Id, int Level, CharacterBuild Build)> builds)
    {
        var presets = Presets;
        return Work(options).Add(builds.Count, i =>
        {
            var (id, level, build) = builds[i];
            var party = _units.CreateParty(build, build.StartCell!.Value);
            var stages = presets.Select(p => MaxStage(options, party, p)).ToList();
            var passives = build.LearnedSkillIds()
                .Where(s => _data.Skills.First(d => d.Id == s).Kind == SkillKind.Passive);
            return new BuildResult(
                id, level, Describe(build), stages, stages.Sum(),
                build.Loadout.Select(l => l.SkillId).Concat(passives).OrderBy(s => s, StringComparer.Ordinal).ToList(),
                build.Subclasses.OrderBy(s => _data.Combat.Progression.OrderOf(s.Key)).SelectMany(s => s.Value).ToList());
        });
    }

    private string Describe(CharacterBuild build) =>
        string.Join(" / ", build.ClassLevels.GroupBy(c => c)
            .OrderBy(g => _data.Combat.Progression.OrderOf(g.Key)).Select(g => $"{g.Key} {g.Count()}"));

    /// <summary>
    /// The highest stage won at least half the time, 0 if not even the first. Found by doubling then
    /// halving, which assumes later stages are never easier.
    /// </summary>
    public int MaxStage(BalanceOptions options, IReadOnlyList<UnitSpec> party, string preset) =>
        MaxStage(options, (stage, seed) => Fight(party, preset, stage, seed));

    /// <summary>The same for a fight that is not a preset's, told what to fight at a stage and a seed.</summary>
    public int MaxStage(BalanceOptions options, Func<int, ulong, BattleResult> fight)
    {
        if (!Passes(options, fight, 1))
        {
            return 0;
        }

        var won = 1;
        var lost = options.MaxStage + 1;
        for (var step = 1; won + step < lost; step *= 2)
        {
            if (Passes(options, fight, won + step))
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
            if (Passes(options, fight, middle))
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

    private const int QuickFights = 5;

    // Stops as soon as half is reached or can no longer be.
    private static bool Passes(BalanceOptions options, Func<int, ulong, BattleResult> fight, int stage)
    {
        var wins = 0;
        for (var i = 0; i < options.Fights; i++)
        {
            options.Queue?.Cancel.ThrowIfCancellationRequested();
            options.Stop.ThrowIfCancellationRequested();
            if (fight(stage, options.Seed + (ulong)i).Outcome == BattleOutcome.Victory)
            {
                wins++;
            }

            // Five alike out of five settles it, the quick way.
            if (options.Quick && i + 1 == QuickFights && (wins == 0 || wins == QuickFights))
            {
                return wins > 0;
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
        var classes = _generator.Classes;
        var groups = classes.Select(c => (Name: c.ToString(), Parts: new[] { (c, 10) }))
            .Concat(classes.SelectMany((a, i) => classes.Skip(i + 1)
                .Select(b => (Name: $"{a}+{b}", Parts: new[] { (a, 5), (b, 5) }))))
            .ToList();
        options = options with { Queue = Work(options) };
        var queued = new List<(string Study, string Group, Task<BuildResult[]> Results)>();
        for (var g = 0; g < groups.Count; g++)
        {
            var builds = Enumerable.Range(0, options.StudyBuilds).Select(i =>
            {
                var rng = Rng(options, 100 + g, i);
                var build = _generator.Build(rng, "pair", BuildGenerator.History(rng, groups[g].Parts));
                return ("pair", 10, Statted(options, rng, 10, build));
            }).ToList();
            queued.Add((PairStudy, groups[g].Name, MeasureAsync(options, builds)));
        }

        foreach (var row in Scores(queued))
        {
            yield return row;
        }
    }

    // The same Sorcerers with one gauge use opened ahead of Empowered, at tier V.
    private IEnumerable<StudyRow> GaugeUses(BalanceOptions options)
    {
        options = options with { Queue = Work(options) };
        var queued = new List<(string Study, string Group, Task<BuildResult[]> Results)>();
        foreach (var use in new[] { "empowered", "twinned", "quickened", "heightened" })
        {
            var builds = Enumerable.Range(0, options.StudyBuilds).Select(i =>
            {
                var rng = Rng(options, 200, i);
                var history = BuildGenerator.History(rng, (StudyClasses.Sorcerer, 10));
                // The same random picks whatever the use, so only the use differs.
                var build = _generator.Build(
                    rng, "gauge", history, subclasses: new Dictionary<ClassId, IReadOnlyList<string>>());
                var picked = use == "empowered" ? Array.Empty<string>() : new[] { use };
                build = build with
                {
                    Subclasses = new Dictionary<ClassId, IReadOnlyList<string>> { [StudyClasses.Sorcerer] = picked },
                    GaugeUses = picked.Append("empowered").Select(u => new GaugeUseChoice(u)).ToList(),
                };
                return ("gauge", 10, Statted(options, rng, 10, build));
            }).ToList();
            queued.Add((GaugeStudy, use, MeasureAsync(options, builds)));
        }

        foreach (var row in Scores(queued))
        {
            yield return row;
        }
    }

    // The same points and picks, filled three ways.
    private IEnumerable<StudyRow> Styles(BalanceOptions options)
    {
        options = options with { Queue = Work(options) };
        var classes = _generator.Classes;
        var queued = new List<(string Study, string Group, Task<BuildResult[]> Results)>();
        foreach (var level in options.Levels)
        {
            for (var c = 0; c < classes.Count; c++)
            {
                var plain = Enumerable.Range(0, options.StudyBuilds).Select(i =>
                {
                    var rng = Rng(options, 700 + (level * 20) + c, i);
                    return Statted(
                        options, rng, level,
                        _generator.Build(rng, "style", BuildGenerator.History(rng, (classes[c], level))));
                }).ToList();
                foreach (var style in Enum.GetValues<LoadoutStyle>())
                {
                    var builds = plain.Select((build, i) => (
                        "style", level, _generator.WithStyle(Rng(options, 900 + (level * 20) + c, i), build, style)))
                        .ToList();
                    queued.Add((
                        $"{StyleStudy}-L{level}", $"{classes[c]}:{style.ToString().ToLowerInvariant()}",
                        MeasureAsync(options, builds)));
                }
            }
        }

        foreach (var row in Scores(queued))
        {
            yield return row;
        }
    }

    // Every damage skill alone, at each rank, against one enemy that never dies and never hits back.
    private IEnumerable<StudyRow> DamagePerCapacity(BalanceOptions options)
    {
        var levels = _data.Combat.Progression.AwakeLevels;
        var skills = _data.Skills.Where(s => s.Category is
            SkillCategory.SingleDamage or SkillCategory.AoeDamage or SkillCategory.Finisher).ToList();
        options = options with { Queue = Work(options) };
        var queued = new List<Task<StudyRow[]>>();
        foreach (var skill in skills)
        {
            var classId = skill.Classes[0].Class;
            var bare = new CharacterBuild(
                "dps", Enumerable.Repeat(classId, DpsClassLevels).ToList(), Array.Empty<SkillLevel>(),
                Array.Empty<LoadoutEntry>())
            {
                CharacterLevel = BuildGenerator.CharacterLevelFor(DpsClassLevels),
            };
            var hero = _units.Create(bare, HexCell.FromOffset(3, _data.Combat.Board.PlayerRows - 1));
            queued.Add(Work(options).Add(levels.Count + 1, rank =>
            {
                var level = Awakening.LevelAtRank(Math.Min(DpsSkillLevel, skill.MaxLevel), rank, levels);
                var equipped = new EquippedSkill(
                    Awakening.Apply(skill, level, 0, levels), level, new SkillConditions());
                var party = new[] { hero with { Skills = new[] { equipped }, Gauges = Array.Empty<EquippedGauge>() } };
                long damage = 0;
                long time = 0;
                for (var fight = 0; fight < options.Fights; fight++)
                {
                    options.Queue?.Cancel.ThrowIfCancellationRequested();
                    var input = _stages.Create(1, "single", party, options.Seed + (ulong)fight);
                    input = input with
                    {
                        Units = input.Units.Select(Dummy).ToList(),
                        Reserves = input.Reserves.Select(Dummy).ToList(),
                    };
                    var result = BattleEngine.Run(input);
                    time += result.DurationMs;
                    damage += result.Events.OfType<DamageEvent>()
                        .Where(d => d.UnitId == Hero && d.SourceId == skill.Id)
                        .Sum(d => (long)d.Amount + d.Absorbed);
                }

                var cost = CapacityRules.Line(_data.Capacity, _data.Skills, bare, skill, rank).Cost;
                return new StudyRow(
                    $"{DpsStudy}-rank{rank}", skill.Id, cost,
                    time == 0 ? 0 : decimal.Round((decimal)damage * 1000 / time, 2));
            }));
        }

        foreach (var row in queued.SelectMany(task => task.GetAwaiter().GetResult()))
        {
            yield return row;
        }
    }

    private static UnitSpec Dummy(UnitSpec unit) =>
        unit.Side == Side.Enemy
            ? unit with { Stats = unit.Stats with { MaxHp = EndlessHp, PAtk = 0, MAtk = 0 } }
            : unit;

    private sealed record Role(string Name, SkillCategory[] Focus, ClassId[] Specialists);

    private static readonly Role[] RoleList =
    {
        new("damage", new[] { SkillCategory.SingleDamage, SkillCategory.AoeDamage, SkillCategory.Finisher },
            new[] { StudyClasses.Sorcerer, StudyClasses.Rogue, StudyClasses.Fighter }),
        new("heal", new[] { SkillCategory.Heal }, new[] { StudyClasses.Cleric }),
        new("defense", new[] { SkillCategory.Defense }, new[] { StudyClasses.Fighter, StudyClasses.Cleric }),
        new("control", new[] { SkillCategory.Control }, new[] { StudyClasses.Sorcerer }),
    };

    // The stage a plain pure build of this level can just about win: the median over every class.
    private Task<int[]> LimitStages(BalanceOptions options, int level)
    {
        var builds = _generator.Classes.SelectMany((classId, c) =>
            Enumerable.Range(0, options.StudyBuilds).Select(i =>
            {
                var rng = Rng(options, 400 + (level * 10) + c, i);
                var build = _generator.Build(rng, "limit", BuildGenerator.History(rng, (classId, level)));
                return ("limit", level, build: Statted(options, rng, level, build));
            })).ToList();
        return Work(options).Add(builds.Count, i => MaxStage(
            options, _units.CreateParty(builds[i].build, builds[i].build.StartCell!.Value), RolePreset));
    }

    private const string RolePreset = "squad";

    private static readonly string[] Measures =
        { "damage", "healTotal", "healEffective", "controlHard", "controlOther", "defense", "defenseCapped" };

    /// <summary>A pure class built toward one role, measured by what that role does in a squad fight.</summary>
    public IEnumerable<StudyRow> Roles(BalanceOptions options)
    {
        options = options with { Queue = Work(options) };
        var levels = new[] { 5, 10 };
        var limits = levels.Select(level => LimitStages(options, level)).ToList();
        for (var l = 0; l < levels.Length; l++)
        {
            var level = levels[l];
            var stages = limits[l].GetAwaiter().GetResult();
            Array.Sort(stages);
            var stage = Math.Max(1, stages[stages.Length / 2]);
            yield return new StudyRow(RoleStageStudy, $"L{level}", options.StudyBuilds, stage);

            var queued = RoleList.Select(role =>
            {
                var measures = Measures.Where(m => m.StartsWith(role.Name, StringComparison.Ordinal)).ToList();
                var classes = role.Specialists.Prepend(StudyClasses.Bard).Select(classId => (classId, Values: Work(options).Add(
                    options.StudyBuilds, i =>
                    {
                        var rng = Rng(options, 300 + level, i);
                        var build = Statted(options, rng, level, _generator.Build(
                            rng, "role", BuildGenerator.History(rng, (classId, level)), role.Focus));
                        var party = _units.CreateParty(build, build.StartCell!.Value);
                        return MeasureRole(options, role.Name, measures, party, stage);
                    }))).ToList();
                return (Measures: measures, Classes: classes);
            }).ToList();

            foreach (var (measures, classes) in queued)
            {
                var rows = classes.Select(c =>
                {
                    var values = c.Values.GetAwaiter().GetResult();
                    return (Class: c.classId, Values: Enumerable.Range(0, measures.Count)
                        .Select(m => decimal.Round(values.Sum(v => v[m]) / values.Length, 2))
                        .ToArray());
                }).ToList();
                for (var m = 0; m < measures.Count; m++)
                {
                    foreach (var (classId, values) in rows)
                    {
                        yield return new StudyRow(
                            $"role-{measures[m]}-L{level}", classId.ToString(), options.StudyBuilds, values[m]);
                    }
                }
            }
        }
    }

    // One value per measure. All but defense are per second of fight; control is status milliseconds.
    private decimal[] MeasureRole(
        BalanceOptions options, string role, IReadOnlyList<string> measures, IReadOnlyList<UnitSpec> party, int stage)
    {
        var amounts = new long[measures.Count];
        long time = 0;
        var capped = 0;
        for (var fight = 0; fight < options.Fights; fight++)
        {
            options.Queue?.Cancel.ThrowIfCancellationRequested();
            var input = _stages.Create(stage, RolePreset, party, options.Seed + (ulong)fight);
            if (role == "defense")
            {
                input = input with { Units = input.Units.Select(Endless).ToList(), Reserves = input.Reserves.Select(Endless).ToList() };
            }

            var result = BattleEngine.Run(input);
            time += result.DurationMs;
            var died = result.Events.OfType<DeathEvent>().FirstOrDefault(d => d.UnitId == Hero);
            capped += died is null ? 1 : 0;
            for (var m = 0; m < measures.Count; m++)
            {
                amounts[m] += Amount(measures[m], result);
            }
        }

        return measures.Select((measure, m) => measure switch
        {
            "defense" => decimal.Round((decimal)amounts[m] / options.Fights / 1000, 3),
            // Percent of fights the hero was still standing when time ran out.
            "defenseCapped" => decimal.Round((decimal)capped * 100 / options.Fights, 1),
            _ => time == 0 ? 0 : decimal.Round((decimal)amounts[m] * 1000 / time, 3),
        }).ToArray();
    }

    private static UnitSpec Endless(UnitSpec unit) =>
        unit.Side == Side.Enemy ? unit with { Stats = unit.Stats with { MaxHp = EndlessHp } } : unit;

    private const int Hero = 1;

    private static long Amount(string measure, BattleResult result)
    {
        switch (measure)
        {
            case "damage":
                return result.Stats[Hero - 1].DamageDealt;
            case "healTotal":
                return result.Events.Sum(e => e switch
                {
                    HealEvent h when h.UnitId == Hero => (long)h.Offered,
                    ShieldGainEvent s when s.UnitId == Hero => s.Amount,
                    _ => 0,
                });
            case "healEffective":
                // The hero fights alone, so whatever its side's shields soak came from the hero.
                return result.Events.Sum(e => e switch
                {
                    HealEvent h when h.UnitId == Hero => (long)h.Amount,
                    DamageEvent d when d.TargetId == Hero => d.Absorbed,
                    _ => 0,
                });
            case "controlHard":
                return result.Events.Sum(e =>
                    e is StatusApplyEvent s && s.UnitId == Hero && s.TargetId != Hero
                        && StatusRules.IsImmobilizing(s.Status)
                    ? (long)s.DurationMs
                    : 0);
            case "controlOther":
                return result.Events.Sum(e => e switch
                {
                    StatusApplyEvent s when s.UnitId == Hero && s.TargetId != Hero
                        && !StatusRules.IsImmobilizing(s.Status) => (long)s.DurationMs,
                    ModifierApplyEvent m when m.UnitId == Hero && m.TargetId != Hero => m.DurationMs,
                    _ => 0,
                });
            case "defense":
                return result.Events.OfType<DeathEvent>().FirstOrDefault(d => d.UnitId == Hero)?.T
                    ?? result.DurationMs;
            default:
                return 0;
        }
    }

    // The same builds with one skill traded for others: the only difference is that skill.
    private IEnumerable<StudyRow> Swaps(
        BalanceOptions options, IReadOnlyList<(string Id, int Level, CharacterBuild Build)> sample,
        IReadOnlyList<BuildResult> results)
    {
        options = options with { Queue = Work(options) };
        var scores = results.ToDictionary(r => r.Id, r => r.Score, StringComparer.Ordinal);
        var queued = new List<(string Skill, List<(string Id, int Level, CharacterBuild Build)> Pairs, Task<BuildResult[]> Without)>();
        for (var s = 0; s < SwappedSkills.Count; s++)
        {
            var skill = SwappedSkills[s];
            var pairs = new List<(string Id, int Level, CharacterBuild Build)>();
            for (var i = 0; i < sample.Count && pairs.Count < options.StudyBuilds * SwapBuildsFactor; i++)
            {
                // Only builds that actually use it: equipped, or a passive they learned.
                if (!results[i].Skills.Contains(skill, StringComparer.Ordinal))
                {
                    continue;
                }

                var swapped = _generator.Swap(Rng(options, 500 + s, i), sample[i].Build, skill);
                if (swapped is not null)
                {
                    pairs.Add((sample[i].Id, sample[i].Level, swapped));
                }
            }

            if (pairs.Count == 0)
            {
                continue;
            }

            queued.Add((skill, pairs, MeasureAsync(options, pairs)));
        }

        foreach (var (skill, pairs, measured) in queued)
        {
            var without = measured.GetAwaiter().GetResult();
            yield return new StudyRow(SwapStudy, $"{skill}:with", pairs.Count, Mean(pairs.Select(p => scores[p.Id])));
            yield return new StudyRow(SwapStudy, $"{skill}:without", pairs.Count, Mean(without.Select(r => r.Score)));
            yield return new StudyRow(
                SwapStudy, $"{skill}:betterWithout", pairs.Count,
                decimal.Round((decimal)without.Count(r => r.Score > scores[r.Id]) * 100 / pairs.Count, 1));
        }
    }

    // Swaps run on more builds than the other studies, since each one is a single pair.
    private const int SwapBuildsFactor = 4;
}
