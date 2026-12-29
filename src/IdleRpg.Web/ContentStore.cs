using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Web;

public sealed record ContentSnapshot(
    StageContent Content, IReadOnlyList<BrokenContent> Broken, IReadOnlyList<ContentIssue> Issues,
    IReadOnlyDictionary<string, string> Revisions);

public enum SaveStatus { Saved, Conflict, Invalid, Refused }

/// <summary>Revision is the file's after a save, or as it is now on a conflict.</summary>
public sealed record SaveResult(SaveStatus Status, string Revision = "", string Message = "")
{
    public IReadOnlyList<ContentIssue> Issues { get; init; } = Array.Empty<ContentIssue>();
}

/// <summary>
/// The game master's content. Read anew every time, so a save or a pull is seen at once. A save names
/// the revision it started from and is refused when the content is no longer that.
/// </summary>
public sealed class ContentStore
{
    private readonly IContentStore _store;
    private readonly string _under;
    private readonly ContentValidator _validator;
    private readonly object _writing = new();

    public ContentStore(string directory, GameData data)
        : this(new FileContentStore(directory), "", data)
    {
    }

    /// <param name="under">Where the content lies in the store, "" or ending in "/".</param>
    public ContentStore(IContentStore store, string under, GameData data)
    {
        _store = store;
        _under = under;
        _validator = new ContentValidator(data.Enemies, data.Combat.Board, data.Stage.MaxEnemiesOnBoard);
    }

