using IdleRpg.Core;
using IdleRpg.Data;
using IdleRpg.Sim;

namespace IdleRpg.Tests;

/// <summary>Every hit of damage in every preset, by every class, is fully tagged.</summary>
public class DamageTagCoverageTests
{
    private static readonly GameData Data = GameData.Load(TestPaths.GameData);

    [Fact]
    public void Every_damage_event_has_one_tag_of_every_required_axis()
    {
        var tags = Data.Combat.Tags;
        var generator = new BuildGenerator(Data);
        var units = new UnitFactory(
            Data.Skills, Data.ClassStats, Data.ClassTiers, Data.Combat, new BaseStatCalculator(Data.ClassStats),
            Data.Companions, Data.Stats, Data.Weapons);
        var stages = new StageFactory(Data.Stage, Data.Enemies, Data.ClassStats.Common, Data.Combat);
        var required = tags.Axes.Where(a => a.Required).Select(a => a.Id).ToList();
        var bad = new List<string>();
        var seen = new HashSet<string>();
        var count = 0;

        foreach (var classId in generator.Classes)
        {
            for (var i = 0; i < 6; i++)
            {
                var rng = new Pcg32(1, (ulong)(Data.ClassStats.Order.ToList().IndexOf(classId) * 100 + i));
                var build = generator.Build(rng, "tags", BuildGenerator.History(rng, (classId, 10)));
                var party = units.CreateParty(build, build.StartCell!.Value);
                foreach (var preset in Data.Stage.Presets)
                {
                    foreach (var hit in BattleEngine.Run(stages.Create(12, preset.Id, party, (ulong)i))
                        .Events.OfType<DamageEvent>())
                    {
                        count++;
                        var found = tags.In(hit.Tags).ToList();
                        foreach (var tag in found)
                        {
                            seen.Add(tag.Axis + ":" + tag.Id);
                        }

                        foreach (var axis in required)
                        {
                            // A wider tag comes with its narrow one, so only the narrowest are counted.
                            var own = found.Where(t => t.Axis == axis).ToList();
                            var narrow = own.Count(t => !own.Any(o => o.In.Contains(t.Id)));
                            if (narrow == 0 || (narrow > 1 && axis != "element"))
                            {
                                bad.Add($"{classId} {preset.Id} {hit.SourceId}: {narrow} tags of {axis}");
                            }
                        }
                    }
                }
            }
        }

        Assert.True(count > 1000);
        Assert.Empty(bad.Distinct().Take(10));
        Assert.Contains("source:basic", seen);
        Assert.Contains("source:skill", seen);
        Assert.Contains("source:overTime", seen);
        Assert.Contains("actor:enemy", seen);
        Assert.Contains("actor:self", seen);
    }
}
