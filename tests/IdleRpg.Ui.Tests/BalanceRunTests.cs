using IdleRpg.Data;
using System.Diagnostics;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using IdleRpg.Web;
using Microsoft.Extensions.DependencyInjection;

namespace IdleRpg.Tests;

/// <summary>Searches that only pretend: they end when the test says so, or when they are asked to stop.</summary>
internal sealed class PretendSearch : IRunningSearch
{
    private readonly TaskCompletionSource<int> _exit = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public PretendSearch(SearchSpec spec) => Spec = spec;

    public SearchSpec Spec { get; }

    public bool Deaf { get; init; }

    public bool Killed { get; private set; }

    public Task<int> Exit => _exit.Task;

    public void End(int code = 0) => _exit.TrySetResult(code);

    public void Stop()
    {
        if (!Deaf)
        {
            End(130);
        }
    }

    public void Kill()
    {
        Killed = true;
        End(137);
    }
}

public sealed class BalanceRunQueueTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "runs-" + Guid.NewGuid().ToString("N"));
    private readonly List<PretendSearch> _started = new();
    private readonly List<BalanceRuns> _open = new();
    private bool _deaf;

    public BalanceRunQueueTests()
    {
        Directory.CreateDirectory(Path.Combine(_folder, "game"));
        File.WriteAllText(Path.Combine(_folder, "game", "items.json"), "before");
    }

    public void Dispose()
    {
        _open.ForEach(r => r.Dispose());
        Directory.Delete(_folder, true);
    }

    private BalanceRuns Runs(int keep = 30)
    {
        var runs = new BalanceRuns(
            Path.Combine(_folder, "balance"),
            (spec, _, _) =>
            {
                var search = new PretendSearch(spec) { Deaf = _deaf };
                lock (_started)
                {
                    _started.Add(search);
                }

                return search;
            },
            threads: 4, keep, maxBytes: 1 << 20, patience: TimeSpan.FromMilliseconds(200));
        _open.Add(runs);
        return runs;
    }

    private BalanceRun Add(BalanceRuns runs, string size = "small") =>
        runs.Add(size, 1, "Gm", "gm@example.com", "now", Path.Combine(_folder, "game"), "v1", out _)!;

    private static async Task Until(Func<bool> done)
    {
        for (var i = 0; i < 500 && !done(); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(done());
    }

    // A search that has finished, for a check to start from.
    private async Task<BalanceRun> Searched(BalanceRuns runs)
    {
        var search = Add(runs);
        var results = Path.Combine(runs.FolderOf(search.Id)!, "out");
        Directory.CreateDirectory(Path.Combine(results, "builds"));
        File.WriteAllText(Path.Combine(results, "results.json"), "{}");
        _started[^1].End();
        await Until(() => runs.Get(search.Id)!.Status == RunStatus.Done);
        return search;
    }

    private BalanceRun Check(BalanceRuns runs, string from, string size) => runs.AddWhatIf(
        size, "[]", new[] { new TriedItem("ring", "Ring", "h") }, from, "Gm", "gm@example.com", "now",
        Path.Combine(_folder, "game"), "v1", out _)!;

    [Fact]
    public async Task A_quick_check_pauses_a_long_run_which_goes_on_after_it()
    {
        var runs = Runs();
        var from = await Searched(runs);
        var longRun = Add(runs);
        var waiting = Add(runs);

        var quick = Check(runs, from.Id, "quick");

        await Until(() => runs.Get(quick.Id)!.Status == RunStatus.Running);
        Assert.Equal(RunStatus.Queued, runs.Get(longRun.Id)!.Status);
        Assert.Equal(new[] { RunKind.WhatIf }, new[] { _started[^1].Spec.Kind });
        Assert.True(File.Exists(Path.Combine(runs.FolderOf(quick.Id)!, "base", "results.json")));

        // The paused one goes on first, in the same folder, before the one that had not begun.
        _started[^1].End();
        await Until(() => runs.Get(longRun.Id)!.Status == RunStatus.Running);
        Assert.Equal(runs.FolderOf(longRun.Id), _started[^1].Spec.Folder);
        Assert.Equal(RunStatus.Queued, runs.Get(waiting.Id)!.Status);
    }

    [Fact]
    public async Task A_full_check_waits_its_turn_and_a_quick_one_does_not_pause_another()
    {
        var runs = Runs();
        var from = await Searched(runs);
        var first = Check(runs, from.Id, "quick");

        var full = Check(runs, from.Id, "full");
        var second = Check(runs, from.Id, "quick");

        Assert.Equal(RunStatus.Running, runs.Get(first.Id)!.Status);
        Assert.Equal(new int?[] { 1, 2 }, new[] { second, full }.Select(r => runs.Position(r.Id)));
    }

    [Fact]
    public async Task One_runs_at_a_time_and_the_rest_wait_their_turn()
    {
        var runs = Runs();
        var (first, second, third) = (Add(runs), Add(runs), Add(runs));

        Assert.Single(_started);
        Assert.Equal(RunStatus.Running, runs.Get(first.Id)!.Status);
        Assert.Equal(new int?[] { null, 1, 2 }, new[] { first, second, third }.Select(r => runs.Position(r.Id)));

        _started[0].End();
        await Until(() => _started.Count == 2);

        Assert.Equal(RunStatus.Done, runs.Get(first.Id)!.Status);
        Assert.Equal(RunStatus.Running, runs.Get(second.Id)!.Status);
        Assert.Equal(1, runs.Position(third.Id));
        Assert.Equal(4, _started[1].Spec.Threads);
    }

    [Fact]
    public async Task A_waiting_or_running_one_is_cancelled_and_can_be_taken_up_again()
    {
        var runs = Runs();
        var (first, second) = (Add(runs), Add(runs));

        Assert.True(runs.Cancel(second.Id));
        Assert.True(runs.Cancel(first.Id));
        await Until(() => runs.Get(first.Id)!.Status == RunStatus.Cancelled);

        Assert.Equal(RunStatus.Cancelled, runs.Get(second.Id)!.Status);
        Assert.Single(_started);
        Assert.False(runs.Cancel(first.Id));

        Assert.True(runs.Resume(first.Id));
        await Until(() => _started.Count == 2);
        Assert.Equal(_started[0].Spec.Folder, _started[1].Spec.Folder);
    }

    [Fact]
    public async Task One_that_does_not_leave_when_asked_is_killed()
    {
        _deaf = true;
        var runs = Runs();
        var run = Add(runs);

        runs.Cancel(run.Id);
        await Until(() => runs.Get(run.Id)!.Status == RunStatus.Cancelled);

        Assert.True(_started[0].Killed);
    }

    [Fact]
    public void Closing_the_web_stops_the_search_and_a_new_one_takes_it_up()
    {
        var runs = Runs();
        var (first, second) = (Add(runs), Add(runs));

        runs.Dispose();

        Assert.True(_started[0].Exit.IsCompleted);
        var again = Runs();
        Assert.Equal(RunStatus.Interrupted, again.Get(first.Id)!.Status);
        Assert.Equal(RunStatus.Interrupted, again.Get(second.Id)!.Status);
        // Nothing starts on its own.
        Assert.Single(_started);
        Assert.True(again.Resume(first.Id));
        Assert.Equal(2, _started.Count);
    }

    [Fact]
    public void A_run_the_web_died_under_is_interrupted()
    {
        var runs = Runs();
        var run = Add(runs);
        var path = Path.Combine(runs.FolderOf(run.Id)!, "job.json");
        var saved = File.ReadAllText(path);
        runs.Dispose();
        File.WriteAllText(path, saved);

        Assert.Equal(RunStatus.Interrupted, Runs().Get(run.Id)!.Status);
    }

    [Fact]
    public void A_second_web_on_the_same_folder_starts_nothing()
    {
        Add(Runs());
        var other = Runs();

        Assert.False(other.Ours);
        Assert.Null(other.Add("small", 1, "Gm", "", "now", Path.Combine(_folder, "game"), "v1", out var problem));
        Assert.NotNull(problem);
        Assert.Single(_started);
    }

    [Fact]
    public void Changing_the_data_afterwards_does_not_change_what_a_run_reads()
    {
        var runs = Runs();
        Add(runs);
        var waiting = Add(runs);

        File.WriteAllText(Path.Combine(_folder, "game", "items.json"), "after");

        Assert.Equal("before", File.ReadAllText(Path.Combine(runs.FolderOf(waiting.Id)!, "data", "items.json")));
    }

    [Fact]
    public async Task The_oldest_runs_go_and_pinned_ones_stay()
    {
        var runs = Runs(keep: 2);
        var all = new List<BalanceRun>();
        for (var i = 0; i < 4; i++)
        {
            all.Add(Add(runs));
            _started[i].End();
            await Until(() => runs.Get(all[i].Id) is { Status: RunStatus.Done });
            if (i == 0)
            {
                runs.Pin(all[0].Id, true);
            }
        }

        await Until(() => runs.List().Count == 2);
        Assert.Equal(new[] { all[3].Id, all[0].Id }, runs.List().Select(r => r.Id));
        Assert.False(runs.Delete(all[0].Id));
        Assert.True(Directory.Exists(runs.FolderOf(all[0].Id)));
        Assert.True(runs.Delete(all[3].Id));
    }

    [Fact]
    public void The_simulator_gets_each_option_as_an_argument_of_its_own()
    {
        var info = SimProcess.StartInfo("sim.dll", new SearchSpec(Path.Combine(_folder, "a folder; rm -rf"), "small", 7, 3));

        Assert.Equal("", info.Arguments);
        Assert.False(info.UseShellExecute);
        Assert.Contains(Path.Combine(_folder, "a folder; rm -rf", "data"), info.ArgumentList);
        // A search is told everything in its plan (task 53), not by a size and a seed.
        Assert.EndsWith("plan.json", info.ArgumentList[info.ArgumentList.IndexOf("--plan") + 1]);
        Assert.DoesNotContain("--size", info.ArgumentList);
        Assert.Equal("3", info.ArgumentList[info.ArgumentList.IndexOf("--threads") + 1]);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 1)]
    [InlineData(4, 2)]
    [InlineData(12, 10)]
    public void Two_cores_are_left_for_the_web(int cores, int threads) =>
        Assert.Equal(threads, BalanceRuns.MostThreads(cores));
}