    /// <summary>
    /// The content of a data folder, with the ids beside it, or a bare folder of content, which has none.
    /// </summary>
    public static ContentStore At(string directory, GameData data)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        var parent = Path.GetDirectoryName(full);
        return Path.GetFileName(full) == "stages" && Path.GetFileName(parent) == "content"
            ? new ContentStore(new FileContentStore(Path.GetDirectoryName(parent)!), StableIds.ContentUnder, data)
            : new ContentStore(directory, data);
    }

    public ContentValidator Validator => _validator;

    public ContentSnapshot Read()
    {
        var (content, broken) = StageContentFiles.Load(_store, _under);
        var revisions = new Dictionary<string, string>();
        foreach (var file in content.Encounters.Select(e => EncounterFile(e.Id))
            .Concat(content.Campaigns.Select(c => CampaignFile(c.Id)))
            .Append(StageContentFiles.RouteFile))
        {
            // A file that could not be read is not offered for overwriting.
            if (broken.All(b => b.File != file))
            {
                revisions[file] = Revision(file);
            }
        }

        return new ContentSnapshot(content, broken, _validator.Validate(content), revisions);
    }

    /// <summary>What the game may use: published campaigns and a route, both without errors.</summary>
    public StageContent Playable()
    {
        var all = Read();
        return new StageContent(
            all.Content.Encounters.Where(e => !ContentValidator.HasError(all.Issues, "encounters/" + e.Id)).ToList(),
            ContentValidator.RoutePlayable(all.Content, all.Issues) ? all.Content.Route : null,
            all.Content.Campaigns.Where(c => ContentValidator.CampaignPlayable(c, all.Issues)).ToList());
    }

    public SaveResult SaveEncounter(string id, string json, string revision)
    {
        var (value, errors) = StageContentFiles.ReadEncounter(json, EncounterFile(id));
        return value is null ? Invalid(errors)
            : value.Id != id || !ContentValidator.IsId(id) ? BadId()
            : IsRetired("encounter", id) ? Retired()
            : Write(EncounterFile(id), StageContentFiles.Write(value), revision);
    }

    public SaveResult SaveRoute(string json, string revision)
    {
        var (value, errors) = StageContentFiles.ReadRoute(json, StageContentFiles.RouteFile);
        return value is null ? Invalid(errors)
            : Write(StageContentFiles.RouteFile, StageContentFiles.Write(value), revision);
    }

    /// <summary>A draft may have errors; a campaign with errors cannot be published.</summary>
    public SaveResult SaveCampaign(string id, string json, string revision)
    {
        var (value, errors) = StageContentFiles.ReadCampaign(json, CampaignFile(id));
        if (value is null)
        {
            return Invalid(errors);
        }

        if (value.Id != id || !ContentValidator.IsId(id))
        {
            return BadId();
        }

        if (IsRetired("campaign", id))
        {
            return Retired();
        }

        lock (_writing)
        {
            if (value.Status == CampaignStatus.Published)
            {
                var now = Read().Content;
                var after = now with { Campaigns = now.Campaigns.Where(c => c.Id != id).Append(value).ToList() };
                var issues = _validator.Validate(after);
                if (!ContentValidator.CampaignPlayable(value, issues))
                {
                    return new SaveResult(SaveStatus.Refused, Message: "ยังมีข้อผิด เผยแพร่ไม่ได้ (บันทึกเป็นร่างได้)")
                    {
                        Issues = issues.Where(i => i.Level == IssueLevel.Error).ToList(),
                    };
                }
            }

            return Write(CampaignFile(id), StageContentFiles.Write(value), revision);
        }
    }

    public SaveResult DeleteEncounter(string id, string revision)
    {
        if (!ContentValidator.IsId(id))
        {
            return BadId();
        }

        lock (_writing)
        {
            var used = ContentValidator.Uses(Read().Content).Where(u => u.Encounter == id).ToList();
            return used.Count > 0
                ? new SaveResult(SaveStatus.Refused, Message: "กลุ่มนี้ถูกใช้อยู่ ลบไม่ได้: " + string.Join(", ", used.Select(u => u.Path)))
                : Delete(EncounterFile(id), revision, "encounter", id, false);
        }
    }

    /// <summary>A draft goes; one that was published is retired as well, so its id is not used again.</summary>
    public SaveResult DeleteCampaign(string id, string revision)
    {
        if (!ContentValidator.IsId(id))
        {
            return BadId();
        }

        lock (_writing)
        {
            var published = Read().Content.Campaigns.Any(c => c.Id == id && c.Status == CampaignStatus.Published);
            return Delete(CampaignFile(id), revision, "campaign", id, published);
        }
    }

    private static string EncounterFile(string id) => StageContentFiles.Encounters + "/" + id + ".json";

    private static string CampaignFile(string id) => StageContentFiles.Campaigns + "/" + id + ".json";

    private static SaveResult BadId() =>
        new(SaveStatus.Invalid, Message: "id ใช้ได้แค่ a-z, 0-9 และ - และต้องตรงกับชื่อไฟล์");

    private static SaveResult Invalid(IReadOnlyList<DataError> errors) =>
        new(SaveStatus.Invalid, Message: string.Join("; ", errors.Select(e => e.ToString())));

    // "" is the revision of a file that is not there.
    private string Revision(string file) => _store.Revision(_under + file);

    private SaveResult Write(string file, string text, string revision)
    {
        lock (_writing)
        {
            var commit = _store.Apply(new[] { new ContentChange(_under + file, text, revision) });
            var now = commit.Revisions[_under + file];
            return commit.Saved
                ? new SaveResult(SaveStatus.Saved, now)
                : new SaveResult(SaveStatus.Conflict, now, "ไฟล์ถูกแก้จากที่อื่นหลังเปิดหน้านี้");
        }
    }

    // Ids are kept beside the content of a data folder only.
    private bool Numbered => _under == StableIds.ContentUnder;

    private bool IsRetired(string kind, string id) =>
        Numbered && StableIds.Retired(_store).Any(r => r.Kind == kind && r.Id == id);

    private static SaveResult Retired() =>
        new(SaveStatus.Invalid, Message: "id นี้ปลดระวางแล้ว ใช้ซ้ำไม่ได้ ให้ตั้ง id ใหม่");

    private SaveResult Delete(string file, string revision, string kind, string id, bool published)
    {
        lock (_writing)
        {
            var changes = new List<ContentChange> { new(_under + file, null, revision) };
            if (Numbered && !IsRetired(kind, id) && (published || StableIds.Locked(_store).Contains((kind, id))))
            {
                var retired = StableIds.Retired(_store).Append(new RetiredId(kind, id, "ลบจากหน้า GM"));
                changes.Add(new ContentChange(
                    StableIds.RetiredKey, StableIds.WriteRetired(retired), _store.Revision(StableIds.RetiredKey)));
            }

            return _store.Apply(changes).Saved
                ? new SaveResult(SaveStatus.Saved)
                : new SaveResult(SaveStatus.Conflict, Revision(file), "ไฟล์ถูกแก้หรือลบจากที่อื่นแล้ว");
        }
    }
}
