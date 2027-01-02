using System.Globalization;
using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Sim;

/// <summary>
/// Random whole builds against every enemy group, each measured as a search measures a build it keeps (task 51). The
/// simulator and the browser both measure through this, so that the two can be held against each other.
/// </summary>
public sealed class SampleMeasure
{
    private readonly BuildGenerator _generator;
    private readonly BuildScorer _scorer;
    private readonly BalanceOptions _options;
    private readonly ulong _seed;
    private int _index = -1;
    private IReadOnlyList<UnitSpec> _party = Array.Empty<UnitSpec>();

    public SampleMeasure(GameData data, ulong seed)
    {
        _seed = seed;
        _generator = new BuildGenerator(data);
        _scorer = new BuildScorer(data);
        var search = new SearchOptions(SearchSize.Of("small"), seed, 1);
        _options = new BalanceOptions(search.SearchFightSeed, 1, search.KeepFights, 1)
        {
            Quick = true,
            MaxStage = search.MaxStage,
        };
    }

    public int Presets => _scorer.Presets.Count;

    /// <summary>"preset stage clearMs", the time left out when no fight was won. Not for two threads at once.</summary>
    public string Measure(int build, int preset)
    {
        if (build != _index)
        {
            _party = _scorer.Party(_generator.WholeAt(_seed, build));
            _index = build;
        }

        var score = _scorer.Measure(_options, _party, _scorer.Presets[preset]);
        return string.Create(CultureInfo.InvariantCulture, $"{score.Preset} {score.Stage} {score.ClearMs}");
    }
}
