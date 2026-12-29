using IdleRpg.Data;

namespace IdleRpg.Tests;

/// <summary>The format of a saved build and the version of the game data (task 34).</summary>
public sealed class VersionTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("version").FullName;

    public void Dispose() => Directory.Delete(_directory, true);

    private const string Old = """{"name":"a","classHistory":["Fighter"],"skills":[],"loadout":[]}""";

    [Fact]
    public void A_build_with_no_number_is_the_first_format_and_is_written_with_one()
    {
        var written = BuildJson.Write(BuildJson.Read(Old));

        Assert.Contains("\"formatVersion\": 1", written);
        Assert.Equal("a", BuildJson.Read(written).Name);
    }

    [Theory]
    [InlineData("2", "newer game")]
    [InlineData("0", "whole number")]
    [InlineData("\"1\"", "whole number")]
    public void A_format_this_game_does_not_read_is_refused(string version, string expected)
    {
        var json = Old.Replace("{\"name\"", "{\"formatVersion\":" + version + ",\"name\"");

        var error = Assert.Throws<GameDataException>(() => BuildJson.Read(json));

        Assert.Contains(expected, error.Message);
    }

    private string Version(params (string Key, string Text)[] documents)
    {
        var folder = Path.Combine(_directory, Path.GetRandomFileName());
        foreach (var (key, text) in documents)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(folder, key))!);
            File.WriteAllText(Path.Combine(folder, key), text);
        }

        return ContentVersion.Of(new FileContentSource(folder));
    }

    private const string Table = "id,param,base,perLevel,unit\na,x,1,,flat\nb,y,2,,flat\n";

    [Fact]
    public void Layout_does_not_change_the_content_version()
    {
        var first = Version(("definitions/a.json", """{"id":"a","list":[1,2]}"""), ("balance/b.csv", Table));
        var second = Version(
            ("balance/b.csv", "id,param,base,perLevel,unit\r\nb, y, 2,,flat\r\n\r\na,x,1,,flat\r\n"),
            ("definitions/a.json", "{\r\n  \"list\": [ 1, 2 ],\r\n  \"id\": \"a\"\r\n}\r\n"),
            ("balance/CLAUDE.md", "not game data"));

        Assert.Equal(first, second);
    }

    [Theory]
    [InlineData("""{"id":"a","list":[1,3]}""", Table)]
    [InlineData("""{"id":"a","list":[2,1]}""", Table)]
    [InlineData("""{"id":"a","list":[1,2]}""", "id,param,base,perLevel,unit\na,x,1,,flat\nb,y,3,,flat\n")]
    public void Any_number_or_definition_changes_it(string definition, string table) =>
        Assert.NotEqual(
            Version(("definitions/a.json", """{"id":"a","list":[1,2]}"""), ("balance/b.csv", Table)),
            Version(("definitions/a.json", definition), ("balance/b.csv", table)));
}