/// <summary>Asking the web for runs, with the simulator itself behind it.</summary>
public sealed class BalanceRouteTests : IClassFixture<TeamSite>
{
    private readonly TeamSite _site;

    public BalanceRouteTests(TeamSite site) => _site = site;

    private async Task<(HttpStatusCode Status, JsonElement Body)> As(
        string role, HttpMethod method, string path, string? body = null)
    {
        var response = await _site.Send(
            method, path, _site.Tunnel, _site.Access.Token(role + "@example.com"), body: body,
            headers: new[] { ("Origin", "https://" + TeamSite.Domain), (GmGuard.Header, "1") });
        var text = await response.Content.ReadAsStringAsync();
        return (response.StatusCode, text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone());
    }

    [Theory]
    [InlineData("""{}""")]
    [InlineData("""{ "size": "huge" }""")]
    [InlineData("""{ "size": "small --out /tmp/x" }""")]
    [InlineData("""{ "size": "small", "seed": 0 }""")]
    [InlineData("""{ "size": "small", "seed": 100001 }""")]
    [InlineData("""{ "size": "small", "seed": "1 --restart" }""")]
    public async Task Anything_not_on_the_list_is_refused(string body)
    {
        var (status, _) = await As("owner", HttpMethod.Post, "/api/balance/runs", body);

        Assert.Equal(HttpStatusCode.BadRequest, status);
    }

