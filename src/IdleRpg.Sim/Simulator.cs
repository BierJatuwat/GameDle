using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Sim;

/// <summary>What one fight contributes to the report. Lists are sorted by source id.</summary>
public sealed record FightSummary(
    bool Won, int DurationMs, int HpLeftBp, int MpLeftBp, long Damage,
    IReadOnlyList<(string Source, long Amount)> DamageBySource,
    IReadOnlyList<(string Skill, int Count)> Uses)
{
    /// <summary>How long the character stayed up.</summary>
    public int AliveMs { get; init; }
}

public sealed record SourceShare(string Source, int ShareBp);

public sealed record SkillUses(string Skill, long Count);

/// <summary>
/// One build against one preset. Clear time is the median of the wins, null without any. Damage is
/// hp actually removed, without overkill.
/// </summary>
public sealed record CellReport(
    string Build, string Preset, int Stage, int Fights, int WinRateBp, int? MedianClearMs,
    int HpLeftBp, int MpLeftBp, long DamagePerSecond,
    IReadOnlyList<SourceShare> DamageShare, IReadOnlyList<SkillUses> Uses)
{
    /// <summary>Mean time the character stayed up, wins and losses alike.</summary>
    public int MeanAliveMs { get; init; }
}

public sealed class Simulator
{
    private readonly GameData _data;
    private readonly UnitFactory _units;
    private readonly StageFactory _stages;

    public Simulator(GameData data)
    {
        _data = data;
        _units = new UnitFactory(
            data.Skills, data.ClassStats, data.ClassTiers, data.Combat, new BaseStatCalculator(data.ClassStats),
            data.Companions, data.Stats, data.Weapons);
        _stages = new StageFactory(data.Stage, data.Enemies, data.ClassStats.Common, data.Combat);
    }

    public IReadOnlyList<string> Presets => _data.Stage.Presets.Select(p => p.Id).ToList();

    /// <summary>
    /// Fight i uses seed + i, whatever the build or preset, so builds are compared on the same
    /// rolls. Results are stored by index: the thread count cannot change them.
    /// </summary>
    public CellReport Run(NamedBuild build, string preset, int stage, int fights, ulong seed, int threads)
    {
        var party = _units.CreateParty(build.Build, build.StartCell);
        var results = new FightSummary[fights];
        var options = new ParallelOptions { MaxDegreeOfParallelism = threads };
        Parallel.For(0, fights, options, i =>
            results[i] = Fight(party, preset, stage, unchecked(seed + (ulong)i)));
        return Report(build.Id, preset, stage, results);
    }

    private FightSummary Fight(IReadOnlyList<UnitSpec> party, string preset, int stage, ulong seed)
    {
        var result = BattleEngine.Run(_stages.Create(stage, preset, party, seed));

        // The character has id 1; a companion is not counted in its numbers.
        const int hero = 1;
        var hp = new Dictionary<int, int>();
        var damage = new SortedDictionary<string, long>(StringComparer.Ordinal);
        var uses = new SortedDictionary<string, int>(StringComparer.Ordinal);
        long total = 0;
        foreach (var e in result.Events)
        {
            switch (e)
            {
                case SpawnEvent spawn:
                    hp[spawn.UnitId] = spawn.Hp;
                    break;
                case HealEvent heal:
                    hp[heal.TargetId] = heal.Hp;
                    break;
                case DamageEvent hit:
                    if (hit.UnitId == hero && hit.TargetId != hero)
                    {
                        long removed = hp[hit.TargetId] - hit.HpLeft;
                        damage[hit.SourceId] = damage.GetValueOrDefault(hit.SourceId) + removed;
                        total += removed;
                    }

                    hp[hit.TargetId] = hit.HpLeft;
                    break;
                case BasicAttackEvent attack when attack.UnitId == hero:
                    uses["basic"] = uses.GetValueOrDefault("basic") + 1;
                    break;
                case CastEvent cast when cast.UnitId == hero:
                    uses[cast.SkillId] = uses.GetValueOrDefault(cast.SkillId) + 1;
                    break;
                case GaugeUseEvent gauge when gauge.UnitId == hero:
                    uses[gauge.UseId] = uses.GetValueOrDefault(gauge.UseId) + 1;
                    break;
            }
        }

        var end = result.Stats[hero - 1];
        var alive = result.Events.OfType<DeathEvent>().FirstOrDefault(d => d.UnitId == hero)?.T ?? result.DurationMs;
        return new FightSummary(
            result.Outcome == BattleOutcome.Victory, result.DurationMs,
            Share(end.HpLeft, end.MaxHp), Share(end.Mp, end.MaxMp), total,
            damage.Select(p => (p.Key, p.Value)).ToList(),
            uses.Select(p => (p.Key, p.Value)).ToList())
        {
            AliveMs = alive,
        };
    }

    private static int Share(long part, long whole) => whole == 0 ? 0 : (int)(part * Bp.One / whole);

    private static CellReport Report(string build, string preset, int stage, FightSummary[] fights)
    {
        var clears = fights.Where(f => f.Won).Select(f => f.DurationMs).OrderBy(ms => ms).ToList();
        var middle = clears.Count / 2;
        int? median = clears.Count == 0 ? null
            : clears.Count % 2 == 1 ? clears[middle]
            : (clears[middle - 1] + clears[middle]) / 2;

        long damage = fights.Sum(f => f.Damage);
        long time = fights.Sum(f => (long)f.DurationMs);
        var bySource = fights.SelectMany(f => f.DamageBySource)
            .GroupBy(d => d.Source)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new SourceShare(g.Key, Share(g.Sum(d => d.Amount), damage)))
            .ToList();
        var uses = fights.SelectMany(f => f.Uses)
            .GroupBy(u => u.Skill)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new SkillUses(g.Key, g.Sum(u => (long)u.Count)))
            .ToList();

        return new CellReport(
            build, preset, stage, fights.Length, Share(clears.Count, fights.Length), median,
            (int)(fights.Sum(f => (long)f.HpLeftBp) / fights.Length),
            (int)(fights.Sum(f => (long)f.MpLeftBp) / fights.Length),
            time == 0 ? 0 : damage * 1000 / time, bySource, uses)
        {
            MeanAliveMs = (int)(fights.Sum(f => (long)f.AliveMs) / fights.Length),
        };
    }
}
