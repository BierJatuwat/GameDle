using System.Text.Json;
using IdleRpg.Core;
using IdleRpg.Data;
using Route = IdleRpg.Core.Route;

namespace IdleRpg.Web;

/// <summary>Content as the page holds it, saved or not, each part in its file's shape.</summary>
public sealed record DraftContent(
    IReadOnlyList<JsonElement> Encounters, JsonElement? Route, IReadOnlyList<JsonElement> Campaigns);

public sealed record PreviewRequest(DraftContent Draft, int Level = 1, int RouteStage = 1);

public sealed record PartyMember(string? Build, int Col, int Row, JsonElement? Custom = null);

/// <summary>Mode is encounter, campaign or route. Replay asks for the events of one stage of the run.</summary>
public sealed record PlayRequest(
    DraftContent Draft, IReadOnlyList<PartyMember> Party, string Mode, long Seed, string? Id = null,
    int Level = 1, int Stage = 1, int Choice = 0, int? Replay = null);

public sealed record Strength(long Hp, long Atk, int Count, bool Boss);

public sealed record StageChoiceView(string Name, string Encounter, int Level, Strength Strength);

public sealed record RouteStageView(int Stage, int Mapped, IReadOnlyList<StageChoiceView> Choices);

public sealed record Preview(
    IReadOnlyList<ContentIssue> Issues, IReadOnlyDictionary<string, Strength> Encounters,
    IReadOnlyList<RouteStageView> Route, RouteStageView? Picked,
    IReadOnlyDictionary<string, IReadOnlyList<Strength>> Campaigns,
    IReadOnlyDictionary<string, IReadOnlyList<string>> Uses);

public sealed record MemberState(string Name, int Hp, int MaxHp);

public sealed record PlayedStage(
    string Name, string Outcome, string Reason, int DurationMs, IReadOnlyList<MemberState> Members);

public sealed record PlayResponse(IReadOnlyList<PlayedStage> Stages, bool Completed, BattleResponse? Replay);

/// <summary>What the game master's page asks for. Every rule it shows comes from the stage node.</summary>
public sealed class GmService
{
    private readonly GameData _data;
    private readonly BattleService _battles;
    private readonly StageFactory _stages;
    private readonly ContentValidator _validator;

    public GmService(GameData data, BattleService battles, ContentStore store)
    {
        _data = data;
        _battles = battles;
        _validator = store.Validator;
        _stages = new StageFactory(data.Stage, data.Enemies, data.ClassStats.Common, data.Combat);
    }

    /// <summary>Every enemy with its numbers at each level from 1.</summary>
    public object Enemies() => _data.Enemies.Select(e =>
    {
        var levels = Enumerable.Range(1, ContentValidator.MaxLevel)
            .Select(l => _stages.EnemyAtLevel(e.Id, l).Stats).ToList();
        return new
        {
            id = e.Id,
            name = e.Name,
            about = e.About,
            boss = e.Tags.Contains(UnitTag.Boss),
            range = e.AttackRange,
            behavior = e.Behavior.ToString(),
            skills = e.Skills.Select(s => s.Id),
            hp = levels.Select(s => s.MaxHp),
            atk = levels.Select(s => s.PAtk),
        };
    }).ToList();