    // A finished run is only files, so one is made by hand in the folder of a cancelled one.
    private async Task<string> FilesOfARun(string results)
    {
        var (_, run) = await As("owner", HttpMethod.Post, "/api/balance/runs", """{ "size": "small" }""");
        var id = run.GetProperty("id").GetString()!;
        await As("owner", HttpMethod.Post, $"/api/balance/runs/{id}/cancel");
        var runs = _site.App.Services.GetRequiredService<BalanceRuns>();
        var clock = Stopwatch.StartNew();
        while (runs.Get(id)!.Status != "cancelled" && clock.Elapsed < TimeSpan.FromSeconds(30))
        {
            await Task.Delay(200);
        }

        var builds = Path.Combine(runs.FolderOf(id)!, "out", "builds");
        Directory.CreateDirectory(builds);
        File.WriteAllText(Path.Combine(runs.FolderOf(id)!, "out", "results.json"), results);
        File.WriteAllText(
            Path.Combine(builds, "b0123456789abcdef.json"),
            BuildJson.Write(BuildJson.Read("""
                { "formatVersion": 1, "name": "one", "classHistory": ["Fighter"], "currentJobLevel": 1,
                  "characterLevel": 1, "stats": { "str": 0, "agi": 0, "vit": 0, "int": 0, "dex": 0, "luk": 0 },
                  "spentPoints": [], "awakeChoices": {}, "subclasses": {}, "loadout": [], "ranks": {},
                  "conditions": {} }
                """)));
        return id;
    }

