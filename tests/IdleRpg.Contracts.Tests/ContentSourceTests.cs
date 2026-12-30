using IdleRpg.Data;

namespace IdleRpg.Tests;

/// <summary>Reading and saving the data through the two interfaces (task 34).</summary>
public sealed class ContentSourceTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("content").FullName;

    private FileContentStore Store => new(_directory);

    public void Dispose() => Directory.Delete(_directory, true);

    private static ContentChange Put(string key, string text, string revision = "") => new(key, text, revision);

    [Fact]
    public void A_save_from_an_old_revision_changes_nothing_at_all()
    {
        var first = Store.Apply(new[] { Put("a.json", "1"), Put("in/b.json", "2") });
        var second = Store.Apply(new[]
        {
            Put("a.json", "changed", first.Revisions["a.json"]), Put("in/b.json", "changed", "old"),
        });

        Assert.True(first.Saved);
        Assert.Equal("in/b.json", second.Conflict);
        Assert.Equal(first.Revisions["in/b.json"], second.Revisions["in/b.json"]);
        Assert.Equal("1", Store.Read("a.json").Text);
        Assert.Equal(new[] { "a.json", "in/b.json" }, Store.Keys(""));
        Assert.Equal(new[] { "in/b.json" }, Store.Keys("in"));
    }

    [Fact]
    public void A_change_that_fails_part_way_is_undone()
    {
        var first = Store.Apply(new[] { Put("a.json", "1") });
        // A directory stands where the second document should go.
        Directory.CreateDirectory(Path.Combine(_directory, "b.json"));

        Assert.ThrowsAny<Exception>(() =>
            Store.Apply(new[] { Put("a.json", "changed", first.Revisions["a.json"]), Put("b.json", "2") }));

        Assert.Equal("1", Store.Read("a.json").Text);
        Assert.Equal(new[] { "a.json" }, Store.Keys(""));
    }

    [Theory]
    [InlineData("../a.json")]
    [InlineData("in/../../a.json")]
    [InlineData("A.json")]
    [InlineData("c:/a.json")]
    [InlineData(".hidden")]
    public void A_key_that_could_leave_the_data_is_refused(string key)
    {
        Assert.Throws<ArgumentException>(() => Store.Apply(new[] { Put(key, "1") }));
        Assert.Empty(Directory.EnumerateFileSystemEntries(_directory));
    }

    [Fact]
    public void Something_missing_says_so()
    {
        Assert.False(Store.Has("none.json"));
        Assert.Equal("", Store.Revision("none.json"));
        Assert.Throws<ContentUnreadableException>(() => Store.Read("none.json"));
    }

    // Only the file implementation touches the disk, in the loader and in the web pages' server. The one other
    // place is Web/Balance, which keeps the folders of search runs (task 45).
    [Theory]
    [InlineData("IdleRpg.Data")]
    [InlineData("IdleRpg.Web")]
    public void Nothing_else_reads_or_writes_files(string project)
    {
        var banned = new[] { "File.", "Directory.", "FileStream", "StreamWriter", "new FileInfo", "new DirectoryInfo" };
        var separator = Path.DirectorySeparatorChar;
        var code = Directory.GetFiles(Path.Combine(TestPaths.Root, "src", project), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{separator}obj{separator}") && !f.Contains($"{separator}bin{separator}"))
            .Where(f => Path.GetFileName(f) != "FileContent.cs")
            .Where(f => !f.Contains($"{separator}IdleRpg.Web{separator}Balance{separator}"));

        foreach (var file in code)
        {
            var text = File.ReadAllText(file);
            Assert.All(banned, word => Assert.False(
                System.Text.RegularExpressions.Regex.IsMatch(text, $@"(?<![A-Za-z]){System.Text.RegularExpressions.Regex.Escape(word)}"),
                $"{Path.GetFileName(file)} uses {word}"));
        }
    }

    // The interfaces say nothing of where the data is kept.
    [Fact]
    public void The_interfaces_do_not_speak_of_files()
    {
        var text = File.ReadAllText(Path.Combine(TestPaths.Root, "src", "IdleRpg.Data", "ContentSource.cs"));

        Assert.DoesNotMatch("(?i)path|file|folder|director", text);
    }
}
