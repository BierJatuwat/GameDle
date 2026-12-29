using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using IdleRpg.Web;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace IdleRpg.Tests;

/// <summary>Stands in for Cloudflare Access: a key of its own and the certs document for it.</summary>
internal sealed class FakeAccess : IDisposable
{
    public const string Issuer = "https://example-team.cloudflareaccess.com";
    public const string Audience = "audience-for-tests";

    private readonly RSA _key = RSA.Create(2048);

    public int Fetches { get; private set; }

    public bool Down { get; set; }

    public Task<string> Certs()
    {
        Fetches++;
        if (Down)
        {
            throw new HttpRequestException("down");
        }

        var p = _key.ExportParameters(false);
        return Task.FromResult(JsonSerializer.Serialize(new
        {
            keys = new[] { new { kid = "one", kty = "RSA", n = Url(p.Modulus!), e = Url(p.Exponent!) } },
        }));
    }

    public string Token(
        string email = "tester@example.com", string audience = Audience, string issuer = Issuer, int expiresIn = 600,
        string alg = "RS256", string kid = "one", RSA? signedBy = null)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var head = Url(JsonSerializer.SerializeToUtf8Bytes(new { alg, kid }));
        var body = Url(JsonSerializer.SerializeToUtf8Bytes(
            new { aud = new[] { audience }, iss = issuer, exp = now + expiresIn, email }));
        var signed = alg == "none" ? "" : Url((signedBy ?? _key).SignData(
            Encoding.ASCII.GetBytes(head + "." + body), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
        return head + "." + body + "." + signed;
    }

    public void Dispose() => _key.Dispose();

    private static string Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

public sealed class AccessTokenTests : IDisposable
{
    private readonly FakeAccess _access = new();
    private DateTimeOffset _now = DateTimeOffset.UtcNow;

    public void Dispose() => _access.Dispose();

    private AccessTokens Tokens() => new(FakeAccess.Issuer, FakeAccess.Audience, _access.Certs, () => _now);

    [Fact]
    public async Task A_good_token_gives_its_email() =>
        Assert.Equal("tester@example.com", await Tokens().Email(_access.Token()));

    [Fact]
    public async Task Every_other_token_is_refused()
    {
        using var other = RSA.Create(2048);
        var good = _access.Token().Split('.');
        var changed = good[0] + "." + _access.Token("owner@example.com").Split('.')[1] + "." + good[2];
        var bad = new[]
        {
            null, "", "a.b.c", _access.Token(expiresIn: -600), _access.Token(signedBy: other), changed,
            _access.Token(audience: "another"), _access.Token(issuer: "https://other.cloudflareaccess.com"),
            _access.Token(alg: "none"), _access.Token(alg: "HS256"), _access.Token(kid: "two"), _access.Token(email: ""),
        };
        var tokens = Tokens();
        foreach (var token in bad)
        {
            Assert.Null(await tokens.Email(token));
        }
    }

    [Fact]
    public async Task Nothing_is_let_in_when_the_keys_cannot_be_had()
    {
        _access.Down = true;
        Assert.Null(await Tokens().Email(_access.Token()));
    }

    [Fact]
    public async Task Made_up_key_ids_do_not_ask_for_the_keys_each_time()
    {
        var tokens = Tokens();
        for (var i = 0; i < 20; i++)
        {
            await tokens.Email(_access.Token(kid: "made-up-" + i));
        }

        Assert.Equal(1, _access.Fetches);
        _now += TimeSpan.FromMinutes(2);
        await tokens.Email(_access.Token(kid: "later"));
        Assert.Equal(2, _access.Fetches);
        Assert.Equal("tester@example.com", await tokens.Email(_access.Token()));
    }

    [Fact]
    public void Half_a_config_says_what_is_missing()
    {
        var (config, missing) = TeamConfig.Read("""{ "domain": "game.example.com", "members": [ { "email": "a@example.com" } ] }""");

        Assert.Null(config);
        Assert.Contains("accessTeam", missing);
        Assert.Contains("audience", missing);
        Assert.Contains("tunnelPort", missing);
        Assert.Contains("name", missing);
    }

    [Fact]
    public void The_example_config_is_whole_and_names_nobody()
    {
        var text = new IdleRpg.Data.FileContentSource(Path.Combine(TestPaths.Root, "src", "IdleRpg.Web"))
            .Read("team.example.json").Text;

        var (config, missing) = TeamConfig.Read(text);

        Assert.Empty(missing);
        Assert.All(config!.Members, m => Assert.EndsWith("@example.com", m.Email));
    }
}

/// <summary>The web started in team mode on ports of its own, with the data copied aside.</summary>
public sealed class TeamSite : IAsyncLifetime
{
    public const string Domain = "game.example.com";

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "team-" + Guid.NewGuid().ToString("N"));

    internal FakeAccess Access { get; } = new();

    public WebApplication App { get; private set; } = null!;

    public int Owner { get; } = Free();

    public int Tunnel { get; } = Free();

    public HttpClient Http { get; } = new();

    public async Task InitializeAsync()
    {
        foreach (var file in Directory.GetFiles(TestPaths.GameData, "*", SearchOption.AllDirectories))
        {
            var to = Path.Combine(_folder, "data", Path.GetRelativePath(TestPaths.GameData, file));
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(file, to);
        }

        File.WriteAllText(Path.Combine(_folder, "team.json"), JsonSerializer.Serialize(new
        {
            domain = Domain,
            accessTeam = FakeAccess.Issuer,
            audience = FakeAccess.Audience,
            tunnelPort = Tunnel,
            members = new[]
            {
                new { email = "owner@example.com", name = "Owner", role = "owner" },
                new { email = "gm@example.com", name = "Gm", role = "gm" },
                new { email = "tester@example.com", name = "Tester", role = "tester" },
            },
        }));
        var app = WebSite.Build(
            new[]
            {
                "--gm", "--content", Path.Combine(_folder, "data", "content", "stages"),
                "--team", Path.Combine(_folder, "team.json"), "--port", Owner.ToString(),
                "--contentRoot", Path.Combine(TestPaths.Root, "src", "IdleRpg.Web"), "--environment", "Production",
            },
            new AccessTokens(FakeAccess.Issuer, FakeAccess.Audience, Access.Certs), out var error);
        App = app ?? throw new InvalidOperationException(error);
        await App.StartAsync();
    }

    public async Task DisposeAsync()
    {
        await App.DisposeAsync();
        Http.Dispose();
        Access.Dispose();
        Directory.Delete(_folder, true);
    }

    public Task<HttpResponseMessage> Send(
        HttpMethod method, string path, int port, string? token = null, string? host = null, string? body = null,
        params (string Name, string Value)[] headers)
    {
        var request = new HttpRequestMessage(method, $"http://127.0.0.1:{port}{path}");
        request.Headers.Host = host ?? (port == Tunnel ? Domain : $"localhost:{port}");
        if (token != null)
        {
            request.Headers.Add(AccessTokens.Header, token);
        }

        foreach (var (name, value) in headers)
        {
            request.Headers.Add(name, value);
        }

        if (body != null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }

        return Http.SendAsync(request);
    }

    private static int Free()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }
}

