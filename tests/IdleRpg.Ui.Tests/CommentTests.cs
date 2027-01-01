using System.Text.Json;
using IdleRpg.Data;
using IdleRpg.Web;

namespace IdleRpg.Tests;

public sealed class CommentTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("comments").FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    [Fact]
    public void Old_reports_become_comments_once_and_nothing_is_lost()
    {
        var store = new FileContentStore(_folder);
        var longLine = new string('ก', 200);
        var old = new[]
        {
            new Report("open1", "A", "2026-01-01 10:00:00 +07:00", "index.html", "first line\nsecond <b>", "index.html?share=1", "c", "d", null, null),
            new Report("shut1", "B", "2026-01-02 10:00:00 +07:00", "gm.html", longLine, "gm.html", "c", "d", "G", "2026-01-03 10:00:00 +07:00"),
        };
        store.Apply(old.Select(r => new ContentChange(
            $"reports/{r.Id}.json", JsonSerializer.Serialize(r, new JsonSerializerOptions(JsonSerializerDefaults.Web)),
            store.Revision($"reports/{r.Id}.json"))).ToArray());
        var records = new Records(store);

        Assert.Equal(2, records.MoveReports());
        Assert.Equal(0, records.MoveReports());

        var comments = records.Comments().ToDictionary(c => c.Id, StringComparer.Ordinal);
        Assert.Equal("first line", comments["open1"].Title);
        Assert.Equal("second <b>\n\nลิงก์: index.html?share=1", comments["open1"].Detail);
        Assert.Equal(CommentStatus.New, comments["open1"].Status);
        Assert.Equal("A", comments["open1"].By);
        Assert.Equal(Records.LongestTitle, comments["shut1"].Title.Length);
        Assert.Equal(longLine + "\n\nลิงก์: gm.html", comments["shut1"].Detail);
        Assert.Equal(CommentStatus.Done, comments["shut1"].Status);
        Assert.Equal("G", comments["shut1"].StatusBy);
        Assert.Equal(2, store.Keys("reports").Count());
    }
}
