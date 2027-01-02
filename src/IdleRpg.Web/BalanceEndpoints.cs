using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using IdleRpg.Core;
using IdleRpg.Data;
using IdleRpg.Sim;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.FileProviders;

namespace IdleRpg.Web;

public sealed record RunRequest(string? Size, int? Seed, JsonElement? Plan = null);

public sealed record ImpactRequest(string? Base);

public sealed record PinRequest(bool Pinned);

/// <summary>One turn of a helping browser: what it measured of the last chunk, and that it asks for the next.</summary>
public sealed record HelpRequest(
    string? Machine, string? Code, string? Data, int Workers, long? Chunk, IReadOnlyList<HelpValue?>? Values);

/// <summary>Asking for search runs and reading what came of them (task 45). Nothing here works out a score.</summary>
public static class BalanceEndpoints
{
    // The code the browser helper was built from; null when it was not built.
    private static string? BuiltFrom(IFileInfo version)
    {
        if (!version.Exists)
        {
            return null;
        }

        using var stream = version.CreateReadStream();
        using var document = JsonDocument.Parse(stream);
        return document.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
    }

    // What the page before task 53 asks for; each is a plan now.
    private static readonly string[] Sizes = { "small", "normal", "night" };

    private const int MostSeed = 100_000;

    public static void MapBalance(this WebApplication app, BalanceRuns runs, LiveGame live, Records records)
    {
        object View(BalanceRun run, Who who) => new
        {
            run.Id, run.Size, run.Seed, run.By, run.At, run.Status, run.DataVersion, run.Started, run.Finished,
            run.Message, run.Pinned, run.Progress, run.ImportedBy,
            position = runs.Position(run.Id),
            // The data may have been changed since it ran.
            stale = run.DataVersion != live.Now.Battles.ContentVersion,
            mayCancel = run.Status is RunStatus.Queued or RunStatus.Running && May(who, run),
            mayResume = run.Status is RunStatus.Cancelled or RunStatus.Interrupted or RunStatus.Failed
                && who.Role >= Least(run.Estimate),
            plan = PlanOf(run),
            estimateSeconds = run.Estimate,
            actualSeconds = run.Timing is { } timing ? (int?)(timing.ElapsedMs / 1000) : null,
        };

        Estimate Guess(GameData data, RunPlan plan) => RunEstimate.Of(data, plan, runs.List(), runs.Threads);

        // What the run page offers: every list comes from the data of the game.
        app.MapGet("/api/balance/plan-options", () =>
        {
            var data = live.Now.Data;
            var standard = RunPlan.Standard(data);
            return new
            {
                classes = standard.Classes,
                presets = standard.Presets,
                companions = standard.Companions,
                levels = LevelStep.All,
                perLines = RunPlan.PerLines,
                maxSeed = MostSeed,
                ownerAbove = RunEstimate.OwnerOnlyAbove,
                shapes = RunPlan.Shapes(data).Select(s => new
                {
                    s.Id, s.Name, s.When, plan = Json(s.Plan.Write()), seconds = Guess(data, s.Plan).Seconds,
                }),
            };
        }).Needs(Role.Tester);

        app.MapGet("/api/balance/runs", (HttpContext context) =>
        {
            var who = context.Who();
            return new
            {
                ready = runs.Ours,
                threads = runs.Threads,
                sizes = Sizes.Select(id => (Id: id, Estimate: Guess(live.Now.Data, RunPlan.Read(
                    SearchSpec.PlanOfSize(id, 1), live.Now.Data)))).Select(s => new
                {
                    id = s.Id, minutes = (s.Estimate.Seconds + 59) / 60,
                    allowed = who.Role >= Least(s.Estimate.Seconds),
                }),
                owner = who.Role >= Role.Owner,
                mayImport = who.Role >= Role.Gm,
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

        // Helping a running search from a browser (task 52). The code of the helper must be the server's own, which
        // is there only when it was built: see CONTRIBUTING.md.
        var code = SearchCheckpoint.CodeVersion();
        app.MapGet("/api/balance/help", (IWebHostEnvironment web) =>
        {
            var built = BuiltFrom(web.WebRootFileProvider.GetFileInfo("browser-helper/version.json"));
            return new { available = built == code, stale = built is not null && built != code, code };
        }).Needs(Role.Tester);

        app.MapGet("/api/balance/runs/{id}/help/data", (string id) =>
            runs.RunningSearch == id && runs.Get(id) is { } run && runs.DataOf(id) is { } files
                ? Results.Json(new { version = run.DataVersion, files })
                : Missing()).Needs(Role.Tester);

        app.MapPost("/api/balance/runs/{id}/help", async (string id, HelpRequest body, HttpContext context) =>
        {
            if (runs.RunningSearch != id || runs.Get(id) is not { } run)
            {
                return Missing();
            }

            if (body.Code != code || body.Data != run.DataVersion)
            {
                return Results.Json(new { error = "เวอร์ชันของตัวช่วยไม่ตรงกับรอบที่รันอยู่" }, statusCode: 409);
            }

            if (body.Machine is not { Length: > 0 and <= 40 } machine || !machine.All(char.IsAsciiLetterOrDigit)
                || body.Workers is < 0 or > 256 || body.Values is { Count: > 400 }
                || body.Values?.Any(v => v is null) == true)
            {
                return Results.BadRequest(new { error = "คำขอช่วยรันไม่ถูกต้อง" });
            }

            var who = context.Who();
            var reply = await runs.Help(id, new JsonObject
            {
                // One person's two computers are two machines, and two people's same id are two as well.
                ["machine"] = $"{who.Email}/{machine}",
                ["name"] = who.Name,
                ["workers"] = body.Workers,
                ["chunk"] = body.Chunk,
                ["values"] = body.Values is null ? null : new JsonArray(body.Values
                    .Select(v => (JsonNode?)new JsonObject { ["stage"] = v!.Stage, ["clearMs"] = v.ClearMs })
                    .ToArray()),
            });
            return reply is null ? Missing() : Results.Content(reply.ToJsonString(), "application/json");
        }).Needs(Role.Tester);

        app.MapGet("/api/balance/runs/{id}/export", (string id) =>
            runs.Export(id) is { } packed
                ? Results.File(packed.Bytes, "application/zip", packed.Name)
                : Missing()).Needs(Role.Tester);

        // One at a time: an archive is unpacked in memory.
        var importing = new SemaphoreSlim(1);
        app.MapPost("/api/balance/import", async (HttpContext context) =>
        {
            // Through the tunnel the sender's page is already checked. On the owner's own port this is what keeps another
            // site out: it cannot send this type without asking first, which this server never grants.
            if (context.Request.ContentType != "application/zip")
            {
                await TeamGate.Discard(context);
                return Results.Json(new { error = "ต้องส่งเป็นไฟล์ zip" }, statusCode: StatusCodes.Status415UnsupportedMediaType);
            }

            var tooBig = Results.Json(new { error = "ไฟล์ใหญ่เกิน 20 MB" }, statusCode: StatusCodes.Status413PayloadTooLarge);
            if (context.Request.ContentLength > RunArchive.MostPacked)
            {
                await TeamGate.Discard(context);
                return tooBig;
            }

            // Only here may a request be this big, in team mode too.
            if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
            {
                limit.MaxRequestBodySize = RunArchive.MostPacked;
            }

            await importing.WaitAsync(context.RequestAborted);
            try
            {
                using var packed = new MemoryStream();
                var buffer = new byte[81920];
                try
                {
                    int got;
                    while ((got = await context.Request.Body.ReadAsync(buffer, context.RequestAborted)) > 0)
                    {
                        if (packed.Length + got > RunArchive.MostPacked)
                        {
                            return tooBig;
                        }

                        packed.Write(buffer, 0, got);
                    }
                }
                catch (BadHttpRequestException)
                {
                    return tooBig;
                }

                packed.Position = 0;
                if (RunArchive.Read(
                    packed, Sizes.Concat(RunPlan.PerLines.Select(n => n.ToString(CultureInfo.InvariantCulture))).ToList(),
                    out var problem) is not { } upload)
                {
                    return Bad(problem!);
                }

                var who = context.Who();
                if (runs.Import(upload, who.Name, who.Email, out var already, out problem) is not { } run)
                {
                    return Results.Conflict(new { error = problem });
                }

                if (!already)
                {
                    records.Changed("balance", run.Id, who, $"import {run.Size} seed {run.Seed}");
                }

                return Results.Ok(new { run.Id, already });
            }
            finally
            {
                importing.Release();
            }
        }).Needs(Role.Gm).WithMetadata(new TakesBytes(RunArchive.MostPacked));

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

        // Measuring the champions of a finished run again with the numbers as they are (task 53).
        app.MapGet("/api/balance/impact", (HttpContext context) =>
        {
            var who = context.Who();
            var all = runs.List();
            var bases = all.Where(r => r.Kind == RunKind.Search && r.Status == RunStatus.Done).ToList();
            return new
            {
                mayStart = who.Role >= Role.Gm,
                // The newest pinned result, or else the newest.
                suggested = (bases.FirstOrDefault(r => r.Pinned) ?? bases.FirstOrDefault())?.Id,
                bases = bases.Select(r => new
                {
                    r.Id, r.At, r.Size, r.Seed, r.Pinned,
                    seconds = RunEstimate.OfImpact(runs.ImpactSizeOf(r.Id), runs.Threads),
                }),
                checks = all.Where(r => r.Kind == RunKind.Impact).Select(r => new
                {
                    view = View(r, who), @base = r.Base,
                }),
            };
        }).Needs(Role.Tester);

        app.MapGet("/api/balance/impact/{id}", (string id) =>
            runs.ImpactFileOf(id) is { } path ? Results.File(path, "application/json") : Missing()).Needs(Role.Tester);

        app.MapPost("/api/balance/impact", (ImpactRequest body, HttpContext context) =>
        {
            var who = context.Who();
            var run = runs.AddImpact(
                body.Base ?? "", who.Name, who.Email,
                DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture),
                live.DataFolder, live.Now.Battles.ContentVersion, out var problem);
            if (run is null)
            {
                return Results.Conflict(new { error = problem });
            }

            records.Changed("balance", run.Id, who, $"impact of {body.Base}");
            return Results.Ok(new { run.Id });
        }).Needs(Role.Gm);

        // Reading only, so a tester may see what a plan would take (task 53).
        app.MapGet("/api/balance/estimate", (string? plan, HttpContext context) =>
        {
            try
            {
                var estimate = Guess(live.Now.Data, RunPlan.Read(plan ?? "{}", live.Now.Data));
                return Results.Ok(new { estimate, allowed = context.Who().Role >= Least(estimate.Seconds) });
            }
            catch (PlanException e)
            {
                return Results.BadRequest(new { error = e.Message, field = e.Field });
            }
        }).Needs(Role.Tester);

        app.MapPost("/api/balance/runs", (RunRequest body, HttpContext context) =>
        {
            var who = context.Who();
            var data = live.Now.Data;
            // Only what is on the list reaches the simulator, and it is given the plan as read here, never as sent.
            RunPlan plan;
            try
            {
                if (body.Plan is { } asked)
                {
                    if (body.Size is not null || body.Seed is not null)
                    {
                        return Bad("ส่ง plan หรือ size อย่างใดอย่างหนึ่ง");
                    }

                    plan = RunPlan.Read(asked, data);
                }
                else
                {
                    if (!Sizes.Contains(body.Size) || body.Seed is < 1 or > MostSeed)
                    {
                        return Bad($"ขนาดต้องเป็น {string.Join(", ", Sizes)} และ seed 1–{MostSeed}");
                    }

                    plan = RunPlan.Read(SearchSpec.PlanOfSize(body.Size!, body.Seed ?? 1), data);
                }
            }
            catch (PlanException e)
            {
                return Results.BadRequest(new { error = e.Message, field = e.Field });
            }

            var estimate = Guess(data, plan);
            if (who.Role < Least(estimate.Seconds))
            {
                return TooLong(estimate.Seconds);
            }

            var run = runs.Add(
                body.Size ?? plan.PerLine.ToString(CultureInfo.InvariantCulture), (int)plan.Seed, who.Name, who.Email,
                DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture),
                live.DataFolder, live.Now.Battles.ContentVersion, out var problem, plan.Write(), estimate.Seconds);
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
            if (runs.Get(id) is not { Kind: RunKind.Search or RunKind.Impact } run)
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

            // Worked out again from the run's own plan and data: what was said when it was asked is not taken for it.
            if (runs.DataFolderOf(id) is not { } folder)
            {
                return Results.Conflict(new { error = "งานนี้ทำต่อไม่ได้" });
            }

            try
            {
                var data = GameData.Load(folder);
                var plan = RunPlan.Read(run.Plan ?? SearchSpec.PlanOfSize(run.Size, run.Seed), data);
                var estimate = Guess(data, plan);
                if (who.Role < Least(estimate.Seconds))
                {
                    return TooLong(estimate.Seconds);
                }
            }
            catch (Exception e) when (e is PlanException or GameDataException or IOException)
            {
                return Results.Conflict(new { error = "งานนี้ทำต่อไม่ได้: " + e.Message });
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

    private static JsonElement Json(string text)
    {
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }

    // A run from before plans has none to show, and none to ask for again.
    private static JsonElement? PlanOf(BalanceRun run) => run.Plan is null ? null : Json(run.Plan);

    private static Role Least(int? seconds) => seconds > RunEstimate.OwnerOnlyAbove ? Role.Owner : Role.Gm;

    private static IResult TooLong(int seconds) =>
        Forbidden($"แผนนี้ประมาณ {seconds / 3600} ชั่วโมง {seconds % 3600 / 60} นาที เกิน 2 ชั่วโมงต้องมีสิทธิ์ owner");

    // The owner's own port and a team member have different emails; the owner may stop anyone's.
    private static bool May(Who who, BalanceRun run) =>
        who.Role >= Role.Owner || (who.Role >= Role.Gm && who.Email == run.ByEmail);

    private static IResult Bad(string why) => Results.BadRequest(new { error = why });

    private static IResult Missing() => Results.NotFound(new { error = "ไม่พบรอบนี้" });

    private static IResult Forbidden(string why) =>
        Results.Json(new { error = why }, statusCode: StatusCodes.Status403Forbidden);
}