public sealed class TeamSiteTests : IClassFixture<TeamSite>
{
    // Every route that is not a read, and the least role it takes. A new one has to be written here.
    private static readonly Dictionary<string, Role> Routes = new(StringComparer.Ordinal)
    {
        ["POST /api/battle"] = Role.Tester,
        ["POST /api/editor/check"] = Role.Tester,
        ["POST /api/items/preview"] = Role.Tester,
        ["POST /api/items/wearable"] = Role.Tester,
        ["POST /api/gm/preview"] = Role.Tester,
        ["POST /api/gm/arrange"] = Role.Tester,
        ["POST /api/gm/play"] = Role.Tester,
        ["PUT /api/gm/encounters/{id}"] = Role.Gm,
        ["DELETE /api/gm/encounters/{id}"] = Role.Owner,
        ["PUT /api/gm/route"] = Role.Gm,
        ["PUT /api/gm/campaigns/{id}"] = Role.Gm,
        ["DELETE /api/gm/campaigns/{id}"] = Role.Owner,
        ["POST /api/workshop/check"] = Role.Tester,
        ["PUT /api/workshop/drafts"] = Role.Tester,
        ["DELETE /api/workshop/drafts/{id}"] = Role.Tester,
        ["POST /api/workshop/publish"] = Role.Gm,
        ["POST /api/workshop/retire/{id}"] = Role.Owner,
        ["POST /api/workshop/revert/{id}"] = Role.Owner,
        ["POST /api/workshop/try"] = Role.Tester,
    };

    private readonly TeamSite _site;

    public TeamSiteTests(TeamSite site) => _site = site;

    private IEnumerable<(string Method, string Pattern, RoleNeeded? Needed)> Writing() =>
        from endpoint in ((IEndpointRouteBuilder)_site.App).DataSources.SelectMany(d => d.Endpoints).OfType<RouteEndpoint>()
        from method in endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? new[] { "ANY" }
        where method is not ("GET" or "HEAD" or "OPTIONS")
        select (method, endpoint.RoutePattern.RawText!, endpoint.Metadata.GetMetadata<RoleNeeded>());

