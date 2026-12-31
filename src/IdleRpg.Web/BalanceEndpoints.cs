using System.Globalization;
using IdleRpg.Core;
using IdleRpg.Data;
using IdleRpg.Sim;

namespace IdleRpg.Web;

public sealed record RunRequest(string? Size, int? Seed);

public sealed record PinRequest(bool Pinned);

/// <summary>Asking for search runs and reading what came of them (task 45). Nothing here works out a score.</summary>
public static class BalanceEndpoints
{
    // Minutes on 12 threads: small was measured in task 44, the others are estimates from it.
    private static readonly (string Id, int Minutes, Role Role)[] Sizes =
    {
        ("small", 20, Role.Gm), ("normal", 75, Role.Owner), ("night", 240, Role.Owner),
    };

    private const int MostSeed = 100_000;

    public static void MapBalance(this WebApplication app, BalanceRuns runs, LiveGame live, Records records)
    {
        object View(BalanceRun run, Who who) => new
        {
            run.Id, run.Size, run.Seed, run.By, run.At, run.Status, run.DataVersion, run.Started, run.Finished,
            run.Message, run.Pinned, run.Progress,
            position = runs.Position(run.Id),
            // The data may have been changed since it ran.
            stale = run.DataVersion != live.Now.Battles.ContentVersion,
            mayCancel = run.Status is RunStatus.Queued or RunStatus.Running && May(who, run),
            mayResume = run.Status is RunStatus.Cancelled or RunStatus.Interrupted or RunStatus.Failed
                && who.Role >= Least(run.Size),
        };

        app.MapGet("/api/balance/runs", (HttpContext context) =>
        {
            var who = context.Who();
            return new
            {
                ready = runs.Ours,
                threads = runs.Threads,
                sizes = Sizes.Select(s => new
                {
                    id = s.Id, minutes = s.Minutes * 12 / runs.Threads, allowed = who.Role >= s.Role,
                }),
                owner = who.Role >= Role.Owner,
                runs = runs.List().Where(r => r.Kind == RunKind.Search).Select(r => View(r, who)),
            };
        }).Needs(Role.Tester);

        app.MapGet("/api/balance/runs/{id}/results", (string id) =>
            runs.ResultsFileOf(id) is { } path ? Results.File(path, "application/json") : Missing()).Needs(Role.Tester);

        // Asked once a second by the bar of a run (task 51), so it says no more than that needs.
        app.MapGet("/api/balance/runs/{id}/progress", (string id) =>
            runs.Get(id) is { Kind: RunKind.Search } run
                ? Results.Ok(new { run.Status, run.Progress })
                : Missing()).Needs(Role.Tester);

        // A build of a run, with the companion a board gave it.
        app.MapGet("/api/balance/runs/{id}/builds/{name}", (string id, string name, string? companion) =>
        {
            if (runs.BuildOf(id, name) is not { } text)
            {
                return Missing();
            }

            var build = BuildJson.Read(text);
            if (companion is { Length: > 0 })
            {
                var parts = companion.Split(':', 2);
                build = build with
                {
                    Companion = companion == "none" || parts.Length != 2
                        ? null
                        : new CompanionChoice(parts[0], parts[1].Split('+')),
                };
            }

            return Results.Text(BuildJson.Write(build), "application/json");
        }).Needs(Role.Tester);

        app.MapGet("/api/balance/compare", (string before, string after) =>
        {
            if (runs.ResultsFileOf(before) is not { } first || runs.ResultsFileOf(after) is not { } second)
            {
                return Missing();
            }

            return ResultsCompare.Of(first, second, out var problem) is { } changes
                ? Results.Ok(changes)
                : Results.Conflict(new { error = problem });
        }).Needs(Role.Tester);

        app.MapPost("/api/balance/runs", (RunRequest body, HttpContext context) =>
        {
            var who = context.Who();
            // Only what is on the list reaches the simulator.
            if (!Sizes.Any(s => s.Id == body.Size) || body.Seed is < 1 or > MostSeed)
            {
                return Bad($"ขนาดต้องเป็น {string.Join(", ", Sizes.Select(s => s.Id))} และ seed 1–{MostSeed}");
            }

            if (who.Role < Least(body.Size!))
            {
                return Forbidden($"ขนาด {body.Size} ต้องมีสิทธิ์ {Least(body.Size!).ToString().ToLowerInvariant()}");
            }

            var run = runs.Add(
                body.Size!, body.Seed ?? 1, who.Name, who.Email,
                DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture),
                live.DataFolder, live.Now.Battles.ContentVersion, out var problem);
            if (run is null)
            {
                return Results.Conflict(new { error = problem });
            }

            records.Changed("balance", run.Id, who, $"run {run.Size} seed {run.Seed}");
            return Results.Ok(View(run, who));
        }).Needs(Role.Gm);

        app.MapPost("/api/balance/runs/{id}/cancel", (string id, HttpContext context) =>
        {
            var who = context.Who();
            if (runs.Get(id) is not { Kind: RunKind.Search } run)
            {
                return Missing();
            }

            if (!May(who, run))
            {
                return Forbidden("ยกเลิกงานของคนอื่นต้องมีสิทธิ์ owner");
            }

            return Done(runs.Cancel(id), id, who, "cancel", "งานนี้ไม่ได้รันหรือรอคิวอยู่");
        }).Needs(Role.Gm);

        app.MapPost("/api/balance/runs/{id}/resume", (string id, HttpContext context) =>
        {
            var who = context.Who();
            if (runs.Get(id) is not { Kind: RunKind.Search } run)
            {
                return Missing();
            }

            if (who.Role < Least(run.Size))
            {
                return Forbidden($"ขนาด {run.Size} ต้องมีสิทธิ์ {Least(run.Size).ToString().ToLowerInvariant()}");
            }

            return Done(runs.Resume(id), id, who, "resume", "งานนี้ทำต่อไม่ได้");
        }).Needs(Role.Gm);

        app.MapPost("/api/balance/runs/{id}/pin", (string id, PinRequest body, HttpContext context) =>
            runs.Get(id) is not { Kind: RunKind.Search }
                ? Missing()
                : Done(runs.Pin(id, body.Pinned), id, context.Who(), body.Pinned ? "pin" : "unpin", "ปักหมุดไม่ได้"))
            .Needs(Role.Owner);

        app.MapDelete("/api/balance/runs/{id}", (string id, HttpContext context) =>
            runs.Get(id) is not { Kind: RunKind.Search }
                ? Missing()
                : Done(runs.Delete(id), id, context.Who(), "delete", "ลบรอบที่ปักหมุด รอคิว หรือกำลังรันไม่ได้"))
            .Needs(Role.Owner);

        IResult Done(bool done, string id, Who who, string action, string otherwise)
        {
            if (!done)
            {
                return Results.Conflict(new { error = otherwise });
            }

            records.Changed("balance", id, who, action);
            return Results.Ok(new { });
        }
    }

    private static Role Least(string size) => Sizes.FirstOrDefault(s => s.Id == size) is { Id: not null } found
        ? found.Role
        : Role.Owner;

    // The owner's own port and a team member have different emails; the owner may stop anyone's.
    private static bool May(Who who, BalanceRun run) =>
        who.Role >= Role.Owner || (who.Role >= Role.Gm && who.Email == run.ByEmail);

    private static IResult Bad(string why) => Results.BadRequest(new { error = why });

    private static IResult Missing() => Results.NotFound(new { error = "ไม่พบรอบนี้" });

    private static IResult Forbidden(string why) =>
        Results.Json(new { error = why }, statusCode: StatusCodes.Status403Forbidden);
}
