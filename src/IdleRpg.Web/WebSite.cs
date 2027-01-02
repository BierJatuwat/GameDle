using System.Net;
using System.Text.Json;
using IdleRpg.Data;

namespace IdleRpg.Web;

/// <summary>The web itself, so that the program and the tests start the same one.</summary>
public static class WebSite
{
    /// <summary>Null when it must not start; error says why.</summary>
    /// <param name="tokens">How tokens are checked in team mode; the team's own keys when not given.</param>
    public static WebApplication? Build(string[] args, AccessTokens? tokens, out string error)
    {
        error = "";
        // --gm lets this machine change content, and --content says which folder of the repository it is.
        var gm = args.Contains("--gm");
        var at = Array.IndexOf(args, "--content");
        var contentPath = at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
        if (gm && contentPath is null)
        {
            error = "--gm needs --content <path to data/content/stages>";
            return null;
        }

        var builder = WebApplication.CreateBuilder(
            args.Where((a, i) => a != "--gm" && (at < 0 || (i != at && i != at + 1))
                && a != "--as" && (i == 0 || args[i - 1] != "--as")).ToArray());

        // A test tool: only this machine may reach it, and in team mode the team through Cloudflare Access.
        var port = builder.Configuration.GetValue("port", 5228);
        TeamConfig? team = null;
        if (builder.Configuration["team"] is { Length: > 0 } teamPath)
        {
            team = ReadTeam(teamPath, out var missing);
            if (team is null)
            {
                error = "ตั้งค่าโหมดทีมไม่ครบ เว็บจึงไม่เปิด:\n- " + string.Join("\n- ", missing);
                return null;
            }

            if (team.TunnelPort == port)
            {
                error = "tunnelPort ต้องคนละพอร์ตกับพอร์ตของเจ้าของเครื่อง";
                return null;
            }

            builder.Configuration["AllowedHosts"] = "localhost;127.0.0.1;[::1];" + team.Domain;
        }

        builder.WebHost.ConfigureKestrel(options =>
        {
            if (team != null)
            {
                options.Limits.MaxRequestBodySize = team.Limits.BodyKb * 1024L;
            }

            if (team is null)
            {
                options.ListenLocalhost(port);
                return;
            }

            options.Listen(IPAddress.Parse(team.OwnerAddress), port);
            options.Listen(IPAddress.Parse(team.TunnelAddress), team.TunnelPort);
        });

        // Pointed at a data folder's own stages, the whole game is read from that folder, so that what is published
        // there is seen. Otherwise it is read from the copy beside the program, and items cannot be changed.
        var copy = Path.Combine(AppContext.BaseDirectory, "data");
        var stages = Path.TrimEndingDirectorySeparator(Path.GetFullPath(contentPath ?? Path.Combine(copy, "content", "stages")));
        var folder = Path.GetDirectoryName(Path.GetDirectoryName(stages))!;
        var own = contentPath != null && stages == Path.Combine(folder, "content", "stages")
            && new FileContentSource(folder).Has("definitions/items/items.json");
        var live = new LiveGame(own ? folder : copy, stages);
        builder.Services.AddTransient(_ => live.Now.Battles);
        builder.Services.AddTransient(_ => live.Now.Battles.Editor);

        var runsSettings = builder.Configuration;
        // Disposed with the host, which stops a search that is running.
        builder.Services.AddSingleton(_ => Runs(runsSettings));
        builder.Services.AddSingleton(_ => new SavedCharts(BalanceFolder(runsSettings)));

        var app = builder.Build();
        // The name history records for a change. It is set where the program is started or in the team's file,
        // never taken from a request.
        var asAt = Array.IndexOf(args, "--as");
        var actor = asAt >= 0 && asAt + 1 < args.Length ? args[asAt + 1] : "gm";
        app.UseIdentity(team, team is null ? null : tokens ?? AccessTokens.For(team), actor, port);
        // Fights are watched on the replay page. What is left at /play/ itself is the page for looking at effects.
        app.Use((context, next) =>
        {
            if (context.Request.Path.Value is "/play" or "/play/" or "/play/index.html"
                && !context.Request.Query.ContainsKey("view"))
            {
                context.Response.Redirect("/index.html" + context.Request.QueryString.Add("view", "3d"));
                return Task.CompletedTask;
            }

            return next(context);
        });
        app.UseDefaultFiles();
        // The 3D page's models have an extension the server does not know of by itself.
        var types = new Microsoft.AspNetCore.StaticFiles.FileExtensionContentTypeProvider();
        types.Mappings[".glb"] = "model/gltf-binary";
        app.UseStaticFiles(new StaticFileOptions
        {
            ContentTypeProvider = types,
            // Asked about each time, so that a page never goes with a part of itself from before a change.
            OnPrepareResponse = file => file.Context.Response.Headers.CacheControl = "no-cache",
        });
        // After the files, so that the catch-all below does not stand in front of them.
        app.UseRouting();
        app.UseRoles(team);
        // Kept with the server, not with the data: they hold emails.
        var records = new Records(new FileContentStore(Path.GetFullPath(
            builder.Configuration["records"] ?? Path.Combine(AppContext.BaseDirectory, "records"))));
        var fights = team is null ? null : new FightGate(team.Limits.Fights, TimeSpan.FromSeconds(team.Limits.Seconds));
        RouteHandlerBuilder Guarded(RouteHandlerBuilder route) => fights is null
            ? route
            : route.AddEndpointFilter((context, next) => fights.Run(() => next(context)));

        // The 3D page is built from client/ and is not in the repository; without it, say how to get it.
        app.MapGet("/play/{**rest}", (string? rest, IWebHostEnvironment web) =>
            web.WebRootFileProvider.GetFileInfo("play/index.html").Exists
                ? Results.NotFound()
                : Results.Text(
                    "หน้า 3D ยังไม่ได้ build ให้รันในโฟลเดอร์ client/ (ต้องมี Node):\n\n    npm ci\n    npm run build\n",
                    "text/plain; charset=utf-8", statusCode: StatusCodes.Status404NotFound));

        // Says only that the program answers: nothing about what it holds.
        app.MapGet("/health", () => "ok");

        app.MapGet("/api/me", (HttpContext context) =>
        {
            var who = context.Who();
            return new { team = team != null, email = who.Email, name = who.Name, role = who.Role.ToString().ToLowerInvariant(), tunnel = who.Tunnel,
                code = Records.CodeVersion, data = live.Now.Battles.ContentVersion };
        });

        app.MapGet("/api/version", (BattleService battles) => new { content = battles.ContentVersion });

        // Read anew each time: a change to how things look needs no restart, only the page opened again.
        app.MapGet("/api/looks", () => Looks.Of(live.Now.Data, live.Content));
        app.MapGet("/api/glossary", () => Glossary.Of(live.Now.Data, live.Content));

        app.MapGet("/api/presets", (BattleService battles) => new
        {
            presets = battles.Presets.Select(p => new { id = p.Id, count = p.Count, hp = p.Hp, atk = p.Atk }),
            skillNames = battles.SkillNames,
            companions = battles.Companions.Select(c => c.Id),
        });

        app.MapGet("/api/test-builds", (BattleService battles) => battles.Builds.Select(b => new
        {
            id = b.Id,
            classes = b.Build.ClassLevels.Select(c => c.ToString()),
            companion = b.Build.Companion?.Type,
            skills = b.Build.SkillLevels.Select(s => new { id = s.SkillId, level = s.Level }),
        }));

        Guarded(app.MapPost("/api/battle", (BattleRequest request, BattleService battles) =>
            battles.Run(request, out var problem) is { } response
                ? Results.Ok(response)
                : Results.BadRequest(new { error = problem })).Needs(Role.Tester));

        app.MapGet("/api/editor/data", (Editor editor) => editor.Data());

        app.MapPost("/api/editor/check", async (HttpRequest request, Editor editor) =>
        {
            using var reader = new StreamReader(request.Body);
            return editor.Check(await reader.ReadToEndAsync(), out var problem) is { } report
                ? Results.Json(report, Editor.Options)
                : Results.BadRequest(new { error = problem });
        }).Needs(Role.Tester);

        // A fight made up so that one skill goes off, for the page that looks at effects.
        app.MapGet("/api/skill-demo", () => live.Now.Demo.Skills.Select(s => new
        {
            id = s.Id, name = s.Name, classes = s.Classes.Select(c => c.Class.ToString()),
        }));

        // What the preview on a card can play, and the data it would play it with.
        app.MapGet("/api/previews", () => new
        {
            version = live.Now.Battles.ContentVersion,
            skills = live.Now.Demo.Shown,
            items = live.Now.ItemDemo.Items.Where(i => i.Problem is null).Select(i => i.Id),
        });

        app.MapGet("/api/skill-demo/{id}", (string id, string? weapon) =>
            live.Now.Demo.Run(id, weapon ?? "melee", out var problem) is { } shown
                ? Results.Ok(shown)
                : Results.BadRequest(new { error = problem }));

        // The same for an item: one that does its work in it.
        app.MapGet("/api/item-demo", () => live.Now.ItemDemo.Items);

        app.MapGet("/api/item-demo/{id}", (string id) =>
            live.Now.ItemDemo.Run(id, out var problem) is { } shown
                ? Results.Ok(shown)
                : Results.BadRequest(new { error = problem }));

        app.MapGet("/api/items", (BattleService battles) => battles.Items.All());

        // Every value each line of an item can have, so that the page asks for values and not rolls.
        app.MapGet("/api/items/values", (string item) =>
            live.Now.Choices.Of(item) is { } report ? Results.Ok(report) : Results.BadRequest(new { error = "no such item" }));

        // What an item would change, for the formula panel. It only reads.
        app.MapPost("/api/items/preview", (ItemPreviewRequest request) =>
            live.Now.Preview.Run(request, out var problem) is { } report
                ? Results.Json(report, Editor.Options)
                : Results.BadRequest(new { error = problem })).Needs(Role.Tester);

        app.MapPost("/api/items/wearable", async (HttpRequest request, BattleService battles) =>
        {
            using var reader = new StreamReader(request.Body);
            return battles.Wearable(await reader.ReadToEndAsync(), request.Query["position"].FirstOrDefault(), out var problem) is { } ids
                ? Results.Ok(ids)
                : Results.BadRequest(new { error = problem });
        }).Needs(Role.Tester);

        // A test button: the items are not dropped by anything yet.
        app.MapGet("/api/editor/roll", (string item, long seed, int? tier, Editor editor) =>
            editor.Roll(item, seed, tier) is { } piece
                ? Results.Json(piece)
                : Results.BadRequest(new { error = "no such item or tier" }));

        app.MapGet("/api/gm/content", () =>
        {
            var all = live.Now.Store.Read();
            return Results.Ok(new
            {
                gm,
                enemies = live.Now.Master.Enemies(),
                encounters = all.Content.Encounters.Select(e => new
                {
                    revision = all.Revisions[$"encounters/{e.Id}.json"], data = Json(StageContentFiles.Write(e)),
                }),
                route = all.Content.Route is null
                    ? null
                    : new { revision = all.Revisions[StageContentFiles.RouteFile], data = Json(StageContentFiles.Write(all.Content.Route)) },
                campaigns = all.Content.Campaigns.Select(c => new
                {
                    revision = all.Revisions[$"campaigns/{c.Id}.json"], data = Json(StageContentFiles.Write(c)),
                }),
                broken = all.Broken.Select(b => new { file = b.File, errors = b.Errors.Select(e => e.ToString()) }),
            });
        });

        // These two only read, so they need no permission.
        Guarded(app.MapPost("/api/gm/preview", (PreviewRequest request) => Results.Json(live.Now.Master.Preview(request), GmJson.Options))
            .Needs(Role.Tester));

        app.MapPost("/api/gm/arrange", (ArrangeRequest request) =>
            live.Now.Master.Arrange(request.Draft, request.Encounter, request.Wave) is { } cells
                ? Results.Ok(new { cells })
                : Results.BadRequest(new { error = "จัดตำแหน่งให้กลุ่มนี้ไม่ได้" })).Needs(Role.Tester);

        Guarded(app.MapPost("/api/gm/play", (PlayRequest request) =>
            live.Now.Master.Play(request, out var problem) is { } played
                ? Results.Ok(played)
                : Results.BadRequest(new { error = problem })).Needs(Role.Tester));

        IResult Change(HttpRequest request, string kind, string id, string action, Func<SaveResult> change)
        {
            var refusal = GmGuard.Refusal(gm, request, port, team);
            if (refusal is not null)
            {
                return Results.Json(new { error = refusal }, statusCode: StatusCodes.Status403Forbidden);
            }

            var result = change();
            if (result.Status == SaveStatus.Saved)
            {
                records.Changed(kind, id, request.HttpContext.Who(), action);
            }

            var message = result.Status == SaveStatus.Conflict
                ? TeamEndpoints.After(records, kind, id, result.Message)
                : result.Message;
            var body = new { revision = result.Revision, error = message, issues = result.Issues };
            return Results.Json(body, GmJson.Options, statusCode: result.Status switch
            {
                SaveStatus.Saved => StatusCodes.Status200OK,
                SaveStatus.Conflict => StatusCodes.Status409Conflict,
                SaveStatus.Refused => StatusCodes.Status422UnprocessableEntity,
                _ => StatusCodes.Status400BadRequest,
            });
        }

        // Deleting one that was published retires it, which is the owner's to do.
        app.MapPut("/api/gm/encounters/{id}", (string id, SaveRequest body, HttpRequest request) =>
            Change(request, "encounter", id, "save", () => live.Now.Store.SaveEncounter(id, body.Data.GetRawText(), body.Revision))).Needs(Role.Gm);
        app.MapDelete("/api/gm/encounters/{id}", (string id, string revision, HttpRequest request) =>
            Change(request, "encounter", id, "delete", () => live.Now.Store.DeleteEncounter(id, revision))).Needs(Role.Owner);
        app.MapPut("/api/gm/route", (SaveRequest body, HttpRequest request) =>
            Change(request, "route", "route", "save", () => live.Now.Store.SaveRoute(body.Data.GetRawText(), body.Revision))).Needs(Role.Gm);
        app.MapPut("/api/gm/campaigns/{id}", (string id, SaveRequest body, HttpRequest request) =>
            Change(request, "campaign", id, "save", () => live.Now.Store.SaveCampaign(id, body.Data.GetRawText(), body.Revision))).Needs(Role.Gm);
        app.MapDelete("/api/gm/campaigns/{id}", (string id, string revision, HttpRequest request) =>
            Change(request, "campaign", id, "delete", () => live.Now.Store.DeleteCampaign(id, revision))).Needs(Role.Owner);

        var runs = app.Services.GetRequiredService<BalanceRuns>();
        app.Lifetime.ApplicationStopping.Register(runs.Dispose);

        app.MapItemWorkshop(live, gm, own, team, port, records, Guarded);
        app.MapBalance(runs, live, records);
        app.MapCharts(app.Services.GetRequiredService<SavedCharts>(), records);
        app.MapWhatIf(runs, live, records, Guarded);
        app.MapTeam(records, live);
        app.MapLab(runs, live);
        return app;
    }

