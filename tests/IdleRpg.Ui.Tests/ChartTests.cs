using System.Net;
using System.Text.Json;

namespace IdleRpg.Tests;

/// <summary>Task 48: the graphs the team keeps, and who may delete which.</summary>
public sealed class ChartTests : IClassFixture<TeamSite>
{
    private readonly TeamSite _site;

    public ChartTests(TeamSite site) => _site = site;

    private async Task<(HttpStatusCode Status, JsonElement Said)> Send(
        HttpMethod method, string path, string email, object? body = null)
    {
        var headers = method == HttpMethod.Get
            ? Array.Empty<(string, string)>()
            : new[] { ("Origin", "https://" + TeamSite.Domain) };
        var response = await _site.Send(
            method, path, _site.Tunnel, _site.Access.Token(email), body: body is null ? null : JsonSerializer.Serialize(body),
            headers: headers);
        var text = await response.Content.ReadAsStringAsync();
        return (response.StatusCode, text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone());
    }

    private async Task<string> Save(string email, string name)
    {
        var (status, said) = await Send(
            HttpMethod.Post, "/api/balance/charts", email, new { name, query = "v=stage&split=line&run=a" });
        Assert.Equal(HttpStatusCode.OK, status);
        return said.GetProperty("id").GetString()!;
    }

    private async Task<Dictionary<string, JsonElement>> Listed(string email) =>
        (await Send(HttpMethod.Get, "/api/balance/charts", email)).Said.EnumerateArray()
            .ToDictionary(c => c.GetProperty("id").GetString()!);

    [Fact]
    public async Task A_saved_graph_is_seen_by_the_team_and_deleted_by_its_maker_or_the_owner()
    {
        var mine = await Save("tester@example.com", "ของ tester");
        var theirs = await Save("gm@example.com", "ของ gm");

        var seen = await Listed("tester@example.com");
        Assert.Equal("ของ gm", seen[theirs].GetProperty("name").GetString());
        Assert.Equal("v=stage&split=line&run=a", seen[theirs].GetProperty("query").GetString());
        Assert.True(seen[mine].GetProperty("mayDelete").GetBoolean());
        Assert.False(seen[theirs].GetProperty("mayDelete").GetBoolean());
        // Who made it is said by name only.
        Assert.DoesNotContain("@", seen[theirs].GetRawText());

        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Delete, $"/api/balance/charts/{theirs}", "tester@example.com")).Status);
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Delete, $"/api/balance/charts/{mine}", "tester@example.com")).Status);
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Delete, $"/api/balance/charts/{theirs}", "owner@example.com")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Delete, $"/api/balance/charts/{theirs}", "owner@example.com")).Status);
        var after = await Listed("owner@example.com");
        Assert.DoesNotContain(mine, after.Keys);
        Assert.DoesNotContain(theirs, after.Keys);
    }

    [Theory]
    [InlineData("", "v=stage")]
    [InlineData("name", "")]
    [InlineData("a name far longer than sixty characters is not kept, because a list holds it", "v=stage")]
    public async Task A_graph_without_a_proper_name_or_choice_is_refused(string name, string query)
    {
        var (status, _) = await Send(HttpMethod.Post, "/api/balance/charts", "tester@example.com", new { name, query });

        Assert.Equal(HttpStatusCode.BadRequest, status);
    }
}
