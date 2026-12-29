using System.Text.Json;

namespace IdleRpg.Web;

public sealed record ShareRequest(JsonElement What);

public sealed record ReportRequest(string Page, string Message, string Link);

/// <summary>Sharing what one is looking at, and saying what is wrong with it.</summary>
public static class TeamEndpoints
{
    private const int LongestMessage = 4000;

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

        app.MapPost("/api/reports", (ReportRequest body, HttpContext context) =>
        {
            if (string.IsNullOrWhiteSpace(body.Message) || body.Message.Length > LongestMessage
                || body.Link is null || body.Link.Length > 500 || body.Page is null || body.Page.Length > 40)
            {
                return Results.BadRequest(new { error = $"เขียนข้อความก่อนส่ง ไม่เกิน {LongestMessage} ตัวอักษร" });
            }

            records.Add(body.Page, body.Message.Trim(), body.Link, context.Who(), live.Now.Battles.ContentVersion);
            return Results.Ok(new { });
        }).Needs(Role.Tester);

        app.MapGet("/api/reports", () => records.Reports()).Needs(Role.Gm);

        app.MapPost("/api/reports/{id}/close", (string id, HttpContext context) =>
            records.Close(id, context.Who()) ? Results.Ok(new { }) : Results.NotFound(new { error = "ไม่พบรายการนี้" }))
            .Needs(Role.Gm);
    }

    /// <summary>What a later saver is told: who was before them.</summary>
    public static string? After(Records records, string kind, string id, string? message) =>
        records.Changes(kind, id).LastOrDefault() is { } last
            ? $"{message} — {last.Name} แก้ล่าสุดเมื่อ {last.At}"
            : message;
}
