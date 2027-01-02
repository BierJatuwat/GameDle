using System.Text.Json;
using System.Text.RegularExpressions;
using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Web;

public sealed record CodeRequest(string Code);

public sealed record MakeCodeRequest(JsonElement Build);

public sealed record LabRequest(JsonElement Build, IReadOnlyList<LabGroup>? Groups, long Seed);

/// <summary>The build's window of the dashboard (task 52): measuring one build, and codes that carry one.</summary>
public static partial class LabEndpoints
{
    // The fights of a stage a score is taken from: as many as the search takes for the scores it shows.
    private static int Fights => IdleRpg.Sim.BuildScorer.ShownFights;

    // What the reports call a build.
    [GeneratedRegex("^b[0-9a-f]{8,40}$")]
    private static partial Regex ReportName();

    public static void MapLab(this WebApplication app, BalanceRuns runs, LiveGame live)
    {
        var lab = new Lab();

        app.MapGet("/api/lab/data", () =>
        {
            var data = live.Now.Data;
            return new
            {
                presets = data.Stage.Presets.Select(p => new
                {
                    id = p.Id,
                    count = p.Count,
                    // Counted ones say how many of each; the others draw each enemy by weight.
                    enemies = p.Composition.Select(c => new { id = c.EnemyId, count = c.Count, weight = c.Weight }),
                }),
                enemies = data.Enemies.Select(e => new
                {
                    e.Id,
                    hp = e.BaseHp,
                    atk = e.BaseAtk,
                    e.Armor,
                    e.MagicResist,
                    e.EvasionBp,
                    range = e.AttackRange,
                    skills = e.Skills.Select(s => s.Id),
                }),
                companions = data.Companions.Types.Select(t => new
                {
                    t.Id, skills = t.Skills.Select(s => new { s.Id, s.Name }),
                }),
                companionSkills = data.Companions.MaxSkills,
                most = ContentValidator.MaxEnemiesPerEncounter,
                maxStage = BattleService.MaxStage,
            };
        }).Needs(Role.Tester);

        app.MapPost("/api/lab/jobs", (LabRequest body, HttpContext context) =>
        {
            var data = live.Now.Data;
            if (body.Build.ValueKind != JsonValueKind.Object || body.Seed < 0
                || body.Groups is { Count: 0 } or { Count: > 20 })
            {
                return Bad("คำขอไม่ครบ");
            }

            CharacterBuild build;
            try
            {
                build = BuildJson.Read(body.Build.GetRawText());
            }
            catch (GameDataException e)
            {
                return Bad(e.Message);
            }

            var checked_ = live.Now.Battles.Editor.Check(body.Build.GetRawText(), out var broken);
            if (checked_ is null || checked_.Errors.Count > 0)
            {
                return Bad(broken ?? "build นี้ยังผิดกติกา: " + checked_!.Errors[0].Message);
            }

            // No groups: every preset of the game.
            var groups = body.Groups ?? data.Stage.Presets.Select(p => new LabGroup(p.Id, null)).ToList();
            var state = lab.Start(context.Who().Email, data, build, groups, Fights, (ulong)body.Seed, out var problem);
            return state is null ? Bad(problem!) : Results.Ok(state);
        }).Needs(Role.Tester);

        app.MapGet("/api/lab/jobs/{id}", (string id, HttpContext context) =>
            lab.Get(context.Who().Email, id) is { } state ? Results.Ok(state) : Gone()).Needs(Role.Tester);

        app.MapPost("/api/lab/jobs/{id}/cancel", (string id, HttpContext context) =>
            lab.Cancel(context.Who().Email, id) ? Results.Ok(new { }) : Gone()).Needs(Role.Tester);

        // Written the way the game writes a build first, so that one build has one code wherever it was copied.
        app.MapPost("/api/build-code/make", (MakeCodeRequest body) =>
        {
            if (body.Build.ValueKind != JsonValueKind.Object)
            {
                return Bad("build นี้ใส่ในโค้ดไม่ได้");
            }

            try
            {
                return BuildCode.Make(BuildJson.Write(BuildJson.Read(body.Build.GetRawText()))) is { } code
                    ? Results.Ok(new { code })
                    : Bad("build นี้ใหญ่เกินกว่าจะใส่ในโค้ด");
            }
            catch (GameDataException e)
            {
                return Bad(e.Message);
            }
        }).Needs(Role.Tester);

        app.MapPost("/api/build-code/read", (CodeRequest body) =>
        {
            var code = (body.Code ?? "").Trim();
            string? text;
            if (ReportName().IsMatch(code))
            {
                text = runs.List().Where(r => r.Kind == RunKind.Search).Select(r => runs.BuildOf(r.Id, code))
                    .FirstOrDefault(found => found is not null);
                if (text is null)
                {
                    return Bad($"ไม่พบ {code} ในผลที่เซิร์ฟเวอร์นี้มี ต้องมีผลของรอบนั้น (สั่งรันหรือนำเข้าที่แดชบอร์ด)");
                }
            }
            else if (BuildCode.Read(code, out var problem) is { } unpacked)
            {
                text = unpacked;
            }
            else
            {
                return Bad(problem!);
            }

            // The editor reads it the way it reads a file: it says what no longer works and brings an old one up.
            var report = live.Now.Battles.Editor.Check(text, out var broken);
            return report is null
                ? Bad("โค้ดนี้ไม่ใช่ build ที่อ่านได้: " + broken)
                : Results.Ok(new
                {
                    json = text,
                    classes = report.Classes.Select(c => new { id = c.Id.Name, c.Level }),
                    problems = report.Errors.Select(e => e.Message)
                        .Concat(report.Equipment.Problems.Select(p => p.Message)),
                });
        }).Needs(Role.Tester);
    }

    private static IResult Bad(string why) => Results.BadRequest(new { error = why });

    private static IResult Gone() => Results.NotFound(new { error = "ไม่พบงานนี้" });
}
