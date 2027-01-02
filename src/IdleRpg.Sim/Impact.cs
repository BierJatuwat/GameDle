using System.Diagnostics;
using System.Text.Json;
using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Sim;

/// <summary>
/// The best stage of one line against one group at one level: of the champions the base run kept for that line,
/// those still legal. Before is what the base run measured of them, After what they reach with the data as it is.
/// After and Change are null when none is left to measure; that is never 0.
/// </summary>
public sealed record ImpactRow(
    int Level, string Preset, string Line, int Before, int? After, int? Change, string? Build, string? Companion);

/// <summary>A champion of the base run that the game no longer allows, and why.</summary>
public sealed record ImpactIllegal(int Level, string Line, string Build, string Companion, string Reason);

public sealed record ImpactResults(
    int Format, string Note, string BaseContentVersion, string ContentVersion, bool SameData, bool SameCode,
    IReadOnlyList<int> Levels, IReadOnlyList<string> Presets, IReadOnlyList<string> GonePresets,
    IReadOnlyList<ImpactRow> Rows, IReadOnlyList<ImpactIllegal> Illegal, long ElapsedMs, int Threads)
{
    public const int CurrentFormat = 1;

    public const string FileName = "impact.json";

    public const string Says =
        "บอกได้ว่า build เดิมขึ้นหรือลง แต่ไม่เจอ build ใหม่ที่แรงขึ้นจากการแก้ครั้งนี้";
}

/// <summary>
/// What a change of the numbers did to the champions of a finished run (task 53): each is measured against every
/// group of that run with the data as it is, on the same fight seeds, levels and companions. Nothing is searched.
/// </summary>
public static class Impact
{
    private const int Chunk = 120;

    private sealed record Kept(
        int Level, string Line, string Name, string Companion, CharacterBuild? Build, string? Problem,
        IReadOnlyDictionary<string, int> Was);

