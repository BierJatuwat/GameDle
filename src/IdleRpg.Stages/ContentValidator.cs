using System;
using System.Collections.Generic;
using System.Linq;

namespace IdleRpg.Core;

/// <summary>An error stops content from being published or played; a warning only tells.</summary>
public enum IssueLevel { Error, Warning }

/// <summary>Path points into the content, such as encounters/goblins/waves/0/enemies/1.</summary>
public sealed record ContentIssue(IssueLevel Level, string Code, string Path, string Message);

/// <summary>
/// The one place that says whether game master content holds together. Used when the game loads it
/// and by the game master's page.
/// </summary>
public sealed class ContentValidator
{
    // Size limits of the format (task 33), not balance numbers.
    public const int FormatVersion = 1;
    public const int MaxEnemiesPerEncounter = 60;
    public const int MaxWaves = 10;
    public const int MaxCampaignStages = 100;
    public const int MaxLevel = 100;
    public const int MaxChoices = 3;
    public const int MaxParty = 4;
    public const int LevelJumpWarning = 5;

    private readonly IReadOnlyList<EnemyDef> _enemies;
    private readonly BoardConfig _board;
    private readonly int _maxOnBoard;

    public ContentValidator(IReadOnlyList<EnemyDef> enemies, BoardConfig board, int maxEnemiesOnBoard)
    {
        _enemies = enemies;
        _board = board;
        _maxOnBoard = maxEnemiesOnBoard;
    }

    /// <summary>Lower-case letters, digits and dashes: safe as a file name.</summary>
    public static bool IsId(string id) =>
        id.Length is > 0 and <= 64 && id.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-');

    public IReadOnlyList<ContentIssue> Validate(StageContent content)
    {
        var issues = new List<ContentIssue>();
        foreach (var repeated in content.Encounters.GroupBy(e => e.Id).Where(g => g.Count() > 1))
        {
            Error(issues, "id-repeated", "encounters/" + repeated.Key, "มีกลุ่มมอนใช้ id นี้ซ้ำ");
        }

        foreach (var repeated in content.Campaigns.GroupBy(c => c.Id).Where(g => g.Count() > 1))
        {
            Error(issues, "id-repeated", "campaigns/" + repeated.Key, "มีแคมเปญใช้ id นี้ซ้ำ");
        }

        foreach (var encounter in content.Encounters)
        {
            Encounter(encounter, issues);
        }

        if (content.Route is { } route)
        {
            Route(route, content, issues);
        }

        foreach (var campaign in content.Campaigns)
        {
            Campaign(campaign, content, issues);
        }

        var used = Uses(content).Select(u => u.Encounter).ToList();
        foreach (var encounter in content.Encounters.Where(e => !used.Contains(e.Id)))
        {
            Warn(issues, "unused", "encounters/" + encounter.Id, $"กลุ่ม \"{Named(encounter)}\" ยังไม่ถูกใช้ที่ไหน");
        }

        return issues;
    }

    /// <summary>Every place an encounter is named, as (encounter id, path of the place).</summary>
    public static IEnumerable<(string Encounter, string Path)> Uses(StageContent content)
    {
        if (content.Route is { } route)
        {
            for (var i = 0; i < route.Segments.Count; i++)
            {
                for (var j = 0; j < route.Segments[i].Choices.Count; j++)
                {
                    yield return (route.Segments[i].Choices[j].Encounter, $"route/segments/{i}/choices/{j}");
                }
            }

            for (var i = 0; i < route.Overrides.Count; i++)
            {
                for (var j = 0; j < route.Overrides[i].Choices.Count; j++)
                {
                    yield return (route.Overrides[i].Choices[j].Encounter, $"route/overrides/{i}/choices/{j}");
                }
            }
        }

        foreach (var campaign in content.Campaigns)
        {
            for (var i = 0; i < campaign.Stages.Count; i++)
            {
                yield return (campaign.Stages[i].Encounter, $"campaigns/{campaign.Id}/stages/{i}");
            }
        }
    }

