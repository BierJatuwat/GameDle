using IdleRpg.Data;

namespace IdleRpg.Web;

/// <summary>Everything made from one reading of the data. A request takes one and keeps to it.</summary>
public sealed record LoadedGame(
    GameData Data, BattleService Battles, ContentStore Store, GmService Master, SkillDemo Demo, ItemDemo ItemDemo,
    ItemPreview Preview, ItemChoices Choices, ItemWorkshop Workshop);

/// <summary>The game as the web serves it, read anew after an item is published.</summary>
public sealed class LiveGame
{
    private readonly string _data;
    private readonly string _stages;
    private volatile LoadedGame _now;

    public LiveGame(string data, string stages)
    {
        _data = data;
        _stages = stages;
        Items = new TextItemStore(new FileContentStore(data));
        _now = Read();
    }

    public LoadedGame Now => _now;

    public IItemStore Items { get; }

    /// <summary>A fight's data with a draft in it takes its builds from where the game's are.</summary>
    public IContentSource Content => new FileContentSource(_data);

    public void Reload() => _now = Read();

    /// <summary>Where the game being served is read from.</summary>
    public string DataFolder => _data;

    public IReadOnlyList<NamedBuild> Builds(IContentSource content) =>
        BuildFile.Load(content, "definitions/character/builds/test-builds.json")
            .Concat(BuildFile.Load(content, "definitions/character/builds/companion-builds.json"))
            .ToList();

    private LoadedGame Read()
    {
        var content = new FileContentSource(_data);
        var data = GameData.Load(content);
        var battles = new BattleService(data, Builds(content)) { ContentVersion = ContentVersion.Of(content) };
        var store = ContentStore.At(_stages, data);
        return new LoadedGame(
            data, battles, store, new GmService(data, battles, store), new SkillDemo(data, battles),
            new ItemDemo(data, battles), new ItemPreview(data, content), new ItemChoices(data),
            new ItemWorkshop(Items, data));
    }
}
