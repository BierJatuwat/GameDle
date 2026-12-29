using IdleRpg.Data;
using IdleRpg.Web;

var builder = WebApplication.CreateBuilder(args);

// A test tool: only this machine may reach it.
var port = builder.Configuration.GetValue("port", 5228);
builder.WebHost.ConfigureKestrel(options => options.ListenLocalhost(port));

var dataPath = Path.Combine(AppContext.BaseDirectory, "data");
builder.Services.AddSingleton(new BattleService(
    GameData.Load(dataPath),
    BuildFile.Load(Path.Combine(dataPath, "definitions", "character", "builds", "test-builds.json"))
        .Concat(BuildFile.Load(Path.Combine(dataPath, "definitions", "character", "builds", "companion-builds.json")))
        .ToList()));

builder.Services.AddSingleton(services => services.GetRequiredService<BattleService>().Editor);

var app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles();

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

app.MapPost("/api/battle", (BattleRequest request, BattleService battles) =>
    battles.Run(request, out var problem) is { } response
        ? Results.Ok(response)
        : Results.BadRequest(new { error = problem }));

app.MapGet("/api/editor/data", (Editor editor) => editor.Data());

app.MapPost("/api/editor/check", async (HttpRequest request, Editor editor) =>
{
    using var reader = new StreamReader(request.Body);
    return editor.Check(await reader.ReadToEndAsync(), out var problem) is { } report
        ? Results.Json(report, Editor.Options)
        : Results.BadRequest(new { error = problem });
});

app.MapGet("/api/items", (BattleService battles) => battles.Items.All());

app.MapPost("/api/items/wearable", async (HttpRequest request, BattleService battles) =>
{
    using var reader = new StreamReader(request.Body);
    return battles.Wearable(await reader.ReadToEndAsync(), request.Query["position"].FirstOrDefault(), out var problem) is { } ids
        ? Results.Ok(ids)
        : Results.BadRequest(new { error = problem });
});

// A test button: the items are not dropped by anything yet.
app.MapGet("/api/editor/roll", (string item, long seed, int? tier, Editor editor) =>
    editor.Roll(item, seed, tier) is { } piece
        ? Results.Json(piece)
        : Results.BadRequest(new { error = "no such item or tier" }));

app.Run();