    /// <summary>A route the game may walk: it has no error and nor does any encounter it names.</summary>
    public static bool RoutePlayable(StageContent content, IReadOnlyList<ContentIssue> issues) =>
        content.Route is { } route
        && !HasError(issues, "route")
        && route.Segments.SelectMany(s => s.Choices).Concat(route.Overrides.SelectMany(o => o.Choices))
            .All(c => !HasError(issues, "encounters/" + c.Encounter));

    /// <summary>A campaign the game may offer: published, and sound together with its encounters.</summary>
    public static bool CampaignPlayable(Campaign campaign, IReadOnlyList<ContentIssue> issues) =>
        campaign.Status == CampaignStatus.Published
        && !HasError(issues, "campaigns/" + campaign.Id)
        && campaign.Stages.All(s => !HasError(issues, "encounters/" + s.Encounter));

    public static bool HasError(IReadOnlyList<ContentIssue> issues, string path) =>
        issues.Any(i => i.Level == IssueLevel.Error
            && (i.Path == path || i.Path.StartsWith(path + "/", StringComparison.Ordinal)));

    private void Encounter(Encounter encounter, List<ContentIssue> issues)
    {
        var path = "encounters/" + encounter.Id;
        Header(issues, path, encounter.FormatVersion, encounter.Id, encounter.Name);
        if (encounter.Waves.Count == 0)
        {
            Error(issues, "no-enemies", path, "กลุ่มนี้ไม่มีมอน");
        }

        if (encounter.Waves.Count > MaxWaves)
        {
            Error(issues, "too-many-waves", path, $"มีระลอกได้ไม่เกิน {MaxWaves}");
        }

        var total = 0L;
        for (var w = 0; w < encounter.Waves.Count; w++)
        {
            var wave = encounter.Waves[w];
            var at = $"{path}/waves/{w}";
            if (wave.EnterWhenLeft < 0)
            {
                Error(issues, "bad-condition", at, "เงื่อนไขเข้าระลอกต้องไม่ติดลบ");
            }

            if (wave.Enemies.Count == 0)
            {
                Error(issues, "no-enemies", at, $"ระลอกที่ {w + 1} ไม่มีมอน");
            }

            var taken = new List<HexCell>();
            var here = 0L;
            for (var i = 0; i < wave.Enemies.Count; i++)
            {
                var entry = wave.Enemies[i];
                var spot = $"{at}/enemies/{i}";
                here += Math.Max(0, entry.Count);
                if (_enemies.All(e => e.Id != entry.Enemy))
                {
                    Error(issues, "unknown-enemy", spot, $"ไม่รู้จักมอน \"{entry.Enemy}\"");
                }

                if (entry.Count < 1)
                {
                    Error(issues, "bad-count", spot, "จำนวนต้องอย่างน้อย 1");
                }

                if (entry.HpScaleBp < 1 || entry.HpScaleBp > 1000000 || entry.AtkScaleBp < 1 || entry.AtkScaleBp > 1000000)
                {
                    Error(issues, "bad-scale", spot, "ตัวคูณความแรงต้องอยู่ระหว่าง 0.01% ถึง 10000%");
                }

                if (entry.LevelOffset < -MaxLevel || entry.LevelOffset > MaxLevel)
                {
                    Error(issues, "bad-level", spot, $"ปรับเลเวลได้ไม่เกิน ±{MaxLevel}");
                }

                if (entry.Variant != "normal")
                {
                    Error(issues, "unknown-variant", spot, $"ยังไม่มีแบบ \"{entry.Variant}\"");
                }

                if (entry.Cells.Count > Math.Max(0, entry.Count))
                {
                    Error(issues, "too-many-cells", spot, "กำหนดช่องยืนมากกว่าจำนวนมอน");
                }

                for (var c = 0; c < entry.Cells.Count; c++)
                {
                    var cell = entry.Cells[c];
                    if (cell.Col < 0 || cell.Col >= _board.Cols || cell.Row < _board.PlayerRows || cell.Row >= _board.Rows)
                    {
                        Error(issues, "cell-outside", $"{spot}/cells/{c}", $"ช่อง ({cell.Col},{cell.Row}) อยู่นอกฝั่งศัตรู");
                    }
                    else if (taken.Contains(cell))
                    {
                        Error(issues, "cell-repeated", $"{spot}/cells/{c}", $"ช่อง ({cell.Col},{cell.Row}) มีมอนยืนซ้ำ");
                    }

                    taken.Add(cell);
                }
            }

            total += here;
            if (here > _maxOnBoard)
            {
                Warn(issues, "over-board", at, $"ระลอกที่ {w + 1} มี {here} ตัว เกิน {_maxOnBoard} ตัวบนสนาม ที่เหลือจะรอเข้า");
            }
        }

        if (total > MaxEnemiesPerEncounter)
        {
            Error(issues, "too-many-enemies", path, $"กลุ่มหนึ่งมีได้ไม่เกิน {MaxEnemiesPerEncounter} ตัว (ตอนนี้ {total})");
        }
    }

