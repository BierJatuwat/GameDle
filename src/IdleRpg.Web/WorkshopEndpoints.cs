using System.Text.Json;
using System.Text.Json.Nodes;
using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Web;

/// <summary>A draft to be saved or published, with the revision it was started from.</summary>
public sealed record ItemChange(JsonObject Definition, List<DraftNumber> Numbers, string? Revision, string? Note);

public sealed record RetireRequest(string Revision, string? Note);

public sealed record RevertRequest(int Entry, string Revision);

/// <summary>Build is the character without the piece; Position and Piece put the draft item on it.</summary>
public sealed record TryRequest(
    JsonObject Definition, List<DraftNumber> Numbers, JsonElement Build, string Position, PreviewPiece Piece, int Stage,
    string? Preset, long Seed);

/// <summary>The routes of the page for making items. Those that write ask what the GM page asks.</summary>
public static class WorkshopEndpoints
{
    /// <summary>The build with the tried piece on, written as a build is.</summary>
    public static JsonElement Wearing(TryRequest request)
    {
        var build = BuildJson.Read(request.Build.GetRawText());
        var equipment = build.Equipment.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        var piece = request.Piece;
        equipment[request.Position] = new ItemInstance("tried", piece.Item)
        {
            Tier = piece.Tier,
            Base = piece.Base,
            Rows = piece.Rows.Select(r => new ItemRowRoll(r.Row, r.Position)).ToList(),
        };
        using var written = JsonDocument.Parse(BuildJson.Write(build with { Equipment = equipment }));
        return written.RootElement.Clone();
    }

    public static void MapItemWorkshop(this WebApplication app, LiveGame live, bool gm, bool own, TeamConfig? team, int port, Records records,
        Func<RouteHandlerBuilder, RouteHandlerBuilder> guarded)
    {
        // One write and the reading again that follows it are not mixed with another.
        var writing = new object();

        IResult Change(HttpRequest request, string id, string action, bool reload, Func<ItemWorkshop, SaveResult> change)
        {
            var refusal = GmGuard.Refusal(gm, request, port, team)
                ?? (own ? null : "ต้องชี้ --content ไปที่ data/content/stages ของ repo จึงจะแก้ไอเทมได้");
            if (refusal is not null)
            {
                return Results.Json(new { error = refusal }, statusCode: StatusCodes.Status403Forbidden);
            }

            lock (writing)
            {
                var result = change(live.Now.Workshop);
                if (reload && result.Status == SaveStatus.Saved)
                {
                    live.Reload();
                }

                if (result.Status == SaveStatus.Saved)
                {
                    records.Changed("item", id, request.HttpContext.Who(), action);
                }

                var message = result.Status == SaveStatus.Conflict
                    ? TeamEndpoints.After(records, "item", id, result.Message)
                    : result.Message;
                return Results.Json(new { revision = result.Revision, error = message }, statusCode: result.Status switch
                {
                    SaveStatus.Saved => StatusCodes.Status200OK,
                    SaveStatus.Conflict => StatusCodes.Status409Conflict,
                    SaveStatus.Refused => StatusCodes.Status422UnprocessableEntity,
                    _ => StatusCodes.Status400BadRequest,
                });
            }
        }

        static string Id(ItemChange body) =>
            body.Definition["id"] is JsonValue value && value.TryGetValue<string>(out var id) ? id : "";

        // A name, not an address: history may be committed to a public repository.
        static string Actor(HttpRequest request) => request.HttpContext.Who().Name;

        // Drafts and history are the game master's: without GM mode the list has only what is in the game.
        app.MapGet("/api/workshop", () =>
        {
            var now = live.Now;
            return Results.Json(new
            {
                gm = gm && own,
                items = now.Workshop.List().Where(i => gm || i.Status == "live"),
                catalogue = now.Workshop.Catalogue(),
            }, Editor.Options);
        });

        app.MapGet("/api/workshop/items/{id}", (string id) =>
        {
            var item = live.Items.Live().FirstOrDefault(i => TextItemStore.Id(i) == id);
            var draft = gm ? live.Items.Draft(id) : null;
            return Results.Json(new
            {
                live = item,
                revision = live.Items.Revision(id),
                draft,
                history = gm ? live.Items.History(id) : Array.Empty<HistoryEntry>(),
            }, Editor.Options);
        });

        app.MapPost("/api/workshop/check", (ItemChange body) =>
            Results.Json(live.Now.Workshop.Check(new ItemDraft(body.Definition, body.Numbers)), Editor.Options))
            .Needs(Role.Tester);

        app.MapPut("/api/workshop/drafts", (ItemChange body, HttpRequest request) => Change(request, Id(body), "draft", false, w =>
            w.SaveDraft(new ItemDraft(body.Definition, body.Numbers), body.Revision ?? "", Actor(request))))
            .Needs(Role.Tester);

        app.MapDelete("/api/workshop/drafts/{id}", (string id, string revision, HttpRequest request) =>
            Change(request, id, "delete draft", false, w => w.DeleteDraft(id, revision))).Needs(Role.Tester);

        app.MapPost("/api/workshop/publish", (ItemChange body, HttpRequest request) => Change(request, Id(body), "publish", true, w =>
            w.Publish(new ItemDraft(body.Definition, body.Numbers), body.Revision ?? "", Actor(request), body.Note ?? "")))
            .Needs(Role.Gm);

        app.MapPost("/api/workshop/retire/{id}", (string id, RetireRequest body, HttpRequest request) =>
            Change(request, id, "retire", true, w => w.Retire(id, body.Revision, Actor(request), body.Note ?? "")))
            .Needs(Role.Owner);

        app.MapPost("/api/workshop/revert/{id}", (string id, RevertRequest body, HttpRequest request) =>
            Change(request, id, "revert", true, w => w.Revert(id, body.Entry, body.Revision, Actor(request))))
            .Needs(Role.Owner);

        // A fight with the item as it is on the page. Nothing is saved.
        guarded(app.MapPost("/api/workshop/try", (TryRequest body) =>
        {
            var (data, errors) = live.Now.Workshop.With(new ItemDraft(body.Definition, body.Numbers));
            if (data is null)
            {
                return Results.BadRequest(new { error = string.Join("\n", errors) });
            }

            var battles = new BattleService(data, live.Builds(live.Content));
            JsonElement worn;
            try
            {
                worn = Wearing(body);
            }
            catch (GameDataException e)
            {
                return Results.BadRequest(new { error = e.Message });
            }

            return battles.Run(new BattleRequest(null, body.Stage, body.Preset, body.Seed, worn), out var problem)
                is { } response
                ? Results.Ok(response)
                : Results.BadRequest(new { error = problem });
        }).Needs(Role.Tester));
    }
}
