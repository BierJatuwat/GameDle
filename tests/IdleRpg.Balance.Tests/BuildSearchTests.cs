using System.Text.Json;
using IdleRpg.Core;
using IdleRpg.Data;
using IdleRpg.Sim;

namespace IdleRpg.Tests;

/// <summary>The search for the strongest builds (task 44), on a budget far too small to find them.</summary>
public sealed class BuildSearchTests : IDisposable
{
    private static readonly GameData Data = GameData.Load(TestPaths.GameData);

    private static readonly SearchOptions Tiny = new(new SearchSize("test", 36, 18, 1, 2, 3, 2, 2), 1, 8)
    {
        Presets = new[] { "swarm" },
        Lines = new[] { "Fighter", "Bard", "Fighter+Bard" },
        MaxStage = 8,
        ScreenFights = 2,
        KeepFights = 3,
        FinalFights = 3,
    };

    private readonly string _root = Directory.CreateTempSubdirectory("search-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Folder(string name) => Path.Combine(_root, name);

    private static string Told(SearchResult result) =>
        JsonSerializer.Serialize(result.Searches.Select(SearchCheckpoint.Save));

    private SearchResult Run(string folder, SearchOptions options, string? data = null) =>
        new SearchRun(data ?? TestPaths.GameData, Folder(folder)).Execute(options);

    [Fact]
    public void A_line_is_a_class_or_the_two_highest_of_a_build()
    {
        ClassId[] Of(params (ClassId Class, int Levels)[] parts) =>
            parts.SelectMany(p => Enumerable.Repeat(p.Class, p.Levels)).ToArray();

        // Task 53: a line is every class a build has, and three is the most unless a plan says otherwise.
        Assert.Equal(25, BuildLines.All(Data.ClassStats.Order).Count);
        Assert.Equal("Bard", BuildLines.Of(Data.ClassStats.Order, Of((ClassId.Bard, 10))));
        Assert.Equal("Fighter+Cleric", BuildLines.Of(Data.ClassStats.Order, Of((ClassId.Cleric, 6), (ClassId.Fighter, 4))));
        Assert.Equal("Fighter+Rogue+Bard", BuildLines.Of(Data.ClassStats.Order, Of((ClassId.Fighter, 2), (ClassId.Rogue, 5), (ClassId.Bard, 3))));
        // A single level of a class names it too.
        Assert.Equal("Fighter+Cleric+Bard", BuildLines.Of(Data.ClassStats.Order, Of((ClassId.Bard, 8), (ClassId.Cleric, 1), (ClassId.Fighter, 1))));
    }

    [Fact]
    public void Seeded_builds_belong_to_the_line_asked_for()
    {
        var generator = new BuildGenerator(Data);
        var rng = new Pcg32(5, 1);

        foreach (var line in BuildLines.All(Data.ClassStats.Order))
        {
            for (var i = 0; i < 20; i++)
            {
                Assert.Equal(line, BuildLines.Of(Data.ClassStats.Order, generator.LineHistory(rng, line)));
            }
        }
    }

    [Fact]
    public void Every_change_to_a_build_gives_a_legal_build_of_the_same_line_or_none()
    {
        var generator = new BuildGenerator(Data);
        var rng = new Pcg32(7, 1);
        var pets = BuildGenerator.Companions(Data.Companions).OfType<CompanionChoice>().ToList();
        var parents = BuildLines.All(Data.ClassStats.Order)
            .Select(line => generator.Seeded(rng, line, pets[0], Array.Empty<string>())!)
            .ToList();
        var made = 0;
        static IEnumerable<string> Counts(CharacterBuild b) =>
            b.ClassLevels.GroupBy(c => c).Select(g => $"{g.Key} {g.Count()}").Order();

        foreach (var parent in parents)
        {
            var other = generator.Seeded(rng, BuildLines.Of(Data.ClassStats.Order, parent.ClassLevels), null, Array.Empty<string>())!;
            for (var i = 0; i < 4; i++)
            {
                var children = new[]
                {
                    generator.DropSkill(rng, parent), generator.RaiseSkill(rng, parent),
                    generator.Relevel(rng, parent), generator.Resecret(rng, parent),
                    generator.Rechoose(rng, parent), generator.Reload(rng, parent),
                    generator.Restat(rng, parent, 20), generator.Restat(rng, parent, 5),
                    generator.Regear(rng, parent, Array.Empty<string>()), generator.Cross(rng, parent, other),
                    generator.Accompany(rng, parent, pets),
                };
                foreach (var child in children.OfType<CharacterBuild>())
                {
                    made++;
                    Assert.Empty(generator.Problems(ItemRolls.With(Data.Items, child, RollMode.Low)));
                    Assert.Empty(generator.Problems(ItemRolls.With(Data.Items, child, RollMode.High)));
                    // Only moving class levels may change the line (task 53); the search counts it under the new one.
                    if (Counts(child).SequenceEqual(Counts(parent)))
                    {
                        Assert.Equal(BuildLines.Of(Data.ClassStats.Order, parent.ClassLevels), BuildLines.Of(Data.ClassStats.Order, child.ClassLevels));
                    }
                    Assert.Equal(BuildJson.Write(child), BuildJson.Write(BuildJson.Read(BuildJson.Write(child))));
                }
            }
        }

        // Most changes find something.
        Assert.True(made > parents.Count * 4 * 5, $"only {made}");
    }

    [Fact]
    public void Required_items_are_worn_by_every_build_of_a_search()
    {
        var item = Data.Items.Items.First(i => i.Requires.Count > 0).Id;

        var result = Run("required", Tiny with { Required = new[] { item } });

        var found = result.Searches.SelectMany(s => s.Kept.Values).SelectMany(k => k).ToList();
        Assert.NotEmpty(found);
        Assert.All(found, f => Assert.Contains(f.Build.Equipment.Values, p => p.DefId == item));
    }

    [Fact]
    public void Builds_alike_in_weapon_and_skills_count_as_one()
    {
        var generator = new BuildGenerator(Data);
        var build = generator.Seeded(new Pcg32(3, 1), "Bard", null, Array.Empty<string>())!;
        var fewer = build with { Loadout = build.Loadout.Skip(1).ToList() };
        var far = build with { Loadout = build.Loadout.Skip(2).ToList() };

        Assert.True(build.Loadout.Count >= 3);
        Assert.True(BuildLines.Alike(Data, build, fewer, 1));
        Assert.False(BuildLines.Alike(Data, build, far, 1));
    }

    [Fact]
    public void The_same_seed_finds_the_same_builds_on_any_number_of_threads()
    {
        var one = Run("one", Tiny with { Threads = 1 });
        var many = Run("many", Tiny);

        Assert.Equal(Told(one), Told(many));
        Assert.All(one.Searches, s => Assert.Equal(Tiny.Lines!.Count, s.Kept.Count));
        Assert.All(one.Searches, s => Assert.InRange(s.Used, 1, Tiny.Size.Budget + (s.Generation * 6)));
    }

    [Fact]
    public void A_stopped_run_goes_on_to_the_same_end()
    {
        var unbroken = Run("unbroken", Tiny);
        using var stop = new CancellationTokenSource();
        var rounds = 0;

        Assert.Throws<OperationCanceledException>(() => new SearchRun(TestPaths.GameData, Folder("broken")).Execute(
            Tiny, cancel: stop.Token, after: _ =>
            {
                if (++rounds == 2)
                {
                    stop.Cancel();
                }
            }));
        var resumed = Run("broken", Tiny);

        Assert.Equal(Told(unbroken), Told(resumed));
    }

    [Fact]
    public void A_stop_is_heard_while_the_first_builds_are_still_being_made()
    {
        // A first generation that takes minutes to make, so the stop arrives in the middle of it.
        var huge = Tiny with { Size = new SearchSize("test", 20_000, 20_000, 1, 2, 3, 2, 2), Threads = 2 };
        using var stop = new CancellationTokenSource();
        var clock = new System.Diagnostics.Stopwatch();

        Assert.Throws<OperationCanceledException>(() => new SearchRun(TestPaths.GameData, Folder("early")).Execute(
            huge,
            progress: _ =>
            {
                clock.Start();
                stop.CancelAfter(500);
            },
            cancel: stop.Token));

        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(30), $"took {clock.Elapsed.TotalSeconds:F0}s to stop");
        Assert.All(SearchCheckpoint.Read(Folder("early"))!.States, s => Assert.Equal(0, s.Generation));
    }