    private void Route(Route route, StageContent content, List<ContentIssue> issues)
    {
        if (route.FormatVersion != FormatVersion)
        {
            Error(issues, "format", "route", "ไม่รู้จักรุ่นของรูปแบบไฟล์");
        }

        if (route.Segments.Count == 0)
        {
            Error(issues, "no-segments", "route", "ด่านปกติยังไม่มีช่วงด่าน");
            return;
        }

        var next = 1;
        for (var i = 0; i < route.Segments.Count; i++)
        {
            var segment = route.Segments[i];
            var at = $"route/segments/{i}";
            if (segment.From > next)
            {
                Error(issues, "gap", at, $"ด่าน {next}–{segment.From - 1} ไม่มีช่วงรองรับ");
            }
            else if (segment.From < next)
            {
                Error(issues, "overlap", at, i == 0 ? "ช่วงแรกต้องเริ่มที่ด่าน 1" : $"ช่วงซ้อนกับช่วงก่อน (ด่าน {segment.From})");
            }

            if (segment.To < segment.From)
            {
                Error(issues, "backwards", at, "ด่านสุดท้ายของช่วงต้องไม่น้อยกว่าด่านแรก");
            }
            else if (segment.To > MaxLevel)
            {
                Error(issues, "too-far", at, $"ช่วงด่านต้องจบไม่เกินด่าน {MaxLevel}");
            }

            next = Math.Max(next, segment.To + 1);
            Choices(segment.Choices, at, content, issues);
        }

        var last = route.Segments[route.Segments.Count - 1].To;
        for (var i = 0; i < route.Overrides.Count; i++)
        {
            var one = route.Overrides[i];
            var at = $"route/overrides/{i}";
            if (one.Stage < 1 || one.Stage > last)
            {
                Error(issues, "override-outside", at, $"ด่านเดี่ยว {one.Stage} อยู่นอกช่วงด่าน 1–{last}");
            }

            if (route.Overrides.Take(i).Any(o => o.Stage == one.Stage))
            {
                Error(issues, "override-repeated", at, $"กำหนดด่าน {one.Stage} ซ้ำ");
            }

            Choices(one.Choices, at, content, issues);
        }

        // The hardest choice of each stage against the one before.
        int? previous = null;
        for (var stage = 1; stage <= Math.Min(last, MaxLevel); stage++)
        {
            var one = route.Overrides.FirstOrDefault(o => o.Stage == stage);
            var segment = route.Segments.FirstOrDefault(s => s.From <= stage && stage <= s.To);
            var choices = one?.Choices ?? segment?.Choices;
            if (choices is null || choices.Count == 0)
            {
                previous = null;
                continue;
            }

            var level = stage + choices.Max(c => c.LevelOffset);
            if (previous is { } before && level - before > LevelJumpWarning)
            {
                var index = segment is null ? 0 : IndexOf(route.Segments, segment);
                Warn(issues, "level-jump", $"route/segments/{index}", $"ด่าน {stage} เลเวลมอนกระโดดจาก {before} เป็น {level}");
            }

            previous = level;
        }
    }

    private static int IndexOf(IReadOnlyList<RouteSegment> segments, RouteSegment segment)
    {
        for (var i = 0; i < segments.Count; i++)
        {
            if (ReferenceEquals(segments[i], segment))
            {
                return i;
            }
        }

        return 0;
    }

