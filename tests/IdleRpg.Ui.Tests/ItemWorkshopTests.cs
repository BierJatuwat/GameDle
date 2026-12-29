using System.Text.Json.Nodes;
using IdleRpg.Core;
using IdleRpg.Data;
using IdleRpg.Web;

namespace IdleRpg.Tests;

/// <summary>Making, changing and taking out items (task 40). The same tests run against every store.</summary>
public abstract class ItemWorkshopTests : IDisposable
{
    private const string Sword = "veteran-sword";
    private const string Blade = "unit-test-blade";

    private IContentStore? _content;

    protected abstract IContentStore Open();

    public virtual void Dispose()
    {
    }

    private IContentStore Content => _content ??= Open();

    private TextItemStore Store() => new(Content);

    private ItemWorkshop Workshop() => new(Store(), GameData.Load(Content));

    private ItemDraft Live(string id) => Store().Live().Single(i => TextItemStore.Id(i) == id);

    // A new item made from the veteran sword.
    private ItemDraft Copy(string id = Blade, string name = "ดาบทดสอบ")
    {
        var from = Live(Sword);
        var definition = (JsonObject)from.Definition.DeepClone();
        definition["id"] = id;
        definition["name"] = name;
        return new ItemDraft(
            definition, from.Numbers.Select(n => n with { Id = id + n.Id[Sword.Length..] }).ToList());
    }

    private static ItemDraft With(ItemDraft item, string owner, string param, int value) =>
        item with { Numbers = item.Numbers.Select(n => n.Id == owner && n.Param == param ? n with { Base = value } : n).ToList() };

    private static int Number(ItemDraft item, string owner, string param) =>
        item.Numbers.Single(n => n.Id == owner && n.Param == param).Base;

    private static void Saved(SaveResult result) => Assert.True(result.Status == SaveStatus.Saved, result.Message);

    [Fact]
    public void A_draft_is_no_part_of_the_game()
    {
        var version = ContentVersion.Of(Content);

        Saved(Workshop().SaveDraft(Copy(), "", "one"));

        Assert.Equal(version, ContentVersion.Of(Content));
        Assert.Null(GameData.Load(Content).Items.Find(Blade));
        Assert.Equal("draft", Workshop().List().Single(i => i.Id == Blade).Status);
        var draft = Store().Draft(Blade)!;
        Assert.Equal("one", draft.By);
        Saved(Workshop().DeleteDraft(Blade, draft.Revision));
        Assert.Null(Store().Draft(Blade));
    }

    [Fact]
    public void The_later_of_two_saves_of_one_draft_is_told()
    {
        Saved(Workshop().SaveDraft(Copy(), "", "one"));

        var late = Workshop().SaveDraft(Copy(name: "อื่น"), "", "two");

        Assert.Equal(SaveStatus.Conflict, late.Status);
        Assert.Contains("one", late.Message);
        Assert.Equal("ดาบทดสอบ", Store().Draft(Blade)!.Item.Definition["name"]!.ToString());
    }

    [Fact]
    public void A_published_item_is_in_the_game_with_its_ids_and_its_history()
    {
        Saved(Workshop().SaveDraft(Copy(), "", "one"));

        Saved(Workshop().Publish(Copy(), "", "one", "first"));

        var data = GameData.Load(Content);
        Assert.Equal("ดาบทดสอบ", data.Items.Find(Blade)!.Name);
        Assert.Empty(StableIds.Check(Content));
        Assert.Null(Store().Draft(Blade));
        var entry = Assert.Single(Store().History(Blade));
        Assert.Equal(("one", "publish", "first"), (entry.By, entry.Action, entry.Note));
        Assert.Null(entry.Before);
    }

    [Fact]
    public void Only_the_item_that_changed_is_written_anew()
    {
        var before = Content.Read("definitions/items/items.json").Text;
        var numbers = Content.Read("balance/items/items.csv").Text.Replace("\r\n", "\n").Split('\n');
        var sword = Live(Sword);

        Saved(Workshop().Publish(With(sword, Sword, "base.pAtk", 31), Store().Revision(Sword), "one", ""));

        Assert.Equal(before, Content.Read("definitions/items/items.json").Text);
        var after = Content.Read("balance/items/items.csv").Text.Replace("\r\n", "\n").Split('\n');
        Assert.Equal(numbers.Length, after.Length);
        Assert.Equal(new[] { "veteran-sword,base.pAtk,31,,flat" }, after.Except(numbers));
    }

