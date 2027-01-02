using System.Security.Cryptography;
using System.Text;
using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Sim;

/// <summary>
/// One SHA-256 of the event log per fight, over fixed builds, presets and seeds. Two versions of the
/// code and data that print the same lines behave the same in all of these fights.
/// </summary>
public static class Snapshot
{
    // Total level and the stage fought at that level.
    private static readonly (int Level, int Stage)[] Levels = { (1, 3), (3, 12), (5, 22), (10, 35) };

    private static readonly ulong[] Seeds = { 1, 2 };

    public static string Run(GameData data, IReadOnlyList<NamedBuild> files)
    {
        var units = new UnitFactory(
            data.Skills, data.ClassStats, data.ClassTiers, data.Combat, new BaseStatCalculator(data.ClassStats),
            data.Companions, data.Stats, data.Weapons);
        var stages = new StageFactory(data.Stage, data.Enemies, data.ClassStats.Common, data.Combat);
        var builds = files.Select(f => (f.Id, Stage: 8, f.Build, f.StartCell))
            .Concat(Generated(data))
            .ToList();

        var text = new StringBuilder();
        foreach (var (id, stage, build, start) in builds)
        {
            var party = units.CreateParty(build, start);
            foreach (var preset in data.Stage.Presets.Select(p => p.Id))
            {
                foreach (var seed in Seeds)
                {
                    var result = BattleEngine.Run(stages.Create(stage, preset, party, seed));
                    var log = Encoding.UTF8.GetBytes(EventLogSerializer.Serialize(result.Events));
                    text.Append(id).Append(' ').Append(preset).Append(' ').Append(stage).Append(' ')
                        .Append(seed).Append(' ').Append(Convert.ToHexStringLower(SHA256.HashData(log)))
                        .Append('\n');
                }
            }
        }

        return text.ToString();
    }

    // Pure builds of every class and mixed ones at each level, with the gauge uses they can open.
    private static IEnumerable<(string Id, int Stage, CharacterBuild Build, HexCell Start)> Generated(GameData data)
    {
        // These builds are what proves fights unchanged, so they are still drawn without the rule of task 52
        // that lower tiers are paid for first.
        var generator = new BuildGenerator(data, lowerTiersFirst: false);
        var validator = new BuildValidator(
            data.Skills, data.ClassTiers, data.Combat, data.Companions, data.Stats, data.Weapons,
            lowerTiersFirst: false);
        var classes = data.ClassStats.Order;
        foreach (var (level, stage) in Levels)
        {
            var count = classes.Count * (level == 1 ? 2 : 4);
            for (var i = 0; i < count; i++)
            {
                var rng = new Pcg32(1, (ulong)level * 1000 + (ulong)i);
                var mixed = level >= 2 && i >= count / 2;
                var history = mixed
                    ? generator.MixedHistory(rng, level)
                    : BuildGenerator.History(rng, (classes[i % classes.Count], level));
                var id = $"S{level}-{i:00}";
                var build = generator.Build(rng, id, history);
                var uses = new List<GaugeUseChoice>();
                foreach (var use in data.ClassTiers.Gauges.SelectMany(g => g.Uses))
                {
                    var tried = uses.Append(new GaugeUseChoice(use.Id)).ToList();
                    if (validator.Validate(build with { GaugeUses = tried }).Count == 0)
                    {
                        uses = tried;
                    }
                }

                yield return (id, stage, build with { GaugeUses = uses }, build.StartCell!.Value);
            }
        }
    }
}
