using System.Text.Json;

namespace IdleRpg.Web;

public sealed record ShareRequest(JsonElement What);

public sealed record CommentRequest(string Title, string Detail);

public sealed record ReplyRequest(string Text);

public sealed record StatusRequest(string Status);

/// <summary>Sharing what one is looking at, and talking about the game.</summary>
public static class TeamEndpoints
{
    public static void MapTeam(this WebApplication app, Records records, LiveGame live)
    {
        app.MapPost("/api/share", (ShareRequest body, HttpContext context) =>
            body.What.ValueKind == JsonValueKind.Object
                ? Results.Ok(new { id = records.Add(body.What, context.Who(), live.Now.Battles.ContentVersion).Id })
                : Results.BadRequest(new { error = "ไม่มีอะไรให้แชร์" })).Needs(Role.Tester);

        app.MapGet("/api/share/{id}", (string id) =>
            records.Shared(id) is { } share
                ? Results.Ok(new { share, changed = share.DataVersion != live.Now.Battles.ContentVersion })
                : Results.NotFound(new { error = "ไม่พบลิงก์นี้" }));

        records.MoveReports();

        app.MapGet("/api/comments", (HttpContext context) =>
            records.Comments().Select(c => Shown(c, context.Who())).ToList());

        app.MapGet("/api/comments/open", () => new
        {
            open = records.Comments().Count(c => c.Status is CommentStatus.New or CommentStatus.Doing),
        });

        app.MapPost("/api/comments", (CommentRequest body, HttpContext context) =>
            Words(body) is { } words
                ? Results.Ok(new { id = records.Add(words.Title, words.Detail, context.Who(), live.Now.Battles.ContentVersion).Id })
                : Bad(WrongComment)).Needs(Role.Tester);

        app.MapPut("/api/comments/{id}", (string id, CommentRequest body, HttpContext context) =>
        {
            if (Words(body) is not { } words)
            {
                return Bad(WrongComment);
            }

            var who = context.Who();
            var mine = false;
            var found = records.Change(id, (c, now) => (mine = Wrote(c.Email, who))
                ? c with { Title = words.Title, Detail = words.Detail, EditedAt = now }
                : null);
            return found is null ? Gone() : mine ? Results.Ok(new { }) : NotYours();
        }).Needs(Role.Tester);

        app.MapPost("/api/comments/{id}/replies", (string id, ReplyRequest body, HttpContext context) =>
        {
            if (Text(body.Text) is not { } text)
            {
                return Bad(WrongReply);
            }

            var who = context.Who();
            var found = records.Change(id, (c, now) => c with
            {
                Replies = c.Replies.Append(new Reply(Guid.NewGuid().ToString("N"), who.Name, who.Email, now, text, null)).ToList(),
            });
            return found is null ? Gone() : Results.Ok(new { });
        }).Needs(Role.Tester);

        app.MapPut("/api/comments/{id}/replies/{reply}", (string id, string reply, ReplyRequest body, HttpContext context) =>
        {
            if (Text(body.Text) is not { } text)
            {
                return Bad(WrongReply);
            }

            var who = context.Who();
            bool? mine = null;
            var found = records.Change(id, (c, now) =>
            {
                var at = c.Replies.FindIndex(r => r.Id == reply);
                mine = at < 0 ? null : Wrote(c.Replies[at].Email, who);
                if (mine != true)
                {
                    return null;
                }

                var replies = c.Replies.ToList();
                replies[at] = replies[at] with { Text = text, EditedAt = now };
                return c with { Replies = replies };
            });
            return found is null || mine is null ? Gone() : mine.Value ? Results.Ok(new { }) : NotYours();
        }).Needs(Role.Tester);

        app.MapPost("/api/comments/{id}/status", (string id, StatusRequest body, HttpContext context) =>
        {
            if (!Statuses.TryGetValue(body.Status ?? "", out var status))
            {
                return Bad("ไม่รู้จักสถานะนี้");
            }

            var who = context.Who();
            var found = records.Change(id, (c, now) => c with { Status = status, StatusBy = who.Name, StatusAt = now });
            return found is null ? Gone() : Results.Ok(new { });
        }).Needs(Role.Gm);
    }

    private static readonly IReadOnlyDictionary<string, CommentStatus> Statuses =
        Enum.GetValues<CommentStatus>().ToDictionary(s => s.ToString().ToLowerInvariant(), StringComparer.Ordinal);

    private static string WrongComment =>
        $"ใส่หัวข้อไม่เกิน {Records.LongestTitle} ตัวอักษร และรายละเอียดไม่เกิน {Records.LongestText} ตัวอักษร";

    private static string WrongReply => $"เขียนคำตอบก่อนส่ง ไม่เกิน {Records.LongestText} ตัวอักษร";

    // What a page is told: never an email, only whether the words are the asker's own to change.
    private static object Shown(Comment c, Who who) => new
    {
        c.Id,
        c.By,
        c.At,
        c.Title,
        c.Detail,
        status = c.Status.ToString().ToLowerInvariant(),
        c.StatusBy,
        c.StatusAt,
        c.EditedAt,
        c.CodeVersion,
        c.DataVersion,
        mine = Wrote(c.Email, who),
        replies = c.Replies.Select(r => new { r.Id, r.By, r.At, r.Text, r.EditedAt, mine = Wrote(r.Email, who) }),
    };

    // One moved from an old report has no email, so nobody can be told to be its writer.
    private static bool Wrote(string? email, Who who) =>
        email != null && email.Equals(who.Email, StringComparison.OrdinalIgnoreCase);

    private static string? Text(string? text) =>
        string.IsNullOrWhiteSpace(text) || text.Length > Records.LongestText ? null : text.Trim();

    private static (string Title, string Detail)? Words(CommentRequest body) =>
        string.IsNullOrWhiteSpace(body.Title) || body.Title.Trim().Length > Records.LongestTitle
            || body.Detail is null || body.Detail.Length > Records.LongestText
            ? null
            : (body.Title.Trim(), body.Detail.Trim());

    private static IResult Bad(string why) => Results.BadRequest(new { error = why });

    private static IResult Gone() => Results.NotFound(new { error = "ไม่พบรายการนี้" });

    private static IResult NotYours() =>
        Results.Json(new { error = "แก้ได้เฉพาะข้อความของตัวเอง" }, statusCode: StatusCodes.Status403Forbidden);

    /// <summary>What a later saver is told: who was before them.</summary>
    public static string? After(Records records, string kind, string id, string? message) =>
        records.Changes(kind, id).LastOrDefault() is { } last
            ? $"{message} — {last.Name} แก้ล่าสุดเมื่อ {last.At}"
            : message;
}
