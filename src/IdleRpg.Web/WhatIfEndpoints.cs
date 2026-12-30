using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Web;

/// <summary>Ids are saved drafts, Drafts are drafts as the item page holds them. Base is a finished search.</summary>
public sealed record WhatIfRequest(string? Size, List<ItemDraft>? Drafts, List<string>? Ids, string? Base);

public sealed record WhatIfFightRequest(string Name, int Stage, string? Preset, long Seed);

/// <summary>
/// Asking what drafted items would do (task 46). The simulator works it out in the queue of the search runs; a
/// draft is only ever read, never published.
/// </summary>
public static class WhatIfEndpoints
{
    public const string Quick = "quick";
    public const string Full = "full";

    // So many of one person's checks in an hour. They guard the machine; they are not game numbers.
    public const int QuickPerHour = 10;
    public const int FullPerHour = 3;

    private const int MostDrafts = 5;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>The same item written the same way gives the same text, whatever order it came in.</summary>
    public static string Hash(ItemDraft draft)
    {
        static JsonNode? Sorted(JsonNode? node) => node switch
        {
            JsonObject o => new JsonObject(o.OrderBy(p => p.Key, StringComparer.Ordinal)
                .Select(p => KeyValuePair.Create(p.Key, Sorted(p.Value)))),
            JsonArray a => new JsonArray(a.Select(Sorted).ToArray()),
            _ => node?.DeepClone(),
        };
        var numbers = draft.Numbers.OrderBy(n => n.Id, StringComparer.Ordinal)
            .ThenBy(n => n.Param, StringComparer.Ordinal);
        var text = Sorted(draft.Definition)!.ToJsonString() + JsonSerializer.Serialize(numbers, Json);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)))
            .ToLowerInvariant()[..12];
    }

    private static Role Least(string size) => size == Quick ? Role.Tester : Role.Gm;

    public static void MapWhatIf(
        this WebApplication app, BalanceRuns runs, LiveGame live, Records records,
        Func<RouteHandlerBuilder, RouteHandlerBuilder> guarded)
    {
        var loaded = new ConcurrentDictionary<string, GameData>(StringComparer.Ordinal);

        // An item as it is saved now: its draft, or else what is in the game.
        ItemDraft? Current(string id) =>
            live.Items.Draft(id)?.Item ?? live.Items.Live().FirstOrDefault(i => TextItemStore.Id(i) == id);

        string? Summary(BalanceRun run)
        {
            if (runs.WhatIfFileOf(run.Id) is not { } path)
            {
                return null;
            }

            try
            {
                using var result = JsonDocument.Parse(new FileContentSource(Path.GetDirectoryName(path)!)
                    .Read(Path.GetFileName(path)).Text);
                return result.RootElement.GetProperty("summary").GetString();
            }
            catch (Exception e) when (e is JsonException or KeyNotFoundException or ContentUnreadableException)
            {
                return null;
            }
        }

        object View(BalanceRun run, Who who) => new
        {
            run.Id, run.Size, run.By, run.At, run.Status, run.Message, run.Progress, run.Base, run.Items,
            position = runs.Position(run.Id),
            summary = Summary(run),
            // The draft was changed after it was asked about.
            outdated = run.Items.Any(i => Current(i.Id) is { } now && Hash(now) != i.Hash),
            stale = run.DataVersion != live.Now.Battles.ContentVersion,
            mayCancel = run.Status is RunStatus.Queued or RunStatus.Running
                && (who.Role >= Role.Owner || who.Email == run.ByEmail),
        };

        IEnumerable<BalanceRun> Checks() => runs.List().Where(r => r.Kind == RunKind.WhatIf);

        app.MapGet("/api/balance/whatif", (HttpContext context) =>
        {
            var who = context.Who();
            return new
            {
                full = who.Role >= Least(Full),
                drafts = live.Items.Drafts().Select(d => new { id = TextItemStore.Id(d.Item), name = d.Item.Definition["name"]?.ToString(), d.By, d.At }),
                bases = runs.List().Where(r => r.Kind == RunKind.Search && r.Status == RunStatus.Done)
                    .Select(r => new { r.Id, r.Size, r.At, stale = r.DataVersion != live.Now.Battles.ContentVersion }),
                checks = Checks().Select(r => View(r, who)),
            };
        }).Needs(Role.Tester);

        app.MapPost("/api/balance/whatif", (WhatIfRequest body, HttpContext context) =>
        {
            var who = context.Who();
            if (body.Size is not (Quick or Full))
            {
                return Refuse(StatusCodes.Status400BadRequest, "ขนาดต้องเป็น quick หรือ full");
            }

            if (who.Role < Least(body.Size))
            {
                return Refuse(StatusCodes.Status403Forbidden, "แบบเต็มต้องมีสิทธิ์ gm");
            }

            var drafts = (body.Drafts ?? new List<ItemDraft>()).ToList();
            foreach (var id in body.Ids ?? new List<string>())
            {
                if (live.Items.Draft(id) is not { } saved)
                {
                    return Refuse(StatusCodes.Status404NotFound, $"ไม่พบร่าง {id}");
                }

                drafts.Add(saved.Item);
            }

            if (drafts.Count is < 1 or > MostDrafts || drafts.Any(d => d?.Definition is null || d.Numbers is null))
            {
                return Refuse(StatusCodes.Status400BadRequest, $"เลือกร่าง 1–{MostDrafts} ชิ้น");
            }

            var hourAgo = DateTimeOffset.Now.AddHours(-1);
            var limit = body.Size == Quick ? QuickPerHour : FullPerHour;
            if (who.Role < Role.Owner && Checks().Count(r => r.ByEmail == who.Email && r.Size == body.Size
                && DateTimeOffset.TryParse(r.At, CultureInfo.InvariantCulture, out var at) && at > hourAgo) >= limit)
            {
                return Refuse(StatusCodes.Status429TooManyRequests, $"เช็กได้ {limit} ครั้งต่อชั่วโมง รอสักครู่");
            }

            // Loaded here as the game would load it, so that a bad draft says why before it is queued.
            try
            {
                GameData.Load(new ItemDraftContent(live.Content, drafts));
            }
            catch (GameDataException e)
            {
                return Refuse(StatusCodes.Status422UnprocessableEntity, string.Join("\n", e.Errors));
            }

            var version = live.Now.Battles.ContentVersion;
            var searches = runs.List().Where(r => r.Kind == RunKind.Search && r.Status == RunStatus.Done).ToList();
            var from = body.Base is { Length: > 0 } named
                ? searches.FirstOrDefault(r => r.Id == named)
                : searches.FirstOrDefault(r => r.DataVersion == version) ?? searches.FirstOrDefault();
            if (from is null)
            {
                return Refuse(StatusCodes.Status409Conflict, "ยังไม่มีผลค้นหาให้เทียบ สั่งรันค้นหาที่แท็บ \"สั่งรัน\" ก่อน");
            }

            var items = drafts.Select(d => new TriedItem(
                TextItemStore.Id(d), d.Definition["name"]?.ToString() ?? TextItemStore.Id(d), Hash(d))).ToList();
            var run = runs.AddWhatIf(
                body.Size, JsonSerializer.Serialize(drafts, Json), items, from.Id, who.Name, who.Email,
                DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture),
                live.DataFolder, version, out var problem);
            if (run is null)
            {
                return Refuse(StatusCodes.Status409Conflict, problem!);
            }

            records.Changed("balance", run.Id, who, $"whatif {run.Size} {string.Join(' ', items.Select(i => i.Id))}");
            return Results.Ok(View(run, who));
        }).Needs(Role.Tester);

        // The latest check of the item on the page, and whether the page has moved on since.
        app.MapPost("/api/balance/whatif/latest", (ItemDraft body, HttpContext context) =>
        {
            var id = TextItemStore.Id(body);
            var run = Checks().FirstOrDefault(r => r.Items.Any(i => i.Id == id) && r.Status != RunStatus.Cancelled);
            return Results.Ok(new
            {
                run = run is null ? null : View(run, context.Who()),
                outdated = run is not null && run.Items.First(i => i.Id == id).Hash != Hash(body),
            });
        }).Needs(Role.Tester);

        app.MapGet("/api/balance/whatif/{id}", (string id) =>
            runs.WhatIfFileOf(id) is { } path ? Results.File(path, "application/json") : Missing()).Needs(Role.Tester);

        app.MapGet("/api/balance/whatif/{id}/builds/{name}", (string id, string name) =>
            runs.WhatIfBuildOf(id, name) is { } text ? Results.Text(text, "application/json") : Missing()).Needs(Role.Tester);

        app.MapPost("/api/balance/whatif/{id}/cancel", (string id, HttpContext context) =>
        {
            var who = context.Who();
            if (runs.Get(id) is not { Kind: RunKind.WhatIf } run)
            {
                return Missing();
            }

            // A tester may stop a check of their own.
            if (who.Role < Role.Owner && who.Email != run.ByEmail)
            {
                return Refuse(StatusCodes.Status403Forbidden, "ยกเลิกงานของคนอื่นต้องมีสิทธิ์ owner");
            }

            return runs.Cancel(id)
                ? Results.Ok(new { })
                : Refuse(StatusCodes.Status409Conflict, "งานนี้ไม่ได้รันหรือรอคิวอยู่");
        }).Needs(Role.Tester);

        // A fight of one of its builds, in the data it was asked with and the drafts over it.
        guarded(app.MapPost("/api/balance/whatif/{id}/fight", (string id, WhatIfFightRequest body) =>
        {
            if (runs.AskedWith(id) is not { } asked || runs.WhatIfBuildOf(id, body.Name) is not { } text)
            {
                return Missing();
            }

            var data = loaded.GetOrAdd(id, _ => GameData.Load(new ItemDraftContent(
                new FileContentSource(asked.Data),
                JsonSerializer.Deserialize<List<ItemDraft>>(asked.Drafts, Json)!)));
            using var build = JsonDocument.Parse(text);
            var battles = new BattleService(data, live.Builds(live.Content));
            return battles.Run(
                new BattleRequest(null, body.Stage, body.Preset, body.Seed, build.RootElement.Clone()), out var problem)
                is { } response
                ? Results.Ok(response)
                : Refuse(StatusCodes.Status400BadRequest, problem!);
        }).Needs(Role.Tester));
    }

    private static IResult Missing() => Results.NotFound(new { error = "ไม่พบรอบนี้" });

    private static IResult Refuse(int status, string why) => Results.Json(new { error = why }, statusCode: status);
}
