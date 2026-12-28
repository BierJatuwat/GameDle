using IdleRpg.Core;

namespace IdleRpg.Sim;

public sealed partial class Balance
{
    /// <summary>
    /// Rows are "weapon-L5" and so on; the group is "Class:choice:preset", where the choice is the own
    /// weapon with every stat point in Str, or the bow with every point in Dex.
    /// </summary>
    public const string WeaponStudy = "weapon";

    public const string OwnWeapon = "own";

    private const string Bow = "bow";

    private static readonly ClassId[] WeaponClasses = { ClassId.Fighter, ClassId.Rogue };

    /// <summary>
    /// Pure builds of the same class histories with each weapon; each spends its points for the weapon
    /// it holds, and its stats follow it.
    /// </summary>
    public IEnumerable<StudyRow> Weapons(BalanceOptions options)
    {
        if (_data.Weapons.All(w => w.Id != Bow))
        {
            yield break;
        }

        var presets = _data.Stage.Presets.Select(p => p.Id).Where(p => !CountedPresets.Contains(p)).ToList();
        var choices = new[] { (Name: OwnWeapon, Id: (string?)null, Stat: StatId.Str), (Name: Bow, Id: (string?)Bow, Stat: StatId.Dex) };
        foreach (var level in new[] { 5, 10 })
        {
            for (var c = 0; c < WeaponClasses.Length; c++)
            {
                var classId = WeaponClasses[c];
                foreach (var choice in choices)
                {
                    var builds = Enumerable.Range(0, options.StudyBuilds).Select(i =>
                    {
                        var rng = Rng(options, 1200 + (level * 10) + c, i);
                        var build = _generator.Build(
                            rng, "weapon", BuildGenerator.History(rng, (classId, level)), weapon: choice.Id);
                        return _generator.WithStats(build, options.CharacterLevels[level], new[] { choice.Stat });
                    }).ToList();
                    var stages = new int[builds.Count, presets.Count];
                    var used = new HashSet<string>[builds.Count];
                    Parallel.For(0, builds.Count, new ParallelOptions { MaxDegreeOfParallelism = options.Threads }, i =>
                    {
                        var party = _units.CreateParty(builds[i], builds[i].StartCell!.Value);
                        used[i] = new HashSet<string>(StringComparer.Ordinal);
                        for (var p = 0; p < presets.Count; p++)
                        {
                            stages[i, p] = MaxStage(options, party, presets[p]);
                            // One fight at the edge of what it can do shows what it reaches for.
                            var fight = Fight(party, presets[p], Math.Max(1, stages[i, p]), options.Seed);
                            used[i].UnionWith(fight.Events.OfType<CastEvent>()
                                .Where(e => e.UnitId == 1 && builds[i].Loadout.Any(l => l.SkillId == e.SkillId))
                                .Select(e => e.SkillId));
                        }
                    });
                    var skills = used.SelectMany(u => u).Distinct().Count();
                    for (var p = 0; p < presets.Count; p++)
                    {
                        yield return new StudyRow(
                            $"{WeaponStudy}-L{level}", $"{classId}:{choice.Name}:{presets[p]}", builds.Count,
                            Mean(Enumerable.Range(0, builds.Count).Select(i => stages[i, p])))
                        {
                            SkillsUsed = skills,
                        };
                    }
                }
            }
        }
    }
}
