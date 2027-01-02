using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using IdleRpg.Sim;
using IdleRpg.Web;
using Microsoft.Extensions.DependencyInjection;

namespace IdleRpg.Tests;

/// <summary>One real, tiny search, written as the simulator writes a run.</summary>
public sealed class FinishedRun : IDisposable
{
    public FinishedRun()
    {
        Out = Path.Combine(Root, "out");
        var options = new SearchOptions(new SearchSize("small", 16, 8, 1, 1, 2, 2, 2), 1, 8)
        {
            Presets = new[] { "swarm" },
            Lines = new[] { "Fighter", "Rogue" },
            MaxStage = 6,
            ScreenFights = 2,
            KeepFights = 2,
            FinalFights = 2,
        };
        var run = new SearchRun(TestPaths.GameData, Out);
        LeaderboardReport.Write(run.Data, run.Execute(options), Out);
        Run = new BalanceRun
        {
            Id = "20261231-000000-aaaaaa", Size = "small", Seed = 1, By = "Ann", ByEmail = "ann@example.com",
            At = "2026-12-31 10:00:00 +07:00", Order = 1, Status = RunStatus.Done, DataVersion = "data-version",
        };
        Zip = RunArchive.Pack(Run, Out);
    }

    public string Root { get; } = Directory.CreateTempSubdirectory("archive-").FullName;

    public string Out { get; }

    public BalanceRun Run { get; }

    public byte[] Zip { get; }

    /// <summary>The same zip with files changed, added or, with null, taken out.</summary>
    public byte[] With(params (string Name, byte[]? Bytes)[] changes)
    {
        var files = new List<(string Name, byte[] Bytes)>();
        using (var read = new ZipArchive(new MemoryStream(Zip)))
        {
            foreach (var entry in read.Entries.Where(e => changes.All(c => c.Name != e.FullName)))
            {
                using var bytes = new MemoryStream();
                using var open = entry.Open();
                open.CopyTo(bytes);
                files.Add((entry.FullName, bytes.ToArray()));
            }
        }

        files.AddRange(changes.Where(c => c.Bytes is not null).Select(c => (c.Name, c.Bytes!)));
        return Zipped(files);
    }

    public static byte[] Zipped(IEnumerable<(string Name, byte[] Bytes)> files)
    {
        using var packed = new MemoryStream();
        using (var zip = new ZipArchive(packed, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, bytes) in files)
            {
                using var entry = zip.CreateEntry(name).Open();
                entry.Write(bytes);
            }
        }

        return packed.ToArray();
    }

    public byte[] Results => File.ReadAllBytes(Path.Combine(Out, "results.json"));

    public void Dispose() => Directory.Delete(Root, true);
}

public sealed class RunArchiveTests : IClassFixture<FinishedRun>, IDisposable
{
    private static readonly string[] Sizes = { "small", "normal", "night" };

    private readonly FinishedRun _done;
    private readonly string _folder = Directory.CreateTempSubdirectory("import-").FullName;
    private readonly BalanceRuns _runs;

    public RunArchiveTests(FinishedRun done)
    {
        _done = done;
        _runs = new BalanceRuns(
            _folder, (_, _, _) => throw new InvalidOperationException("no search"), threads: 2, keep: 30,
            maxBytes: 1L << 30);
    }

    public void Dispose()
    {
        _runs.Dispose();
        Directory.Delete(_folder, true);
    }

    private static RunUpload? Read(byte[] zip, out string? problem) =>
        RunArchive.Read(new MemoryStream(zip), Sizes, out problem);

    [Fact]
    public void Another_folder_reads_every_file_as_it_was_and_no_email_or_path_is_in_them()
    {
        var upload = Read(_done.Zip, out var problem);
        Assert.Null(problem);
        var run = _runs.Import(upload!, "Bob", "bob@example.com", out var already, out problem)!;

        Assert.False(already);
        Assert.Equal((RunStatus.Done, "Ann", "Bob", "data-version"), (run.Status, run.By, run.ImportedBy, run.DataVersion));
        // The same bytes, so the same places in every rank.
        Assert.Equal(_done.Results, File.ReadAllBytes(_runs.ResultsFileOf(run.Id)!));
        var champion = JsonDocument.Parse(_done.Results).RootElement.GetProperty("champions")[0].GetProperty("build").GetString()!;
        Assert.NotNull(_runs.BuildOf(run.Id, champion));
        Assert.False(_runs.Resume(run.Id));

        using var zip = new ZipArchive(new MemoryStream(_done.Zip));
        Assert.DoesNotContain(zip.Entries, e => e.FullName.Contains("checkpoint", StringComparison.Ordinal));
        foreach (var entry in zip.Entries)
        {
            using var text = new StreamReader(entry.Open());
            var all = text.ReadToEnd();
            Assert.DoesNotContain("@", all);
            Assert.DoesNotContain(Path.GetFileName(_done.Root), all);
            Assert.DoesNotContain("Users", all);
        }

        Assert.Equal("balance-small-seed1-2026-12-31.zip", RunArchive.FileName(_done.Run));
    }

    [Fact]
    public void A_name_that_is_an_address_is_not_sent_on()
    {
        var zip = RunArchive.Pack(_done.Run with { By = "ann@example.com" }, _done.Out);

        Assert.Equal("", Read(zip, out _)!.Run.By);
    }

    [Fact]
    public void The_same_result_again_is_the_run_that_has_it()
    {
        var first = _runs.Import(Read(_done.Zip, out _)!, "Bob", "", out _, out _)!;
        var again = _runs.Import(Read(_done.Zip, out _)!, "Cat", "", out var already, out _)!;

        Assert.True(already);
        Assert.Equal(first.Id, again.Id);
        Assert.Single(_runs.List());
        Assert.NotNull(_runs.Export(first.Id));
    }