    // An item of the game as the maker would send it, with one number changed.
    private async Task<string> Draft(int extra = 0)
    {
        var (_, list) = await As("tester", HttpMethod.Get, "/api/workshop");
        var id = list.GetProperty("items")[0].GetProperty("id").GetString();
        var (_, item) = await As("tester", HttpMethod.Get, "/api/workshop/items/" + id);
        var draft = (JsonObject)JsonNode.Parse(item.GetProperty("live").GetRawText())!;
        var number = (JsonObject)draft["numbers"]![0]!;
        number["base"] = (int)number["base"]! + extra;
        return draft.ToJsonString();
    }

    [Fact]
    public async Task A_check_is_refused_to_who_may_not_ask_it_and_with_what_cannot_be_tried()
    {
        var draft = await Draft();

        var (full, _) = await As("tester", HttpMethod.Post, "/api/balance/whatif",
            $$"""{ "size": "full", "drafts": [{{draft}}] }""");
        var (size, _) = await As("gm", HttpMethod.Post, "/api/balance/whatif",
            $$"""{ "size": "huge", "drafts": [{{draft}}] }""");
        var (none, _) = await As("gm", HttpMethod.Post, "/api/balance/whatif", """{ "size": "quick" }""");
        var (bad, why) = await As("gm", HttpMethod.Post, "/api/balance/whatif",
            """{ "size": "quick", "drafts": [{ "definition": { "id": "odd" }, "numbers": [] }] }""");

        Assert.Equal(HttpStatusCode.Forbidden, full);
        Assert.Equal(HttpStatusCode.BadRequest, size);
        Assert.Equal(HttpStatusCode.BadRequest, none);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, bad);
        Assert.Contains("odd", why.GetProperty("error").GetString());
    }

    [Fact]
    public async Task One_person_asks_only_so_often_and_an_edited_draft_is_said_to_have_moved_on()
    {
        var from = await FilesOfARun("{}");
        var runs = _site.App.Services.GetRequiredService<BalanceRuns>();
        var draft = await Draft();
        var read = JsonSerializer.Deserialize<ItemDraft>(draft, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        var id = read.Definition["id"]!.ToString();
        var item = new TriedItem(id, id, WhatIfEndpoints.Hash(read));
        for (var i = 0; i < WhatIfEndpoints.QuickPerHour; i++)
        {
            Assert.NotNull(runs.AddWhatIf(
                "quick", "[]", new[] { item }, from, "Tester", "tester@example.com", DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz"),
                Path.Combine(TestPaths.Root, "data", "definitions", "items"), "v", out var problem));
            runs.Cancel(runs.List()[0].Id);
            var clock = Stopwatch.StartNew();
            while (runs.List()[0].Status is "queued" or "running" && clock.Elapsed < TimeSpan.FromSeconds(30))
            {
                await Task.Delay(100);
            }
        }

        var (often, _) = await As("tester", HttpMethod.Post, "/api/balance/whatif",
            $$"""{ "size": "quick", "drafts": [{{draft}}] }""");
        Assert.Equal(HttpStatusCode.TooManyRequests, often);

        // Cancelled checks are not the latest of anything, so one more is left waiting.
        runs.AddWhatIf("quick", "[]", new[] { item }, from, "Gm", "gm@example.com", "now",
            Path.Combine(TestPaths.Root, "data", "definitions", "items"), "v", out _);
        var (_, same) = await As("tester", HttpMethod.Post, "/api/balance/whatif/latest", draft);
        var (_, moved) = await As("tester", HttpMethod.Post, "/api/balance/whatif/latest", await Draft(extra: 1));
        Assert.False(same.GetProperty("outdated").GetBoolean(), same.ToString());
        Assert.True(moved.GetProperty("outdated").GetBoolean(), moved.ToString());
    }

    [Fact]
    public async Task A_build_of_a_run_is_given_with_the_companion_asked_for()
    {
        var id = await FilesOfARun("{}");
        var path = $"/api/balance/runs/{id}/builds/b0123456789abcdef";

        var (status, alone) = await As("tester", HttpMethod.Get, path + "?companion=none");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.False(alone.TryGetProperty("companion", out var none) && none.ValueKind == JsonValueKind.Object);

        var (_, with) = await As("tester", HttpMethod.Get, path + "?companion=wolf%3Abite%2Bhowl");
        Assert.Equal("wolf", with.GetProperty("companion").GetProperty("type").GetString());

        foreach (var wrong in new[] { "b0123456789abcdeg", "..%2F..%2Fresults", "b0123456789abcde0" })
        {
            var (missing, _) = await As("tester", HttpMethod.Get, $"/api/balance/runs/{id}/builds/{wrong}");
            Assert.Equal(HttpStatusCode.NotFound, missing);
        }
    }

    [Fact]
    public async Task Two_runs_of_different_shapes_are_not_compared()
    {
        const string old = """{ "format": 1, "champions": [] }""";
        const string now = """{ "format": 2, "size": "small", "seed": 1, "champions": [] }""";
        var first = await FilesOfARun(now);
        var second = await FilesOfARun(old);

        var (same, _) = await As("tester", HttpMethod.Get, $"/api/balance/compare?before={first}&after={first}");
        var (other, body) = await As("tester", HttpMethod.Get, $"/api/balance/compare?before={second}&after={first}");

        Assert.Equal(HttpStatusCode.OK, same);
        Assert.Equal(HttpStatusCode.Conflict, other);
        Assert.Contains("2", body.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Each_role_asks_for_what_it_may_and_the_real_simulator_runs_and_stops()
    {
        const string small = """{ "size": "small", "seed": 3 }""";
        Assert.Equal(HttpStatusCode.Forbidden, (await As("tester", HttpMethod.Post, "/api/balance/runs", small)).Status);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await As("gm", HttpMethod.Post, "/api/balance/runs", """{ "size": "normal" }""")).Status);

        var (status, run) = await As("owner", HttpMethod.Post, "/api/balance/runs", small);
        Assert.Equal(HttpStatusCode.OK, status);
        var path = "/api/balance/runs/" + run.GetProperty("id").GetString();
        Assert.Equal(HttpStatusCode.Forbidden, (await As("gm", HttpMethod.Post, path + "/cancel")).Status);

        // It gets as far as saying how far it is.
        var seen = default(JsonElement);
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < TimeSpan.FromSeconds(120))
        {
            var (_, all) = await As("tester", HttpMethod.Get, "/api/balance/runs");
            seen = all.GetProperty("runs")[0];
            if (seen.GetProperty("status").GetString() != "running"
                || seen.GetProperty("progress").ValueKind == JsonValueKind.Object)
            {
                break;
            }

            await Task.Delay(1000);
        }

        Assert.True(seen.GetProperty("status").GetString() == "running", seen.ToString());
        Assert.True(seen.GetProperty("progress").GetProperty("total").GetInt64() > 0, seen.ToString());

        // A teammate helps (task 52): only with the server's own code and the run's own data.
        var code = (await As("tester", HttpMethod.Get, "/api/balance/help")).Body.GetProperty("code").GetString();
        var version = seen.GetProperty("dataVersion").GetString();
        var (_, data) = await As("tester", HttpMethod.Get, path + "/help/data");
        Assert.True(data.GetProperty("files").EnumerateObject().Any(), "no data files");
        string Turn(string code, string more = "") =>
            $$"""{ "machine": "m1", "code": "{{code}}", "data": "{{version}}", "workers": 2{{more}} }""";
        Assert.Equal(HttpStatusCode.Conflict, (await As("tester", HttpMethod.Post, path + "/help", Turn("old"))).Status);
        var bad = """{ "machine": "../x", "code": "CODE", "data": "DATA", "workers": 2 }"""
            .Replace("CODE", code).Replace("DATA", version);
        Assert.Equal(HttpStatusCode.BadRequest, (await As("tester", HttpMethod.Post, path + "/help", bad)).Status);

        var answer = default(JsonElement);
        clock.Restart();
        while (clock.Elapsed < TimeSpan.FromSeconds(120))
        {
            (_, answer) = await As("tester", HttpMethod.Post, path + "/help", Turn(code!));
            if (answer.GetProperty("chunk").ValueKind == JsonValueKind.Object)
            {
                break;
            }

            await Task.Delay(500);
        }

        var chunk = answer.GetProperty("chunk");
        var jobs = chunk.GetProperty("jobs").GetArrayLength();
        Assert.InRange(jobs, 1, 2);
        // Numbers no measurement gave: the simulator finds out and asks no more of that machine.
        var made = string.Join(',', Enumerable.Repeat("""{ "stage": 99, "clearMs": 1 }""", jobs));
        var (_, after) = await As("tester", HttpMethod.Post, path + "/help",
            Turn(code!, $$""", "chunk": {{chunk.GetProperty("id").GetInt64()}}, "values": [{{made}}]"""));
        Assert.True(after.GetProperty("banned").GetBoolean(), after.ToString());

        Assert.Equal(HttpStatusCode.OK, (await As("owner", HttpMethod.Post, path + "/cancel")).Status);
        var runs = _site.App.Services.GetRequiredService<BalanceRuns>();
        clock.Restart();
        while (runs.Get(run.GetProperty("id").GetString()!)!.Status == "running" && clock.Elapsed < TimeSpan.FromSeconds(30))
        {
            await Task.Delay(200);
        }

        Assert.Equal("cancelled", runs.Get(run.GetProperty("id").GetString()!)!.Status);
        var folder = runs.FolderOf(run.GetProperty("id").GetString()!)!;
        var log = Path.Combine(folder, "log.txt");
        // It left of its own accord, with what it had saved.
        Assert.True(
            File.Exists(Path.Combine(folder, "out", "checkpoint.json")),
            "no checkpoint; " + (File.Exists(log) ? File.ReadAllText(log) : "no log"));
    }
}