    public Preview Preview(PreviewRequest request)
    {
        var (content, unreadable) = Read(request.Draft);
        var issues = unreadable.Concat(_validator.Validate(content)).ToList();
        var level = StageFactory.ClampLevel(request.Level);
        var encounters = content.Encounters.DistinctBy(e => e.Id)
            .ToDictionary(e => e.Id, e => Strength(e, level));

        var route = new List<RouteStageView>();
        RouteStageView? picked = null;
        if (content.Route is { } r && r.Segments.Count > 0 && !ContentValidator.HasError(issues, "route"))
        {
            var last = r.Segments[^1];
            var shown = Math.Min(ContentValidator.MaxLevel, last.To + 2 * (last.To - last.From + 1));
            route = Enumerable.Range(1, shown).Select(s => RouteStage(content, r, s)).ToList();
            picked = RouteStage(content, r, Math.Max(1, Math.Min(10000, request.RouteStage)));
        }

        var campaigns = content.Campaigns.DistinctBy(c => c.Id).ToDictionary(
            c => c.Id,
            c => (IReadOnlyList<Strength>)c.Stages
                .Select(s => content.Encounters.FirstOrDefault(e => e.Id == s.Encounter) is { } e
                    ? Strength(e, s.Level)
                    : new Strength(0, 0, 0, false))
                .ToList());
        var uses = ContentValidator.Uses(content).GroupBy(u => u.Encounter)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)g.Select(u => u.Path).ToList());
        return new Preview(issues, encounters, route, picked, campaigns, uses);
    }

    /// <summary>Where the fight would stand the enemies of one wave, as cells for each entry.</summary>
    public IReadOnlyList<IReadOnlyList<object>>? Arrange(DraftContent draft, string encounterId, int wave)
    {
        var encounter = Read(draft).Content.Encounters.FirstOrDefault(e => e.Id == encounterId);
        if (encounter is null || wave < 0 || wave >= encounter.Waves.Count
            || encounter.Waves[wave].Enemies.Any(e => _data.Enemies.All(d => d.Id != e.Enemy) || e.Count is < 0 or > 60))
        {
            return null;
        }

        var loose = encounter.Waves[wave].Enemies.Select(e => e with { Cells = Array.Empty<HexCell>() }).ToList();
        var input = _stages.CreateEncounter(
            encounter with { Waves = new[] { new EncounterWave(0, loose) } }, 1, Array.Empty<UnitSpec>(), 1);
        var units = input.Units.Concat(input.Reserves).ToList();

        var board = _data.Combat.Board;
        var taken = units.Where(u => u.StartCell is not null).Select(u => u.StartCell!.Value).ToHashSet();
        var spare = new Queue<HexCell>(
            Enumerable.Range(board.PlayerRows, board.Rows - board.PlayerRows).Reverse()
                .SelectMany(row => Enumerable.Range(0, board.Cols).Select(col => HexCell.FromOffset(col, row)))
                .Where(c => !taken.Contains(c)));

        var next = 0;
        return loose.Select(entry => (IReadOnlyList<object>)Enumerable.Range(0, entry.Count)
            .Select(_ => units[next++].StartCell ?? (spare.Count > 0 ? spare.Dequeue() : (HexCell?)null))
            .Where(c => c is not null)
            .Select(c => (object)new { col = c!.Value.Col, row = c.Value.Row })
            .ToList()).ToList();
    }

    public PlayResponse? Play(PlayRequest request, out string? problem)
    {
        var (content, unreadable) = Read(request.Draft);
        var issues = unreadable.Concat(_validator.Validate(content)).ToList();
        if (request.Seed < 0)
        {
            problem = "seed ต้องไม่ติดลบ";
            return null;
        }

        var party = _battles.Party(request.Party, out var builds, out problem);
        if (party is null)
        {
            return null;
        }

        try
        {
            var runs = Fight(request, content, issues, party, out problem);
            if (runs is null)
            {
                return null;
            }

            var played = runs.Value.Fights.Select(f => Played(f.Name, f.Input, f.Result)).ToList();
            var replay = request.Replay is { } at && at >= 0 && at < runs.Value.Fights.Count
                ? _battles.Respond(runs.Value.Fights[at].Input, runs.Value.Fights[at].Result, builds!)
                : null;
            return new PlayResponse(played, runs.Value.Completed, replay);
        }
        catch (ArgumentException e)
        {
            problem = e.Message;
            return null;
        }
    }

    private (List<(string Name, BattleInput Input, BattleResult Result)> Fights, bool Completed)? Fight(
        PlayRequest request, StageContent content, List<ContentIssue> issues, IReadOnlyList<UnitSpec> party,
        out string? problem)
    {
        problem = null;
        var fights = new List<(string, BattleInput, BattleResult)>();
        string? Broken(string path) => ContentValidator.HasError(issues, path)
            ? "ยังลองไม่ได้: " + issues.First(i => i.Level == IssueLevel.Error && i.Path.StartsWith(path)).Message
            : null;

        Encounter? Named(string? id, out string? why)
        {
            var found = content.Encounters.FirstOrDefault(e => e.Id == id);
            why = found is null ? $"ไม่รู้จักกลุ่มมอน \"{id}\"" : Broken("encounters/" + id);
            return why is null ? found : null;
        }

        bool One(string name, Encounter encounter, int level)
        {
            var input = _stages.CreateEncounter(encounter, level, party, (ulong)request.Seed);
            var result = BattleEngine.Run(input);
            fights.Add((name, input, result));
            return result.Outcome == BattleOutcome.Victory;
        }

        if (request.Mode == "campaign")
        {
            var campaign = content.Campaigns.FirstOrDefault(c => c.Id == request.Id);
            problem = campaign is null ? "ไม่รู้จักแคมเปญ"
                : Broken("campaigns/" + campaign.Id)
                    ?? campaign.Stages.Select(s => Broken("encounters/" + s.Encounter)).FirstOrDefault(b => b is not null);
            if (problem is not null)
            {
                return null;
            }

            var run = new CampaignRunner(_stages, content.Encounters, BattleEngine.Run)
                .Run(campaign!, party, (ulong)request.Seed);
            fights.AddRange(run.Stages.Select(s => (campaign!.Stages[s.Index].Name, s.Input, s.Result)));
            return (fights, run.Completed);
        }

        if (request.Mode == "route")
        {
            problem = content.Route is null ? "ยังไม่มีด่านปกติ" : Broken("route");
            if (problem is not null)
            {
                return null;
            }

            var stage = Math.Max(1, Math.Min(10000, request.Stage));
            var choices = RoutePlan.Choices(content.Route!, stage);
            var choice = choices[Math.Max(0, Math.Min(choices.Count - 1, request.Choice))];
            var encounter = Named(choice.Encounter, out problem);
            return encounter is null
                ? null
                : (fights, One($"ด่าน {stage}: {choice.Name}", encounter, stage + choice.LevelOffset));
        }

        if (request.Mode == "encounter")
        {
            var encounter = Named(request.Id, out problem);
            return encounter is null ? null : (fights, One(encounter.Name, encounter, request.Level));
        }

        problem = "ไม่รู้จักแบบการลองเล่น";
        return null;
    }

    private static PlayedStage Played(string name, BattleInput input, BattleResult result)
    {
        // Player units take the first ids, characters before companions, as PartySetup lists them.
        var members = input.Units.Where(u => u.Side == Side.Player)
            .Select((u, i) => new MemberState(u.Name, result.Stats[i].HpLeft, result.Stats[i].MaxHp))
            .ToList();
        return new PlayedStage(
            name, result.Outcome == BattleOutcome.Victory ? "victory" : "defeat",
            result.Reason == EndReason.Timeout ? "timeout" : "elimination", result.DurationMs, members);
    }

    private RouteStageView RouteStage(StageContent content, Route route, int stage) =>
        new(stage, RoutePlan.Mapped(route, stage), RoutePlan.Choices(route, stage).Select(c =>
        {
            var level = StageFactory.ClampLevel(stage + c.LevelOffset);
            var strength = content.Encounters.FirstOrDefault(e => e.Id == c.Encounter) is { } e
                ? Strength(e, stage + c.LevelOffset)
                : new Strength(0, 0, 0, false);
            return new StageChoiceView(c.Name, c.Encounter, level, strength);
        }).ToList());

    // Totals over every wave: a rough measure of how hard a fight is.
    private Strength Strength(Encounter encounter, int level)
    {
        long hp = 0, atk = 0;
        var count = 0;
        var boss = false;
        foreach (var entry in encounter.Waves.SelectMany(w => w.Enemies))
        {
            var def = _data.Enemies.FirstOrDefault(e => e.Id == entry.Enemy);
            if (def is null || entry.Count < 1 || entry.HpScaleBp < 1 || entry.AtkScaleBp < 1
                || entry.HpScaleBp > 1000000 || entry.AtkScaleBp > 1000000)
            {
                continue;
            }

            var n = Math.Min(entry.Count, ContentValidator.MaxEnemiesPerEncounter);
            var unit = _stages.EnemyAtLevel(
                entry.Enemy, StageFactory.ClampLevel(level + Math.Clamp(entry.LevelOffset, -200, 200)),
                entry.HpScaleBp, entry.AtkScaleBp);
            hp += (long)unit.Stats.MaxHp * n;
            atk += (long)unit.Stats.PAtk * n;
            count += n;
            boss |= def.Tags.Contains(UnitTag.Boss);
        }

        return new Strength(hp, atk, count, boss);
    }

    private static (StageContent Content, List<ContentIssue> Unreadable) Read(DraftContent draft)
    {
        var unreadable = new List<ContentIssue>();

        T? One<T>(JsonElement json, string path, Func<string, string, (T?, IReadOnlyList<DataError>)> read)
            where T : class
        {
            var (value, errors) = read(json.GetRawText(), path);
            if (value is null)
            {
                unreadable.Add(new ContentIssue(
                    IssueLevel.Error, "format", path, "ข้อมูลไม่ครบหรือผิดรูปแบบ: " + string.Join("; ", errors.Select(e => e.ToString()))));
            }

            return value;
        }

        var encounters = draft.Encounters
            .Select((e, i) => One<Encounter>(e, "encounters/#" + i, StageContentFiles.ReadEncounter))
            .OfType<Encounter>().ToList();
        var route = draft.Route is { ValueKind: JsonValueKind.Object } r
            ? One<Route>(r, "route", StageContentFiles.ReadRoute)
            : null;
        var campaigns = draft.Campaigns
            .Select((c, i) => One<Campaign>(c, "campaigns/#" + i, StageContentFiles.ReadCampaign))
            .OfType<Campaign>().ToList();
        return (new StageContent(encounters, route, campaigns), unreadable);
    }
}