    [Fact]
    public void Changed_data_or_settings_are_not_taken_up()
    {
        var data = Folder("data");
        foreach (var file in Directory.EnumerateFiles(TestPaths.GameData, "*", SearchOption.AllDirectories))
        {
            var copy = Path.Combine(data, Path.GetRelativePath(TestPaths.GameData, file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy);
        }

        Run("kept", Tiny, data);
        var before = File.ReadAllText(Path.Combine(Folder("kept"), SearchCheckpoint.FileName));
        Assert.Throws<ArgumentException>(() => Run("kept", Tiny with { Seed = 2 }, data));

        var numbers = Path.Combine(data, "balance", "engine", "combat.csv");
        File.WriteAllText(numbers, File.ReadAllText(numbers).Replace("combat,actionLock,500", "combat,actionLock,600"));
        var refused = Assert.Throws<ArgumentException>(() => Run("kept", Tiny, data));

        Assert.Contains("--restart", refused.Message);
        Assert.Equal(before, File.ReadAllText(Path.Combine(Folder("kept"), SearchCheckpoint.FileName)));
        new SearchRun(data, Folder("kept")).Execute(Tiny, restart: true);
    }

    [Fact]
    public void The_final_round_uses_fight_seeds_the_search_never_saw()
    {
        var seeds = new[] { 1UL, 2UL, 3UL, SearchOptions.MaxSeed }.Select(s => Tiny with { Seed = s }).ToList();
        var searched = seeds.SelectMany(o => Enumerable.Range(0, 100).Select(i => o.SearchFightSeed + (ulong)i)).ToList();
        var shown = seeds.SelectMany(o => Enumerable.Range(0, 100).Select(i => o.FinalFightSeed + (ulong)i)).ToList();

        // Seeds of different runs stay apart too.
        Assert.Equal(searched.Count, searched.Distinct().Count());
        Assert.Empty(searched.Intersect(shown));
        Assert.True(shown.Max() <= int.MaxValue, "score takes a seed as a whole number");
    }
}
