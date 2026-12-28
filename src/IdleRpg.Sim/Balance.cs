using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Sim;

public sealed record BalanceOptions(ulong Seed, int BuildsPerLevel, int Fights, int Threads)
{
    public IReadOnlyList<int> Levels { get; init; } = new[] { 1, 3, 5, 10 };

    public int MaxStage { get; init; } = 100;

    /// <summary>Builds per composition in the class pair study, per role and per gauge use.</summary>
    public int StudyBuilds { get; init; } = 30;

    /// <summary>Gives every random build stats on one to three of them; off, none has any.</summary>
    public bool RandomStats { get; init; }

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
                    ? BuildGenerator.MixedHistory(rng, level)
                    : BuildGenerator.History(rng, (BuildGenerator.Classes[i / 2 % BuildGenerator.Classes.Count], level));
                builds.Add((id, level, Statted(options, rng, level, _generator.Build(rng, id, history))));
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
        progress?.Invoke("swaps");
        studies.AddRange(Swaps(options, sample, results));
        progress?.Invoke("mobility");
        studies.AddRange(Mobility(options, sample, results));
        progress?.Invoke("hazard");
        studies.AddRange(Hazard(options, sample));
        progress?.Invoke("counted presets");
        studies.AddRange(CountedStudies(options));
        progress?.Invoke("weapons");
        studies.AddRange(Weapons(options));
        progress?.Invoke("stats");
        studies.AddRange(StatEffects(options));
        progress?.Invoke("stats with skills re-equipped");
        studies.AddRange(StatRefits(options));
        progress?.Invoke("loadout styles");
        studies.AddRange(Styles(options));
        progress?.Invoke("planned styles");
        studies.AddRange(PlannedStyles(options));
        progress?.Invoke("damage per capacity");
        studies.AddRange(DamagePerCapacity(options));
        return new BalanceData(options.Seed, options.BuildsPerLevel, options.Fights, Presets, results, studies)
        {
            RandomStats = options.RandomStats,
        };
    }

    // Called after the build's own picks, so the same seed gives the same picks with or without stats.
    private CharacterBuild Statted(BalanceOptions options, Pcg32 rng, int level, CharacterBuild build) =>
        options.RandomStats ? _generator.WithRandomStats(rng, build, options.CharacterLevels[level]) : build;

    /// <summary>The same single-class builds with no stats, then with every point in one stat at a time.</summary>
    public IEnumerable<StudyRow> StatEffects(BalanceOptions options)
    {
        var classes = BuildGenerator.Classes;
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
                    yield return new StudyRow(
                        $"{StatStudy}-L{level}", group, builds.Count, Mean(Measure(options, builds).Select(r => r.Score)));
                }
            }
        }
    }

    /// <summary>Single-class and multiclass builds with every point in one stat, skills re-equipped.</summary>
    public IEnumerable<StudyRow> StatRefits(BalanceOptions options)
    {
        var classes = BuildGenerator.Classes;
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
                return (mixedSeed, i, _generator.Build(rng, "stat", BuildGenerator.MixedHistory(rng, level)));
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
                    yield return new StudyRow(
                        $"{StatRefitStudy}-L{level}", $"{group}:{stat?.ToString().ToLowerInvariant() ?? NoStat}",
                        builds.Count, Mean(Measure(options, builds).Select(r => r.Score)));
                }
            }
        }
    }

    private static bool IsCaster(ClassId id) => id is ClassId.Sorcerer or ClassId.Cleric or ClassId.Bard;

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
                return ("pair", 10, Statted(options, rng, 10, build));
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
                return ("gauge", 10, Statted(options, rng, 10, build));
            }).ToList();
            yield return new StudyRow(
                GaugeStudy, use, builds.Count, Mean(Measure(options, builds).Select(r => r.Score)));
        }
    }

    // The same points and picks, filled three ways.
    private IEnumerable<StudyRow> Styles(BalanceOptions options)
    {
        var classes = BuildGenerator.Classes;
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
                    yield return new StudyRow(
                        $"{StyleStudy}-L{level}", $"{classes[c]}:{style.ToString().ToLowerInvariant()}", builds.Count,
                        Mean(Measure(options, builds).Select(r => r.Score)));
                }
            }
        }
    }

    // Every damage skill alone, at each rank, against one enemy that never dies and never hits back.
    private IEnumerable<StudyRow> DamagePerCapacity(BalanceOptions options)
    {
        var levels = _data.Combat.Progression.AwakeLevels;
        var skills = _data.Skills.Where(s => s.Category is
            SkillCategory.SingleDamage or SkillCategory.AoeDamage or SkillCategory.Finisher).ToList();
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
            for (var rank = 0; rank <= levels.Count; rank++)
            {
                var level = Awakening.LevelAtRank(Math.Min(DpsSkillLevel, skill.MaxLevel), rank, levels);
                var equipped = new EquippedSkill(
                    Awakening.Apply(skill, level, 0, levels), level, new SkillConditions());
                var party = new[] { hero with { Skills = new[] { equipped }, Gauges = Array.Empty<EquippedGauge>() } };
                long damage = 0;
                long time = 0;
                for (var fight = 0; fight < options.Fights; fight++)
                {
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
                yield return new StudyRow(
                    $"{DpsStudy}-rank{rank}", skill.Id, cost,
                    time == 0 ? 0 : decimal.Round((decimal)damage * 1000 / time, 2));
            }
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
            new[] { ClassId.Sorcerer, ClassId.Rogue, ClassId.Fighter }),
        new("heal", new[] { SkillCategory.Heal }, new[] { ClassId.Cleric }),
        new("defense", new[] { SkillCategory.Defense }, new[] { ClassId.Fighter, ClassId.Cleric }),
        new("control", new[] { SkillCategory.Control }, new[] { ClassId.Sorcerer }),
    };

    // The stage a plain pure build of this level can just about win: the median over every class.
    private int LimitStage(BalanceOptions options, int level)
    {
        var builds = BuildGenerator.Classes.SelectMany((classId, c) =>
            Enumerable.Range(0, options.StudyBuilds).Select(i =>
            {
                var rng = Rng(options, 400 + (level * 10) + c, i);
                var build = _generator.Build(rng, "limit", BuildGenerator.History(rng, (classId, level)));
                return ("limit", level, build: Statted(options, rng, level, build));
            })).ToList();
        var stages = new int[builds.Count];
        Parallel.For(0, builds.Count, new ParallelOptions { MaxDegreeOfParallelism = options.Threads }, i =>
            stages[i] = MaxStage(
                options, _units.CreateParty(builds[i].build, builds[i].build.StartCell!.Value), RolePreset));
        Array.Sort(stages);
        return Math.Max(1, stages[stages.Length / 2]);
    }

    private const string RolePreset = "squad";

    private static readonly string[] Measures =
        { "damage", "healTotal", "healEffective", "controlHard", "controlOther", "defense", "defenseCapped" };

    /// <summary>A pure class built toward one role, measured by what that role does in a squad fight.</summary>
    public IEnumerable<StudyRow> Roles(BalanceOptions options)
    {
        foreach (var level in new[] { 5, 10 })
        {
            var stage = LimitStage(options, level);
            yield return new StudyRow(RoleStageStudy, $"L{level}", options.StudyBuilds, stage);
            foreach (var role in RoleList)
            {
                var measures = Measures.Where(m => m.StartsWith(role.Name, StringComparison.Ordinal)).ToList();
                var rows = new List<(ClassId Class, decimal[] Values)>();
                foreach (var classId in role.Specialists.Prepend(ClassId.Bard))
                {
                    var values = new decimal[options.StudyBuilds][];
                    Parallel.For(
                        0, options.StudyBuilds, new ParallelOptions { MaxDegreeOfParallelism = options.Threads }, i =>
                        {
                            var rng = Rng(options, 300 + level, i);
                            var build = Statted(options, rng, level, _generator.Build(
                                rng, "role", BuildGenerator.History(rng, (classId, level)), role.Focus));
                            var party = _units.CreateParty(build, build.StartCell!.Value);
                            values[i] = MeasureRole(options, role.Name, measures, party, stage);
                        });
                    rows.Add((classId, Enumerable.Range(0, measures.Count)
                        .Select(m => decimal.Round(values.Sum(v => v[m]) / values.Length, 2))
                        .ToArray()));
                }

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
        var scores = results.ToDictionary(r => r.Id, r => r.Score, StringComparer.Ordinal);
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

            var without = Measure(options, pairs);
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
