using System.IO.Compression;
using System.Text;
using IdleRpg.Data;
using IdleRpg.Sim;
using IdleRpg.Web;

namespace IdleRpg.Tests;

public class LabTests
{
    private static readonly GameData Data = GameData.Load(TestPaths.Data);

    private static readonly NamedBuild Fighter = BuildFile.Load(
        Path.Combine(TestPaths.Data, "definitions", "character", "builds", "test-builds.json"))[0];

    private static string Code(byte[] bytes)
    {
        using var packed = new MemoryStream();
        using (var deflate = new DeflateStream(packed, CompressionLevel.SmallestSize, true))
        {
            deflate.Write(bytes, 0, bytes.Length);
        }

        return BuildCode.Prefix + Convert.ToBase64String(packed.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_')
            + "." + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes), 0, 4).ToLowerInvariant();
    }

    [Theory]
    [InlineData("{\"name\":\"ก ข \\u2603\",  \"spaces\": [1,2] }")]
    [InlineData("{}")]
    public void A_code_gives_back_the_very_text_it_was_made_of(string text)
    {
        var code = BuildCode.Make(text)!;

        Assert.StartsWith(BuildCode.Prefix, code);
        Assert.Matches("^HX1\\.[A-Za-z0-9_-]+\\.[0-9a-f]{8}$", code);
        Assert.Equal(text, BuildCode.Read(code, out var problem));
        Assert.Null(problem);
    }

    [Fact]
    public void A_real_build_goes_into_a_code_and_comes_out_the_same()
    {
        var text = BuildJson.Write(Fighter.Build);

        Assert.Equal(text, BuildCode.Read(BuildCode.Make(text)!, out _));
    }

    [Fact]
    public void A_broken_code_says_so_and_gives_nothing()
    {
        var code = BuildCode.Make(BuildJson.Write(Fighter.Build))!;
        var bad = new[]
        {
            "", "hello", "HX2." + code.Substring(4), code.Substring(0, code.Length / 2), code.Substring(0, code.Length - 1), BuildCode.Prefix + "!!!!",
            BuildCode.Prefix, Code(new byte[] { 0xff, 0xfe, 0x00, 0x80 }),
        };
        foreach (var one in bad)
        {
            Assert.Null(BuildCode.Read(one, out var problem));
            Assert.NotNull(problem);
        }
    }

    [Fact]
    public void A_code_is_held_to_a_size_before_and_after_unpacking()
    {
        Assert.Null(BuildCode.Read(BuildCode.Prefix + new string('A', BuildCode.LongestCode), out _));
        // Short as a code, huge once unpacked.
        var bomb = Code(Encoding.UTF8.GetBytes(new string('a', 2_000_000)));
        Assert.True(bomb.Length < BuildCode.LongestCode);
        Assert.Null(BuildCode.Read(bomb, out var problem));
        Assert.Contains("ใหญ่เกิน", problem);
        Assert.Null(BuildCode.Make(new string('a', BuildCode.LargestBuild + 1)));
    }

    [Theory]
    [InlineData(null, null, 0)]
    [InlineData("swarm", "grunt", 1)]
    [InlineData("horde", null, 0)]
    [InlineData(null, "dragon", 1)]
    [InlineData(null, "grunt", 0)]
    [InlineData(null, "grunt", 61)]
    public void A_group_that_cannot_be_fought_is_refused(string? preset, string? enemy, int count) =>
        Assert.NotNull(Lab.Check(Data, new LabGroup(preset, enemy is null ? null : new[] { new LabEnemy(enemy, count) })));

    [Fact]
    public void Two_entries_together_stay_within_the_most() =>
        Assert.NotNull(Lab.Check(Data, new LabGroup(null, new[] { new LabEnemy("grunt", 40), new LabEnemy("grunt", 40) })));

    private static async Task<LabState> Finished(Lab lab, string id)
    {
        for (var i = 0; i < 600; i++)
        {
            var state = lab.Get("", id)!;
            if (state.Status != "running")
            {
                return state;
            }

            await Task.Delay(100);
        }

        throw new TimeoutException();
    }

    [Fact]
    public async Task A_preset_is_measured_as_the_search_measures_it_and_chosen_enemies_are_too()
    {
        var lab = new Lab();
        var groups = new[] { new LabGroup("swarm", null), new LabGroup(null, new[] { new LabEnemy("grunt", 2) }) };

        var started = lab.Start("", Data, Fighter.Build, groups, 5, 1, out var problem)!;
        Assert.Null(problem);
        var done = await Finished(lab, started.Id);

        Assert.Equal("done", done.Status);
        Assert.Equal(new[] { "swarm", Lab.Custom }, done.Rows.Select(r => r.Group));
        var scorer = new BuildScorer(Data);
        var direct = scorer.Measure(new BalanceOptions(1, 1, 5, 1), scorer.Party(Fighter.Build), "swarm");
        Assert.Equal(direct.Stage, done.Rows[0].Stage);
        Assert.Equal(direct.ClearMs, done.Rows[0].ClearMs);
        Assert.True(done.Rows[1].Stage > 0);
    }

    [Fact]
    public async Task One_person_has_one_job_at_a_time_and_may_cancel_it()
    {
        var lab = new Lab();
        var many = Enumerable.Repeat(new LabGroup("swarm", null), 20).ToList();

        var first = lab.Start("", Data, Fighter.Build, many, 200, 1, out _)!;
        Assert.Null(lab.Start("", Data, Fighter.Build, many, 5, 1, out var problem));
        Assert.NotNull(problem);
        Assert.Null(lab.Get("somebody@example.com", first.Id));
        Assert.False(lab.Cancel("somebody@example.com", first.Id));

        Assert.True(lab.Cancel("", first.Id));
        Assert.Equal("cancelled", (await Finished(lab, first.Id)).Status);
        var next = lab.Start("", Data, Fighter.Build, new[] { new LabGroup("swarm", null) }, 1, 1, out _)!;
        Assert.Equal("done", (await Finished(lab, next.Id)).Status);
    }

    [Fact]
    public void Two_ways_of_writing_one_build_make_one_code()
    {
        var pretty = BuildJson.Write(Fighter.Build);
        var tight = System.Text.Json.Nodes.JsonNode.Parse(pretty)!.ToJsonString();

        Assert.NotEqual(pretty, tight);
        Assert.Equal(
            BuildCode.Make(BuildJson.Write(BuildJson.Read(pretty))), BuildCode.Make(BuildJson.Write(BuildJson.Read(tight))));
    }
}
