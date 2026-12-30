using System.Globalization;

namespace IdleRpg.Web;

public sealed record ChartRequest(string? Name, string? Query);

/// <summary>Keeping the graphs of the dashboard (task 48). Anyone may make one and delete their own.</summary>
public static class ChartEndpoints
{
    public static void MapCharts(this WebApplication app, SavedCharts charts, Records records)
    {
        app.MapGet("/api/balance/charts", (HttpContext context) =>
        {
            var who = context.Who();
            // The email stays on the server.
            return charts.All().Select(c => new { c.Id, c.Name, c.Query, c.By, c.At, mayDelete = May(who, c) });
        }).Needs(Role.Tester);

        app.MapPost("/api/balance/charts", (ChartRequest body, HttpContext context) =>
        {
            var who = context.Who();
            var chart = charts.Add(
                body.Name, body.Query, who.Name, who.Email,
                DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture), out var problem);
            if (chart is null)
            {
                return Results.BadRequest(new { error = problem });
            }

            records.Changed("chart", chart.Id, who, "save " + chart.Name);
            return Results.Ok(new { chart.Id });
        }).Needs(Role.Tester);

        app.MapDelete("/api/balance/charts/{id}", (string id, HttpContext context) =>
        {
            var who = context.Who();
            if (charts.Find(id) is not { } chart)
            {
                return Results.NotFound(new { error = "ไม่พบกราฟนี้" });
            }

            if (!May(who, chart))
            {
                return Results.Json(new { error = "ลบกราฟของคนอื่นต้องมีสิทธิ์ owner" }, statusCode: StatusCodes.Status403Forbidden);
            }

            charts.Remove(id);
            records.Changed("chart", id, who, "delete " + chart.Name);
            return Results.Ok(new { });
        }).Needs(Role.Tester);
    }

    private static bool May(Who who, SavedChart chart) => who.Role >= Role.Owner || who.Email == chart.ByEmail;
}
