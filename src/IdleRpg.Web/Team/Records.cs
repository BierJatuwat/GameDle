using System.Globalization;
using System.Text.Json;
using IdleRpg.Data;

namespace IdleRpg.Web;

public sealed record Change(string Email, string Name, string At, string Action);

public sealed record SharedView(string Id, string By, string At, string DataVersion, JsonElement What);

public sealed record Report(
    string Id, string By, string At, string Page, string Message, string Link, string CodeVersion, string DataVersion,
    string? ClosedBy, string? ClosedAt);

/// <summary>
/// What the team does beside the game's data: who changed what, shared fights and builds, reported
/// problems. It holds emails, so it is kept with the server and never in the repository.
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

    public Report Add(string page, string message, string link, Who who, string dataVersion)
    {
        var report = new Report(
            Guid.NewGuid().ToString("N"), who.Name, Now, page, message, link, CodeVersion, dataVersion, null, null);
        lock (_writing)
        {
            Put("reports/" + report.Id + ".json", report);
        }

        return report;
    }

    /// <summary>Open ones first, then the newest.</summary>
    public IReadOnlyList<Report> Reports() => _store.Keys("reports").Select(Get<Report>).OfType<Report>()
        .OrderBy(r => r.ClosedAt != null).ThenByDescending(r => r.At, StringComparer.Ordinal).ToList();

    public bool Close(string id, Who who)
    {
        lock (_writing)
        {
            if (Key("reports", id) is not { } key || Get<Report>(key) is not { } report)
            {
                return false;
            }

            Put(key, report with { ClosedBy = who.Name, ClosedAt = Now });
            return true;
        }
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
