using IdleRpg.Data;

namespace IdleRpg.Tests;

/// <summary>What the tables do with data that is new or wrong (task 34).</summary>
public sealed class TableConverterTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("tables").FullName;

    private readonly FileContentSource _source;

    public TableConverterTests()
    {
        foreach (var key in new FileContentSource(TestPaths.GameData).Keys(""))
        {
            var target = Path.Combine(_directory, key);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(Path.Combine(TestPaths.GameData, key), target);
        }

        _source = new FileContentSource(_directory);
    }

    public void Dispose() => Directory.Delete(_directory, true);

    private void Change(string key, Func<string, string> change)
    {
        var path = Path.Combine(_directory, key);
        var before = File.ReadAllText(path);
        var after = change(before);
        Assert.NotEqual(before, after);
        File.WriteAllText(path, after);
    }

    // The plan's SQL has every table and column the converter fills.
    [Fact]
    public void The_database_plan_has_every_table_and_column()
    {
        var plan = File.ReadAllText(Path.Combine(TestPaths.Root, "docs", "shared", "11-database-plan.md"))
            .Replace("\r\n", "\n");

        foreach (var table in TableConverter.Convert(_source).All)
        {
            var at = plan.IndexOf($"CREATE TABLE {table.Name} (", StringComparison.Ordinal);
            Assert.True(at >= 0, table.Name);
            var sql = plan[at..plan.IndexOf("\n);", at, StringComparison.Ordinal)];
            Assert.All(table.Columns, c => Assert.Contains($"\n    {c.Name} {c.Type.ToString().ToLowerInvariant()}", sql));
        }
    }

    [Theory]
    [InlineData("definitions/items/gems.json", "[]")]
    [InlineData("definitions/pets/pets.json", "{}")]
    [InlineData("balance/notes.txt", "x")]
    public void A_kind_of_data_with_no_table_is_an_error(string key, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(_directory, key))!);
        File.WriteAllText(Path.Combine(_directory, key), text);

        var error = Assert.Throws<GameDataException>(() => TableConverter.Convert(_source));

        Assert.Contains("no table takes", error.Message);
    }

    [Theory]
    // Caught by the loader, after the tables.
    [InlineData("balance/items/items.csv", "base.pAtk", "base.nothing")]
    [InlineData("definitions/items/items.json", "\"kind\": \"common\"", "\"kind\": \"nothing\"")]
    // Cannot be written as columns, so caught on the way in.
    [InlineData("balance/character/stats.csv", ",flat", "x,flat")]
    [InlineData("definitions/items/items.json", "[", "[[")]
    public void Wrong_data_gives_the_same_error_through_the_tables(string key, string from, string to)
    {
        Change(key, text =>
        {
            var at = text.IndexOf(from, StringComparison.Ordinal);
            return text[..at] + to + text[(at + from.Length)..];
        });

        var direct = Assert.Throws<GameDataException>(() => GameData.Load(_source));
        var through = Assert.Throws<GameDataException>(
            () => GameData.Load(new TableContentSource(TableConverter.Convert(_source))));

        // The converter stops at the document it cannot take; what it says is what the loader says of it.
        var said = direct.Errors.Select(e => e.ToString()).ToList();
        Assert.NotEmpty(through.Errors);
        Assert.All(through.Errors, e => Assert.Contains(e.ToString(), said));
    }
}