    [Fact]
    public void Two_items_can_be_changed_side_by_side_but_one_item_only_from_what_it_is_now()
    {
        var (sword, hammer) = (Store().Revision(Sword), Store().Revision("smith-hammer"));
        var stale = With(Live(Sword), Sword, "base.pAtk", 33);

        Saved(Workshop().Publish(With(Live(Sword), Sword, "base.pAtk", 31), sword, "one", ""));
        Saved(Workshop().Publish(With(Live("smith-hammer"), "smith-hammer", "base.pAtk", 35), hammer, "two", ""));
        var late = Workshop().Publish(stale, sword, "two", "");

        Assert.Equal(SaveStatus.Conflict, late.Status);
        Assert.Equal(31, Number(Live(Sword), Sword, "base.pAtk"));
        Assert.Equal(35, Number(Live("smith-hammer"), "smith-hammer", "base.pAtk"));
    }

    [Fact]
    public void Going_back_restores_every_number()
    {
        var first = TextItemStore.Hash(Live(Sword));
        var changed = With(With(Live(Sword), Sword, "base.pAtk", 31), Sword + "/str", "max", 12);
        Saved(Workshop().Publish(changed, first, "one", ""));

        Saved(Workshop().Revert(Sword, 0, Store().Revision(Sword), "two"));

        Assert.Equal(first, Store().Revision(Sword));
        Assert.Equal(new[] { "edit", "revert" }, Store().History(Sword).Select(h => h.Action));
    }

    [Fact]
    public void A_retired_item_leaves_the_game_and_its_id_is_not_used_again()
    {
        Saved(Workshop().Publish(Copy(), "", "one", ""));

        Saved(Workshop().Retire(Blade, Store().Revision(Blade), "one", "no longer wanted"));

        Assert.Null(GameData.Load(Content).Items.Find(Blade));
        Assert.Empty(StableIds.Check(Content));
        Assert.Equal("retired", Workshop().List().Single(i => i.Id == Blade).Status);
        Assert.Equal(SaveStatus.Refused, Workshop().Publish(Copy(), "", "one", "").Status);
    }

    [Fact]
    public void An_item_the_game_still_points_at_is_not_retired()
    {
        Saved(Workshop().Publish(Copy(), "", "one", ""));
        Content.Apply(new[] { new ContentChange("definitions/character/builds/wearing.json", $"[\"{Blade}\"]", "") });
        var piece = TextItemStore.Id(Store().Live().First(i => i.Definition["set"] != null));

        var worn = Workshop().Retire(Blade, Store().Revision(Blade), "one", "");
        var ofASet = Workshop().Retire(piece, Store().Revision(piece), "one", "");

        Assert.Equal(SaveStatus.Refused, worn.Status);
        Assert.Contains("wearing.json", worn.Message);
        Assert.Equal(SaveStatus.Refused, ofASet.Status);
        Assert.NotNull(GameData.Load(Content).Items.Find(Blade));
        Assert.NotNull(GameData.Load(Content).Items.Find(piece));
    }

    [Fact]
    public void What_the_loader_would_not_take_is_not_written()
    {
        var version = ContentVersion.Of(Content);
        var broken = Copy() with { Numbers = Copy().Numbers.Where(n => n.Param != "base.pAtk").ToList() };

        var result = Workshop().Publish(broken, "", "one", "");

        Assert.Equal(SaveStatus.Refused, result.Status);
        Assert.Contains("pAtk", result.Message);
        Assert.Equal(version, ContentVersion.Of(Content));
    }

    [Fact]
    public void New_items_are_common_and_sets_keep_their_effects()
    {
        var made = Copy();
        made.Definition["kind"] = "unique";
        Assert.Contains(Workshop().Check(made).Errors, e => e.StartsWith("kind", StringComparison.Ordinal));

        var other = Store().Live().First(i => i.Definition["kind"]!.ToString() == "set");
        var id = TextItemStore.Id(other);
        var renamed = other with { Definition = (JsonObject)other.Definition.DeepClone() };
        renamed.Definition["name"] = "ชื่อใหม่";
        Assert.Empty(Workshop().Check(renamed).Errors);

        var reshaped = other with { Definition = (JsonObject)other.Definition.DeepClone() };
        reshaped.Definition.Remove("requires");
        reshaped.Definition["slot"] = "weapon-that-is-not";
        Assert.NotEmpty(Workshop().Check(reshaped).Errors);
    }