    private static string BalanceFolder(IConfiguration settings) => settings["balance"] is { Length: > 0 } named
        ? named
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "hexbound", "balance");

    // Search runs are kept outside the repository, and the simulator that makes them lies beside this program.
    private static BalanceRuns Runs(IConfiguration settings)
    {
        var folder = BalanceFolder(settings);
        var simulator = Path.Combine(AppContext.BaseDirectory, "IdleRpg.Sim.dll");
        var most = BalanceRuns.MostThreads(Environment.ProcessorCount);
        return new BalanceRuns(
            folder,
            (spec, progress, log) => SimProcess.Start(
                SimProcess.StartInfo(simulator, spec), Path.Combine(spec.Folder, "out", "stop"), progress, log),
            Math.Clamp(settings.GetValue("balanceThreads", most), 1, most),
            Math.Max(1, settings.GetValue("balanceKeep", 30)),
            Math.Max(1, settings.GetValue("balanceMb", 2048)) * 1024L * 1024L);
    }

    private static TeamConfig? ReadTeam(string path, out IReadOnlyList<string> missing)
    {
        var full = Path.GetFullPath(path);
        try
        {
            var source = new FileContentSource(Path.GetDirectoryName(full)!);
            var (team, problems) = TeamConfig.Read(source.Read(Path.GetFileName(full)).Text);
            missing = problems;
            return team;
        }
        catch (Exception e) when (e is ContentUnreadableException or ArgumentException)
        {
            missing = new[] { $"อ่านไฟล์ {Path.GetFileName(full)} ไม่ได้: {e.Message}" };
            return null;
        }
    }

    private static JsonElement Json(string text)
    {
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }
}