    public static ImpactResults Execute(
        string dataFolder, string baseFolder, string outFolder, int threads, Action<SearchProgress>? progress = null,
        CancellationToken cancel = default)
    {
        var clock = Stopwatch.StartNew();
        var data = GameData.Load(dataFolder);
        var contentVersion = ContentVersion.Of(new FileContentSource(dataFolder));
        var found = Read(baseFolder);
        var presets = found.Presets.Where(p => data.Stage.Presets.Any(x => x.Id == p)).ToList();
        var kept = Champions(data, baseFolder, found);

        Directory.CreateDirectory(outFolder);
        var stopFile = Path.Combine(outFolder, SearchRun.StopFile);
        File.Delete(stopFile);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        using var watch = new Timer(
            _ =>
            {
                if (File.Exists(stopFile))
                {
                    stop.Cancel();
                }
            },
            null, 300, 300);
        var queue = new WorkQueue(threads, stop.Token);
        var scorer = new BuildScorer(data);
        // As the final round of the base run measured, so that with nothing changed nothing differs.
        var fights = new BalanceOptions(found.FinalFightSeed, 1, found.Fights, threads)
        {
            MaxStage = found.MaxStage,
            Queue = queue,
        };

        var jobs = kept.Where(k => k.Problem is null).SelectMany(k => presets.Select(p => (Kept: k, Preset: p)))
            .ToList();
        var stages = new Dictionary<(Kept, string), int>();
        var done = 0;
        foreach (var chunk in jobs.Chunk(Chunk))
        {
            var left = done == 0 ? (int?)null : (int)(clock.Elapsed.TotalSeconds * (jobs.Count - done) / done);
            progress?.Invoke(new SearchProgress("impact", done, jobs.Count, left));
            try
            {
                var scores = queue.Add(
                    chunk.Length,
                    i => scorer.Measure(fights, scorer.Party(chunk[i].Kept.Build!), chunk[i].Preset).Stage)
                    .GetAwaiter().GetResult();
                for (var i = 0; i < chunk.Length; i++)
                {
                    stages[chunk[i]] = scores[i];
                }
            }
            catch (AggregateException e) when (e.Flatten().InnerExceptions.All(x => x is OperationCanceledException))
            {
                throw new OperationCanceledException();
            }

            done += chunk.Length;
            stop.Token.ThrowIfCancellationRequested();
        }

        var rows = kept.GroupBy(k => (k.Level, k.Line))
            .SelectMany(line => presets.Select(preset =>
            {
                // Like with like: a champion the game no longer allows counts on neither side.
                var legal = line.Where(k => k.Problem is null && k.Was.ContainsKey(preset)).ToList();
                if (legal.Count == 0)
                {
                    var was = line.Where(k => k.Was.ContainsKey(preset)).Select(k => k.Was[preset]).DefaultIfEmpty(0)
                        .Max();
                    return new ImpactRow(line.Key.Level, preset, line.Key.Line, was, null, null, null, null);
                }

                var before = legal.Max(k => k.Was[preset]);
                var best = legal.OrderByDescending(k => stages[(k, preset)])
                    .ThenBy(k => k.Name, StringComparer.Ordinal).ThenBy(k => k.Companion, StringComparer.Ordinal)
                    .First();
                var after = stages[(best, preset)];
                return new ImpactRow(
                    line.Key.Level, preset, line.Key.Line, before, after, after - before, best.Name, best.Companion);
            }))
            .OrderByDescending(r => Math.Abs(r.Change ?? 0))
            .ThenBy(r => r.Level)
            .ThenBy(r => r.Preset, StringComparer.Ordinal)
            .ThenBy(r => r.Line, StringComparer.Ordinal)
            .ToList();

        var result = new ImpactResults(
            ImpactResults.CurrentFormat, ImpactResults.Says, found.ContentVersion, contentVersion,
            found.ContentVersion == contentVersion, found.CodeVersion == SearchCheckpoint.CodeVersion(),
            kept.Select(k => k.Level).Distinct().Order().ToList(), presets,
            found.Presets.Except(presets, StringComparer.Ordinal).ToList(), rows,
            kept.Where(k => k.Problem is not null)
                .Select(k => new ImpactIllegal(k.Level, k.Line, k.Name, k.Companion, k.Problem!)).ToList(),
            clock.ElapsedMilliseconds, threads);
        var path = Path.Combine(outFolder, ImpactResults.FileName);
        File.WriteAllText(path + ".new", JsonSerializer.Serialize(
            result,
            new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                WriteIndented = true,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            }));
        File.Move(path + ".new", path, overwrite: true);
        progress?.Invoke(new SearchProgress("done", jobs.Count, jobs.Count, 0));
        return result;
    }

    private static LeaderboardResults Read(string folder)
    {
        var path = Path.Combine(folder, LeaderboardReport.ResultsFile);
        if (!File.Exists(path))
        {
            throw new ArgumentException($"There is no search result in {folder}. Run a search first.");
        }

        LeaderboardResults? results;
        try
        {
            results = JsonSerializer.Deserialize<LeaderboardResults>(
                File.ReadAllText(path), new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        }
        catch (JsonException e)
        {
            throw new ArgumentException($"{path} cannot be read: {e.Message}");
        }

        return results is not null && LeaderboardResults.Readable(results.Format)
            ? results
            : throw new ArgumentException($"{path} is of another format. Run a new search.");
    }

    // Each champion once however many groups it won, with the companion it had and what it reached before.
    private static IReadOnlyList<Kept> Champions(GameData data, string folder, LeaderboardResults found)
    {
        var companions = BuildGenerator.Companions(data.Companions)
            .ToDictionary(BuildScorer.Label, c => c, StringComparer.Ordinal);
        var generator = new BuildGenerator(data);
        var scorer = new BuildScorer(data);
        return found.Champions
            .DistinctBy(c => (c.Level, c.Line, c.Build, c.Companion))
            .Select(c =>
            {
                var was = new Dictionary<string, int>(
                    found.Profiles
                        .FirstOrDefault(p => p.Level == c.Level && p.Build == c.Build && p.Companion == c.Companion)
                        ?.Stages ?? new SortedDictionary<string, int>(),
                    StringComparer.Ordinal);
                foreach (var own in found.Champions.Where(
                    x => x.Level == c.Level && x.Build == c.Build && x.Companion == c.Companion))
                {
                    was[own.Preset] = own.Stage;
                }

                CharacterBuild? build = null;
                string? problem;
                try
                {
                    var read = BuildJson.Read(
                        File.ReadAllText(Path.Combine(folder, "builds", Path.GetFileName(c.Build) + ".json")));
                    if (!companions.TryGetValue(c.Companion, out var companion))
                    {
                        problem = $"ไม่มีคู่หู {c.Companion} แล้ว";
                    }
                    else
                    {
                        build = read with { Companion = companion };
                        var problems = generator.Problems(build);
                        problem = problems.Count > 0 ? string.Join("; ", problems) : null;
                        scorer.Party(build);
                    }
                }
                catch (Exception e) when (e is InvalidOperationException or ArgumentException or IOException
                    or KeyNotFoundException or JsonException or FormatException or GameDataException)
                {
                    problem = e.Message;
                }

                return new Kept(c.Level, c.Line, c.Build, c.Companion, build, problem, was);
            })
            .ToList();
    }
}
