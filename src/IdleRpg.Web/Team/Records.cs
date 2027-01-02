using System.Globalization;
using System.Text.Json;
using IdleRpg.Data;

namespace IdleRpg.Web;

public sealed record Change(string Email, string Name, string At, string Action);

public sealed record SharedView(string Id, string By, string At, string DataVersion, JsonElement What);

public sealed record Report(
    string Id, string By, string At, string Page, string Message, string Link, string CodeVersion, string DataVersion,
    string? ClosedBy, string? ClosedAt);

public enum CommentStatus { New, Doing, Done, Dropped }

/// <summary>Email says who may change the words. It stays here and is never sent to a page.</summary>
public sealed record Reply(string Id, string By, string? Email, string At, string Text, string? EditedAt);

public sealed record Comment(
    string Id, string By, string? Email, string At, string Title, string Detail, CommentStatus Status,
    string? StatusBy, string? StatusAt, string? EditedAt, string CodeVersion, string DataVersion, List<Reply> Replies);

/// <summary>
/// What the team does beside the game's data: who changed what, shared fights and builds, comments. It holds emails, so it is kept with the server and never in the repository.
/// </summary>
public sealed class Records
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private readonly IContentStore _store;
    private readonly Func<DateTimeOffset> _now;
    private readonly object _writing = new();

    public Records(IContentStore store, Func<DateTimeOffset>? now = null)
    {
        _store = store;
        _now = now ?? (() => DateTimeOffset.Now);
    }

    public static string CodeVersion { get; } =
        System.Reflection.CustomAttributeExtensions
            .GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(typeof(Records).Assembly)
            ?.InformationalVersion is { } version && version.IndexOf('+') is var at && at >= 0
            ? version.Substring(at + 1, Math.Min(12, version.Length - at - 1))
            : Environment.GetEnvironmentVariable("CODE_VERSION") ?? "unknown";

    private string Now => _now().ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture);

    public void Changed(string kind, string id, Who who, string action)
    {
        if (Key("changes", kind + "-" + id) is not { } key)
        {
            return;
        }

        lock (_writing)
        {
            var all = Get<List<Change>>(key) ?? new List<Change>();
            all.Add(new Change(who.Email, who.Name, Now, action));
            Put(key, all);
        }
    }

    public IReadOnlyList<Change> Changes(string kind, string id) =>
        (Key("changes", kind + "-" + id) is { } key ? Get<List<Change>>(key) : null) ?? new List<Change>();

    public SharedView Add(JsonElement what, Who who, string dataVersion)
    {
        var share = new SharedView(Guid.NewGuid().ToString("N"), who.Name, Now, dataVersion, what);
        lock (_writing)
        {
            Put("shares/" + share.Id + ".json", share);
        }

        return share;
    }

    public SharedView? Shared(string id) => Key("shares", id) is { } key ? Get<SharedView>(key) : null;

    public const int LongestTitle = 120;
    public const int LongestText = 4000;

    public Comment Add(string title, string detail, Who who, string dataVersion)
    {
        var comment = new Comment(
            Guid.NewGuid().ToString("N"), who.Name, who.Email, Now, title, detail, CommentStatus.New,
            null, null, null, CodeVersion, dataVersion, new List<Reply>());
        lock (_writing)
        {
            Put("comments/" + comment.Id + ".json", comment);
        }

        return comment;
    }

    /// <summary>The newest first.</summary>
    public IReadOnlyList<Comment> Comments() => _store.Keys("comments").Select(Get<Comment>).OfType<Comment>()
        .OrderByDescending(c => c.At, StringComparer.Ordinal).ThenBy(c => c.Id, StringComparer.Ordinal).ToList();

    /// <summary>
    /// Reads a comment, changes it and writes it back while nobody else writes, so that two answers sent at
    /// once are both kept. Null when there is no such comment; the change gives null to leave it as it is.
    /// </summary>
    public Comment? Change(string id, Func<Comment, string, Comment?> change)
    {
        lock (_writing)
        {
            if (Key("comments", id) is not { } key || Get<Comment>(key) is not { } comment)
            {
                return null;
            }

            if (change(comment, Now) is not { } changed)
            {
                return comment;
            }

            Put(key, changed);
            return changed;
        }
    }

    /// <summary>
    /// The problems reported before there were comments, each made into one. The old files stay where they
    /// are; one that already has its comment is left alone, so this can run at every start.
    /// </summary>
    public int MoveReports()
    {
        var moved = 0;
        lock (_writing)
        {
            foreach (var report in _store.Keys("reports").Select(Get<Report>).OfType<Report>())
            {
                if (Key("comments", report.Id) is not { } key || _store.Has(key))
                {
                    continue;
                }

                var message = report.Message.Replace("\r\n", "\n").Trim();
                var line = message.IndexOf('\n');
                var first = (line < 0 ? message : message.Substring(0, line)).Trim();
                var cut = first.Length > LongestTitle;
                // A first line too long for a title is kept whole in the detail.
                var rest = cut ? message : line < 0 ? "" : message.Substring(line + 1).Trim();
                var link = report.Link.Length == 0 ? "" : "ลิงก์: " + report.Link;
                Put(key, new Comment(
                    report.Id, report.By, null, report.At, cut ? first.Substring(0, LongestTitle) : first,
                    string.Join("\n\n", new[] { rest, link }.Where(s => s.Length > 0)),
                    report.ClosedAt == null ? CommentStatus.New : CommentStatus.Done,
                    report.ClosedBy, report.ClosedAt, null, report.CodeVersion, report.DataVersion, new List<Reply>()));
                moved++;
            }
        }

        return moved;
    }

    // An id that could not be part of a key is one that is not there.
    private static string? Key(string folder, string id) =>
        id.Length is > 0 and <= 120 && id.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '_')
            ? folder + "/" + id + ".json"
            : null;

    private T? Get<T>(string key)
        where T : class =>
        _store.Has(key) ? JsonSerializer.Deserialize<T>(_store.Read(key).Text, Options) : null;

    private void Put<T>(string key, T value) => _store.Apply(new[]
    {
        new ContentChange(key, JsonSerializer.Serialize(value, Options), _store.Revision(key)),
    });
}