    [Fact]
    public void A_value_no_other_item_in_the_slot_comes_near_is_warned_of_and_still_published()
    {
        var strong = With(Copy(), Blade, "base.pAtk", 999);

        var check = Workshop().Check(strong);

        Assert.Empty(check.Errors);
        Assert.Contains(check.Warnings, w => w.StartsWith("base.pAtk", StringComparison.Ordinal));
        Saved(Workshop().Publish(strong, "", "one", ""));
    }

    [Fact]
    public void Drafts_and_history_are_there_when_the_store_is_opened_again()
    {
        Saved(Workshop().Publish(Copy(), "", "one", ""));
        Saved(Workshop().SaveDraft(With(Live(Blade), Blade, "base.pAtk", 40), "", "one"));

        var again = new TextItemStore(Content);

        Assert.Single(again.History(Blade));
        Assert.Equal(40, Number(again.Draft(Blade)!.Item, Blade, "base.pAtk"));
    }
}

public sealed class ItemWorkshopInMemoryTests : ItemWorkshopTests
{
    protected override IContentStore Open() => new ScratchStore(new FileContentSource(TestPaths.GameData));
}

public sealed class ItemWorkshopOnDiskTests : ItemWorkshopTests
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "workshop-" + Path.GetRandomFileName());

    protected override IContentStore Open()
    {
        foreach (var file in Directory.GetFiles(TestPaths.GameData, "*", SearchOption.AllDirectories))
        {
            var to = Path.Combine(_folder, Path.GetRelativePath(TestPaths.GameData, file));
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(file, to);
        }

        return new FileContentStore(_folder);
    }

    public override void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, true);
        }
    }

    [Fact]
    public void A_write_that_fails_half_way_leaves_the_files_as_they_were()
    {
        var store = Open();
        var (definitions, numbers) = (
            store.Read("definitions/items/items.json").Text, store.Read("balance/items/items.csv").Text);
        var items = new TextItemStore(store);
        var sword = items.Live().Single(i => TextItemStore.Id(i) == "veteran-sword");
        sword.Definition["name"] = "ชื่อใหม่";
        // A folder where the history is to go: writing it fails after the others were written.
        Directory.CreateDirectory(Path.Combine(_folder, "history", "items", "veteran-sword.json"));

        Assert.ThrowsAny<Exception>(() => items.Publish(
            "veteran-sword", sword, items.Revision("veteran-sword"), "one", "edit", ""));

        Assert.Equal(definitions, store.Read("definitions/items/items.json").Text);
        Assert.Equal(numbers, store.Read("balance/items/items.csv").Text);
    }
}

public class ItemTryTests
{
    [Fact]
    public void A_fight_can_be_had_with_an_item_that_was_never_saved()
    {
        var content = new FileContentSource(TestPaths.GameData);
        var items = new TextItemStore(new ScratchStore(content));
        var sword = items.Live().Single(i => TextItemStore.Id(i) == "veteran-sword");
        var definition = (System.Text.Json.Nodes.JsonObject)sword.Definition.DeepClone();
        definition["id"] = "tried-blade";
        var draft = new ItemDraft(
            definition, sword.Numbers.Select(n => n with { Id = "tried-blade" + n.Id["veteran-sword".Length..] }).ToList());
        var (data, errors) = new ItemWorkshop(items, GameData.Load(content)).With(draft);
        Assert.Empty(errors);
        using var build = System.Text.Json.JsonDocument.Parse(BuildJson.Write(
            BuildFile.Load(content, "definitions/character/builds/test-builds.json")[0].Build));
        var request = new TryRequest(
            draft.Definition, draft.Numbers.ToList(), build.RootElement, "weapon",
            new PreviewPiece("tried-blade", 3, new[] { 5000 }, new[]
            {
                new PreviewRow("str", 0), new PreviewRow("hp", 0), new PreviewRow("armor", 0),
            }), 5, "swarm", 1);

        var battles = new BattleService(data!, Array.Empty<NamedBuild>());
        var response = battles.Run(
            new BattleRequest(null, 5, "swarm", 1, WorkshopEndpoints.Wearing(request)), out var problem);

        Assert.True(response != null, problem);
        Assert.Null(items.Draft("tried-blade"));
        Assert.Equal("", items.Revision("tried-blade"));
    }
}
