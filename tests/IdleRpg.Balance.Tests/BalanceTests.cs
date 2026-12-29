using IdleRpg.Core;
using IdleRpg.Data;
using IdleRpg.Sim;

namespace IdleRpg.Tests;

public class BalanceTests
{
    private static readonly GameData Data = GameData.Load(TestPaths.Data);

    private static readonly BalanceOptions Small = new(Seed: 7, BuildsPerLevel: 10, Fights: 2, Threads: 4)
    {
        Levels = new[] { 1, 5 },
        StudyBuilds = 2,
    };

    private static BuildValidator Validator() =>
        new(Data.Skills, Data.ClassTiers, Data.Combat, Data.Companions);

    [Trait("Category", "Balance")]
    [Fact]
    public void The_same_seed_gives_the_same_report_whatever_the_thread_count()
    {
        // Only sameness is checked, so the stages may stop low.
        var options = Small with { MaxStage = 5 };
        var first = new Balance(Data).Run(options);
        var second = new Balance(Data).Run(options with { Threads = 1 });

        Assert.Equal(BalanceReport.Save(first), BalanceReport.Save(second));
        Assert.Equal(BalanceReport.Markdown(first, "notes"), BalanceReport.Markdown(second, "notes"));
    }

    [Fact]
    public void Every_sampled_build_is_legal_and_covers_pure_and_mixed()
    {
        var sample = new Balance(Data).Sample(new BalanceOptions(Seed: 3, BuildsPerLevel: 200, Fights: 1, Threads: 1));
        var validator = Validator();

        Assert.Equal(800, sample.Count);
        Assert.All(sample, s => Assert.Empty(validator.Validate(s.Build)));
        Assert.All(sample, s => Assert.Equal(s.Level, s.Build.ClassLevels.Count));
        foreach (var level in new[] { 3, 5, 10 })
        {
            var at = sample.Where(s => s.Level == level).Select(s => s.Build.ClassLevels.Distinct().Count()).ToList();
            Assert.Contains(1, at);
            Assert.Contains(at, n => n > 1);
        }

        foreach (var classId in Enum.GetValues<ClassId>())
        {
            Assert.Contains(sample, s => s.Level == 10 && s.Build.ClassLevels.All(c => c == classId));
        }
    }

    [Fact]
    public void Max_stage_is_the_last_stage_won_at_least_half_the_time()
    {
        var balance = new Balance(Data);
        var options = new BalanceOptions(Seed: 1, BuildsPerLevel: 1, Fights: 6, Threads: 1);
        var build = balance.Sample(options with { Levels = new[] { 3 } })[0].Build;
        var units = new UnitFactory(
            Data.Skills, Data.ClassStats, Data.ClassTiers, Data.Combat, new BaseStatCalculator(Data.ClassStats),
            Data.Companions);
        var stages = new StageFactory(Data.Stage, Data.Enemies, Data.ClassStats.Common, Data.Combat);
        var party = units.CreateParty(build, build.StartCell!.Value);

        var best = balance.MaxStage(options, party, "squad");

        int Wins(int stage) => Enumerable.Range(0, options.Fights).Count(i =>
            BattleEngine.Run(stages.Create(stage, "squad", party, options.Seed + (ulong)i)).Outcome
                == BattleOutcome.Victory);
        Assert.InRange(best, 1, options.MaxStage - 1);
        Assert.True(Wins(best) * 2 >= options.Fights);
        Assert.True(Wins(best + 1) * 2 < options.Fights);
    }

    [Fact]
    public void Swapping_a_skill_keeps_the_build_legal_and_takes_only_that_skill_out()
    {
        var generator = new BuildGenerator(Data);
        var sample = new Balance(Data).Sample(new BalanceOptions(Seed: 3, BuildsPerLevel: 100, Fights: 1, Threads: 1));
        var validator = Validator();
        foreach (var skill in Balance.SwappedSkills)
        {
            var swapped = 0;
            foreach (var (_, _, build) in sample.Where(s => s.Build.LevelOf(skill) > 0))
            {
                var changed = generator.Swap(new Pcg32(1), build, skill);
                if (changed is null)
                {
                    continue;
                }

                swapped++;
                Assert.Empty(validator.Validate(changed));
                Assert.True(changed.LevelOf(skill) < build.LevelOf(skill));
                Assert.DoesNotContain(changed.Loadout, l => l.SkillId == skill);
                Assert.Equal(build.ClassLevels, changed.ClassLevels);
            }

            Assert.True(swapped > 0, skill);
        }
    }

    [Fact]
    public void Roles_are_measured_apart_for_total_and_effective_healing_and_hard_and_other_control()
    {
        var rows = new Balance(Data).Roles(Small).ToList();
        List<StudyRow> Of(string study) => rows.Where(s => s.Study == study).ToList();

        Assert.All(Of(Balance.RoleStageStudy), r => Assert.True(r.Value >= 1));
        foreach (var level in new[] { "L5", "L10" })
        {
            var total = Of($"role-healTotal-{level}");
            var effective = Of($"role-healEffective-{level}");
            Assert.Equal(new[] { "Bard", "Cleric" }, total.Select(r => r.Group));
            Assert.All(total.Zip(effective), p => Assert.True(p.First.Value >= p.Second.Value));
            Assert.NotEmpty(Of($"role-controlHard-{level}"));
            Assert.NotEmpty(Of($"role-controlOther-{level}"));
            Assert.All(Of($"role-defenseCapped-{level}"), r => Assert.InRange(r.Value, 0, 100));
        }
    }

    [Fact]
    public void Comparing_two_runs_lists_what_changed()
    {
        var build = new BuildResult("L1-000", 1, "Fighter 1", new[] { 10 }, 10, Array.Empty<string>(), Array.Empty<string>());
        var before = new BalanceData(1, 1, 1, new[] { "squad" }, new[] { build },
            new[] { new StudyRow("pair", "Fighter", 1, 10) });
        var after = before with
        {
            Builds = new[] { build with { MaxStages = new[] { 14 }, Score = 14 } },
            Studies = new[] { new StudyRow("pair", "Fighter", 1, 14) },
        };

        var text = BalanceReport.Compare(BalanceReport.Load(BalanceReport.Save(before)), after);

        Assert.Contains("คะแนนเปลี่ยน 1", text);
        Assert.Contains("| L1-000 | Fighter 1 | 10 | 14 | 4 |", text);
        Assert.Contains("| pair | Fighter | 10 | 14 | 4 |", text);
    }
}