    [Theory]
    [InlineData("../results.json")]
    [InlineData("builds/../../x.json")]
    [InlineData("builds/b0123456789abcdef.json/..")]
    [InlineData("/etc/results.json")]
    [InlineData("C:\\x.json")]
    [InlineData("builds\\b0123456789abcdef.json")]
    [InlineData("out/results.json")]
    [InlineData("checkpoint.json")]
    public void A_file_outside_the_list_refuses_the_whole_zip(string name)
    {
        Assert.Null(Read(_done.With((name, new byte[] { 1 })), out var problem));

        Assert.Contains("ไม่ได้อยู่ในรายการ", problem);
    }

    [Fact]
    public void What_is_not_a_run_is_refused_with_the_reason()
    {
        var results = (JsonObject)JsonNode.Parse(_done.Results)!;
        byte[] Changed(string key, JsonNode? value)
        {
            var copy = (JsonObject)results.DeepClone();
            copy[key] = value;
            return Encoding.UTF8.GetBytes(copy.ToJsonString());
        }

        void Refused(byte[] zip, string why)
        {
            Assert.Null(Read(zip, out var problem));
            Assert.Contains(why, problem);
        }

        Refused(new byte[] { 1, 2, 3, 4 }, "zip");
        Refused(_done.Zip[..(_done.Zip.Length / 2)], "zip");
        Refused(_done.With(("results.json", null)), "results.json");
        Refused(_done.With(("run.json", null)), "run.json");
        Refused(_done.With(("results.json", "not json"u8.ToArray())), "อ่านไม่ได้");
        Refused(_done.With(("results.json", Changed("format", 9))), "ไม่รู้จักรูปแบบผล 9");
        Refused(_done.With(("results.json", Changed("champions", null))), "โครง");
        Refused(_done.With(("results.json", Changed("champions", new JsonArray((JsonNode?)null)))), "โครง");
        Refused(_done.With(("results.json", Changed("boards", new JsonArray(new JsonObject())))), "โครง");
        Refused(_done.With(("results.json", Changed("size", "normal"))), "run.json");
        Refused(_done.With(("run.json", "{}"u8.ToArray())), "run.json");
        Refused(_done.With(("builds/b0123456789abcdef.json", "{}"u8.ToArray())), "build");
    }

    [Fact]
    public void What_unpacks_too_big_is_stopped_while_unpacking_and_nothing_is_left()
    {
        var zip = _done.With(("report.md", new byte[RunArchive.MostUnpacked + 1]));
        Assert.True(zip.Length < RunArchive.MostPacked);

        Assert.Null(Read(zip, out var problem));
        Assert.Contains("100 MB", problem);
        Assert.Empty(_runs.List());
        Assert.Empty(Directory.GetDirectories(Path.Combine(_folder, "runs")));
        Assert.Empty(Directory.GetDirectories(_folder, "import-*"));
    }
}

/// <summary>The two routes, through the tunnel of a team, where a request is otherwise held small.</summary>
public sealed class RunArchiveRouteTests : IClassFixture<TeamSite>, IClassFixture<FinishedRun>
{
    private readonly TeamSite _site;
    private readonly FinishedRun _done;

    public RunArchiveRouteTests(TeamSite site, FinishedRun done)
    {
        _site = site;
        _done = done;
    }

    private async Task<(HttpStatusCode Status, string Body)> Upload(string role, byte[] zip, string type = "application/zip")
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{_site.Tunnel}/api/balance/import");
        request.Headers.Host = TeamSite.Domain;
        request.Headers.Add("Origin", "https://" + TeamSite.Domain);
        request.Headers.Add(AccessTokens.Header, _site.Access.Token(role + "@example.com"));
        request.Content = new ByteArrayContent(zip);
        request.Content.Headers.ContentType = new MediaTypeHeaderValue(type);
        var response = await _site.Http.SendAsync(request);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_gm_brings_in_what_anyone_may_then_download()
    {
        // Larger than a request of this team may otherwise be.
        var noise = new byte[900 * 1024];
        new Random(1).NextBytes(noise);
        var zip = _done.With(("report.md", noise));

        Assert.Equal(HttpStatusCode.Forbidden, (await Upload("tester", zip)).Status);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, (await Upload("gm", zip, "text/plain")).Status);
        var (status, body) = await Upload("gm", zip);
        Assert.True(status == HttpStatusCode.OK, body);
        var id = JsonDocument.Parse(body).RootElement.GetProperty("id").GetString();
        var again = JsonDocument.Parse((await Upload("gm", zip)).Body).RootElement;
        Assert.True(again.GetProperty("already").GetBoolean());
        Assert.Equal(id, again.GetProperty("id").GetString());

        var download = await _site.Send(
            HttpMethod.Get, $"/api/balance/runs/{id}/export", _site.Tunnel, _site.Access.Token("tester@example.com"));
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal("balance-small-seed1-2026-12-31.zip", download.Content.Headers.ContentDisposition!.FileName);
        Assert.NotNull(RunArchive.Read(await download.Content.ReadAsStreamAsync(), new[] { "small" }, out _));

        // The sender is still sending when it is refused, and must hear why all the same.
        var (big, why) = await Upload("gm", new byte[RunArchive.MostPacked + 1]);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, big);
        Assert.Contains("20 MB", JsonDocument.Parse(why).RootElement.GetProperty("error").GetString());
    }
}
