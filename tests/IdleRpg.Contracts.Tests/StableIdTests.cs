using IdleRpg.Data;

namespace IdleRpg.Tests;

/// <summary>An id that was once in the game is never lost or given to something else (task 34).</summary>
public sealed class StableIdTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("ids").FullName;

    private readonly FileContentStore _store;

    public StableIdTests()
    {
        _store = new FileContentStore(_directory);
        var shipped = new FileContentSource(TestPaths.GameData);
        foreach (var key in shipped.Keys(""))
        {
            var target = Path.Combine(_directory, key);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(Path.Combine(TestPaths.GameData, key), target);
        }
    }

    public void Dispose() => Directory.Delete(_directory, true);

    private void Put(string key, string text) =>
        _store.Apply(new[] { new ContentChange(key, text, _store.Revision(key)) });

    private void Retire(params RetiredId[] ids) => Put(StableIds.RetiredKey, StableIds.WriteRetired(ids));

    private List<string> Problems() => StableIds.Check(_store).Select(e => e.ToString()).ToList();

    private void AddToLock(string line) => Put(StableIds.LockKey, _store.Read(StableIds.LockKey).Text + line + "\n");

    [Fact]
    public void The_shipped_ids_are_all_locked_and_none_is_lost() =>
        Assert.Empty(StableIds.Check(new FileContentSource(TestPaths.GameData)));

    [Fact]
    public void A_new_id_names_the_command_that_locks_it()
    {
        // A checkout on Windows may end the lines with CRLF.
        var lines = _store.Read(StableIds.LockKey).Text.ReplaceLineEndings("\n").Split('\n').Where(l => l != "enemy grunt");
        Put(StableIds.LockKey, string.Join('\n', lines));

        Assert.Contains(StableIds.Command, Assert.Single(Problems()));

        Put(StableIds.LockKey, StableIds.Lock(_store));
        Assert.Empty(Problems());
    }

    [Fact]
    public void An_id_that_disappears_must_be_retired()
    {
        AddToLock("enemy gone-one");

        Assert.Contains("gone-one", Assert.Single(Problems()));

        Retire(new RetiredId("enemy", "gone-one", "test", "grunt"));
        Assert.Empty(Problems());
    }

    [Fact]
    public void A_retired_id_cannot_be_used_again()
    {
        Retire(new RetiredId("enemy", "grunt", "test"));

        Assert.Contains(Problems(), p => p.Contains("cannot be used again"));
    }

    [Theory]
    [InlineData("nothing", null, "does not exist")]
    [InlineData("b", null, "does not exist")]
    [InlineData("b", "a", "circle")]
    public void A_replacement_must_lead_to_something(string first, string? second, string expected)
    {
        Retire(new RetiredId("enemy", "a", "test", first), new RetiredId("enemy", "b", "test", second));

        Assert.Contains(Problems(), p => p.Contains(expected));
    }
}
