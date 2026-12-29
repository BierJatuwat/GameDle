using System.Text.Json;
using IdleRpg.Core;
using IdleRpg.Data;
using IdleRpg.Web;

namespace IdleRpg.Tests;

public sealed class GmTests : IDisposable
{
    private static readonly GameData Data = GameData.Load(TestPaths.GameData);

    private static readonly BattleService Battles = new(
        Data, BuildFile.Load(Path.Combine(TestPaths.GameData, "definitions", "character", "builds", "test-builds.json")));

    private readonly string _directory = Directory.CreateTempSubdirectory("gm").FullName;

    private ContentStore Store => new(_directory, Data);

    public void Dispose() => Directory.Delete(_directory, true);

    private static string Group(string id, int count = 2) => StageContentFiles.Write(new Encounter(
        1, id, "กลุ่ม", "", new[] { new EncounterWave(0, new[] { new EncounterEnemy("grunt", count) }) }));

    private static string Campaign(string encounter, CampaignStatus status) => StageContentFiles.Write(new Campaign(
        1, "c", "แคมเปญ", "", "gm", status, 1, 4, 1,
        Enumerable.Range(1, 3).Select(i => new CampaignStage("ด่าน " + i, "", encounter, i, 3000)).ToList()));

    private static JsonElement Element(string json) => JsonDocument.Parse(json).RootElement.Clone();

    // In a data folder, what has been part of the game is retired when it is deleted (task 34).
    [Fact]
    public void Deleting_what_was_published_retires_its_id_and_a_draft_just_goes()
    {
        var store = ContentStore.At(Path.Combine(_directory, "content", "stages"), Data);
        var group = store.SaveEncounter("g", Group("g"), "").Revision;
        var draft = store.SaveCampaign("c", Campaign("g", CampaignStatus.Draft), "").Revision;

        Assert.Equal(SaveStatus.Saved, store.DeleteCampaign("c", draft).Status);
        Assert.Empty(StableIds.Retired(new FileContentSource(_directory)));

        var published = store.SaveCampaign("c", Campaign("g", CampaignStatus.Published), "").Revision;
        Assert.Equal(SaveStatus.Saved, store.DeleteCampaign("c", published).Status);
        File.WriteAllText(Path.Combine(_directory, "ids.lock"), "encounter g\n");
        Assert.Equal(SaveStatus.Saved, store.DeleteEncounter("g", group).Status);

        Assert.Equal(
            new[] { "campaign c", "encounter g" },
            StableIds.Retired(new FileContentSource(_directory)).Select(r => r.Kind + " " + r.Id));
        Assert.Equal(SaveStatus.Invalid, store.SaveEncounter("g", Group("g"), "").Status);
        Assert.Equal(SaveStatus.Invalid, store.SaveCampaign("c", Campaign("g", CampaignStatus.Draft), "").Status);
    }

    [Fact]
    public void A_save_from_an_old_revision_is_refused()
    {
        var first = Store.SaveEncounter("g", Group("g"), "");
        File.AppendAllText(Path.Combine(_directory, "encounters", "g.json"), " ");

        var second = Store.SaveEncounter("g", Group("g", 3), first.Revision);

        Assert.Equal(SaveStatus.Saved, first.Status);
        Assert.Equal(SaveStatus.Conflict, second.Status);
        Assert.Contains("\"count\": 2", File.ReadAllText(Path.Combine(_directory, "encounters", "g.json")));
        Assert.Equal(SaveStatus.Conflict, Store.SaveEncounter("g", Group("g", 3), "").Status);
    }

    [Theory]
    [InlineData("../g")]
    [InlineData("a/b")]
    [InlineData("G")]
    public void A_dangerous_id_writes_nothing(string id)
    {
        var result = Store.SaveEncounter(id, Group(id), "");

        Assert.Equal(SaveStatus.Invalid, result.Status);
        Assert.Empty(Directory.EnumerateFiles(_directory, "*", SearchOption.AllDirectories));
    }

    [Theory]
    [InlineData(true, "localhost:5228", "http://localhost:5228", "1", true)]
    [InlineData(true, "127.0.0.1:5228", "http://127.0.0.1:5228", "1", true)]
    [InlineData(false, "localhost:5228", "http://localhost:5228", "1", false)]
    [InlineData(true, "localhost:5228", "https://evil.example", "1", false)]
    [InlineData(true, "localhost:5228", null, "1", false)]
    [InlineData(true, "localhost:5228", "http://localhost:5228", null, false)]
    [InlineData(true, "evil.example:5228", "http://evil.example:5228", "1", false)]
    public void Only_the_gm_page_of_a_gm_run_may_write(bool gm, string host, string? origin, string? header, bool allowed) =>
        Assert.Equal(allowed, GmGuard.Refusal(gm, host, origin, header, 5228) is null);

    [Fact]
    public void A_broken_draft_is_saved_but_not_published_and_does_not_break_the_rest()
    {
        Store.SaveEncounter("g", Group("g"), "");
        var draft = Store.SaveCampaign("c", Campaign("nothing", CampaignStatus.Draft), "");
        var published = Store.SaveCampaign("c", Campaign("nothing", CampaignStatus.Published), draft.Revision);
        Directory.CreateDirectory(Path.Combine(_directory, "campaigns"));
        File.WriteAllText(Path.Combine(_directory, "campaigns", "torn.json"), "{");

        Assert.Equal(SaveStatus.Saved, draft.Status);
        Assert.Equal(SaveStatus.Refused, published.Status);
        Assert.Single(Store.Read().Content.Encounters);
        Assert.Empty(Store.Playable().Campaigns);
    }

    [Fact]
    public void An_encounter_in_use_cannot_be_deleted()
    {
        var group = Store.SaveEncounter("g", Group("g"), "");
        Store.SaveCampaign("c", Campaign("g", CampaignStatus.Draft), "");

        Assert.Equal(SaveStatus.Refused, Store.DeleteEncounter("g", group.Revision).Status);
    }

    [Fact]
    public void A_saved_campaign_is_played_to_the_end_and_can_be_replayed()
    {
        Store.SaveEncounter("g", Group("g"), "");
        Store.SaveCampaign("c", Campaign("g", CampaignStatus.Published), "");
        var saved = Store.Read();
        var draft = new DraftContent(
            saved.Content.Encounters.Select(e => Element(StageContentFiles.Write(e))).ToList(), null,
            saved.Content.Campaigns.Select(c => Element(StageContentFiles.Write(c))).ToList());
        var service = new GmService(Data, Battles, Store);

        var response = service.Play(
            new PlayRequest(draft, new[] { new PartyMember(Battles.Builds[0].Id, 3, 3) }, "campaign", 1, "c", Replay: 2),
            out var problem);

        Assert.Null(problem);
        Assert.True(response!.Completed);
        Assert.Equal(3, response.Stages.Count);
        Assert.NotEmpty(response.Replay!.Events);
        Assert.Single(Store.Playable().Campaigns);
    }
}