    private void Choices(
        IReadOnlyList<RouteChoice> choices, string at, StageContent content, List<ContentIssue> issues)
    {
        if (choices.Count < 1 || choices.Count > MaxChoices)
        {
            Error(issues, "choices", at, $"ต้องมี 1–{MaxChoices} ทางเลือก");
        }

        for (var j = 0; j < choices.Count; j++)
        {
            var spot = $"{at}/choices/{j}";
            Known(choices[j].Encounter, spot, content, issues);
            if (choices[j].LevelOffset < -MaxLevel || choices[j].LevelOffset > MaxLevel)
            {
                Error(issues, "bad-level", spot, $"ปรับเลเวลได้ไม่เกิน ±{MaxLevel}");
            }
        }
    }

    private void Campaign(Campaign campaign, StageContent content, List<ContentIssue> issues)
    {
        var path = "campaigns/" + campaign.Id;
        Header(issues, path, campaign.FormatVersion, campaign.Id, campaign.Name);
        if (campaign.PartyMin < 1 || campaign.PartyMax > MaxParty || campaign.PartyMin > campaign.PartyMax)
        {
            Error(issues, "party-size", path, $"ขนาดปาร์ตี้ต้องอยู่ใน 1–{MaxParty} และค่าต่ำไม่เกินค่าสูง");
        }

        if (campaign.RecommendedLevel < 1 || campaign.RecommendedLevel > MaxLevel)
        {
            Error(issues, "bad-level", path, $"เลเวลแนะนำต้องอยู่ใน 1–{MaxLevel}");
        }

        if (campaign.Stages.Count == 0)
        {
            Error(issues, "no-stages", path, "แคมเปญยังไม่มีด่าน");
        }

        if (campaign.Stages.Count > MaxCampaignStages)
        {
            Error(issues, "too-many-stages", path, $"มีได้ไม่เกิน {MaxCampaignStages} ด่าน");
        }

        for (var i = 0; i < campaign.Stages.Count; i++)
        {
            var stage = campaign.Stages[i];
            var at = $"{path}/stages/{i}";
            Known(stage.Encounter, at, content, issues);
            if (stage.Level < 1 || stage.Level > MaxLevel)
            {
                Error(issues, "bad-level", at, $"เลเวลต้องอยู่ใน 1–{MaxLevel}");
            }

            if (stage.HealAfterBp < 0 || stage.HealAfterBp > Bp.One)
            {
                Error(issues, "bad-heal", at, "ฟื้นหลังด่านต้องอยู่ใน 0–100%");
            }

            if (i > 0 && stage.Level - campaign.Stages[i - 1].Level > LevelJumpWarning)
            {
                Warn(issues, "level-jump", at, $"ด่าน {i + 1} เลเวลกระโดดจาก {campaign.Stages[i - 1].Level} เป็น {stage.Level}");
            }
        }
    }

    private static void Known(string encounter, string at, StageContent content, List<ContentIssue> issues)
    {
        if (content.Encounters.All(e => e.Id != encounter))
        {
            Error(issues, "unknown-encounter", at, $"ไม่รู้จักกลุ่มมอน \"{encounter}\"");
        }
    }

    private static void Header(List<ContentIssue> issues, string path, int format, string id, string name)
    {
        if (format != FormatVersion)
        {
            Error(issues, "format", path, "ไม่รู้จักรุ่นของรูปแบบไฟล์");
        }

        if (!IsId(id))
        {
            Error(issues, "bad-id", path, "id ใช้ได้แค่ a-z, 0-9 และ - ไม่เกิน 64 ตัว");
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            Error(issues, "no-name", path, "ยังไม่ได้ตั้งชื่อ");
        }
    }

    private static string Named(Encounter encounter) =>
        string.IsNullOrWhiteSpace(encounter.Name) ? encounter.Id : encounter.Name;

    private static void Error(List<ContentIssue> issues, string code, string path, string message) =>
        issues.Add(new ContentIssue(IssueLevel.Error, code, path, message));

    private static void Warn(List<ContentIssue> issues, string code, string path, string message) =>
        issues.Add(new ContentIssue(IssueLevel.Warning, code, path, message));
}