    [Fact]
    public void Every_route_that_writes_has_the_role_written_here() =>
        Assert.Equal(
            Routes.Select(r => $"{r.Key} {r.Value}").Order(StringComparer.Ordinal),
            Writing().Select(w => $"{w.Method} {w.Pattern} {w.Needed?.Role}").Order(StringComparer.Ordinal));

    [Theory]
    [InlineData("tester@example.com", Role.Tester)]
    [InlineData("gm@example.com", Role.Gm)]
    [InlineData("owner@example.com", Role.Owner)]
    public async Task Each_role_is_let_through_exactly_where_it_should_be(string email, Role role)
    {
        foreach (var (route, needed) in Routes)
        {
            var parts = route.Split(' ');
            // No X-GM: nothing is written, whatever the role.
            var response = await _site.Send(
                new HttpMethod(parts[0]), parts[1].Replace("{id}", "none") + "?revision=x", _site.Tunnel,
                _site.Access.Token(email), body: parts[0] == "DELETE" ? null : "{}");
            var said = await response.Content.ReadAsStringAsync();

            var refused = response.StatusCode == HttpStatusCode.Forbidden && said.Contains("สิทธิ์", StringComparison.Ordinal);
            Assert.True(refused == role < needed, $"{route} as {role}: {(int)response.StatusCode} {said}");
        }
    }

    [Theory]
    [InlineData("/index.html")]
    [InlineData("/style.css")]
    [InlineData("/api/me")]
    [InlineData("/api/items")]
    public async Task The_tunnel_port_takes_nothing_without_a_token(string path)
    {
        foreach (var host in new[] { TeamSite.Domain, $"localhost:{_site.Tunnel}" })
        {
            var response = await _site.Send(
                HttpMethod.Get, path, _site.Tunnel, host: host,
                headers: ("Cf-Access-Authenticated-User-Email", "owner@example.com"));
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        var let = await _site.Send(HttpMethod.Get, path, _site.Tunnel, _site.Access.Token());
        Assert.Equal(HttpStatusCode.OK, let.StatusCode);
    }

    [Fact]
    public async Task Someone_not_listed_is_told_whom_to_ask()
    {
        var response = await _site.Send(
            HttpMethod.Get, "/api/me", _site.Tunnel, _site.Access.Token("stranger@example.com"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task The_owners_port_needs_no_login_and_takes_nothing_from_the_tunnel()
    {
        var own = await _site.Send(HttpMethod.Get, "/api/me", _site.Owner);
        Assert.Equal(HttpStatusCode.OK, own.StatusCode);
        Assert.Contains("\"owner\"", await own.Content.ReadAsStringAsync());

        var named = await _site.Send(HttpMethod.Get, "/api/me", _site.Owner, host: TeamSite.Domain);
        Assert.Equal(HttpStatusCode.Forbidden, named.StatusCode);
        var carried = await _site.Send(HttpMethod.Get, "/api/me", _site.Owner, _site.Access.Token("owner@example.com"));
        Assert.Equal(HttpStatusCode.Forbidden, carried.StatusCode);
    }

    [Theory]
    [InlineData("https://game.example.com", "1", HttpStatusCode.OK)]
    [InlineData("http://game.example.com", "1", HttpStatusCode.Forbidden)]
    [InlineData("https://other.example.com", "1", HttpStatusCode.Forbidden)]
    [InlineData("https://game.example.com", "0", HttpStatusCode.Forbidden)]
    public async Task A_write_through_the_tunnel_has_to_come_from_this_sites_own_page(
        string origin, string header, HttpStatusCode expected)
    {
        var id = "none-" + Guid.NewGuid().ToString("N");
        var response = await _site.Send(
            HttpMethod.Delete, $"/api/workshop/drafts/{id}?revision=", _site.Tunnel, _site.Access.Token(),
            headers: new[] { ("Origin", origin), (GmGuard.Header, header) });

        Assert.Equal(expected == HttpStatusCode.Forbidden, response.StatusCode == HttpStatusCode.Forbidden);
    }

    [Fact]
    public void Half_set_up_the_web_does_not_start()
    {
        var app = WebSite.Build(new[] { "--team", Path.Combine(TestPaths.Root, "no-such.json") }, null, out var error);

        Assert.Null(app);
        Assert.Contains("no-such.json", error);
    }
}
