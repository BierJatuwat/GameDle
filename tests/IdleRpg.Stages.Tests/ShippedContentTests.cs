using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Tests;

public class ShippedContentTests
{
    private static readonly GameData Data = GameData.Load(TestPaths.GameData);

    private static readonly string Directory_ = Path.Combine(TestPaths.GameData, "content", "stages");

    private static readonly (StageContent Content, IReadOnlyList<BrokenContent> Broken) Loaded =
        StageContentFiles.Load(Directory_);

    [Fact]
    public void Shipped_content_reads_and_has_no_issue()
    {
        var validator = new ContentValidator(Data.Enemies, Data.Combat.Board, Data.Stage.MaxEnemiesOnBoard);

        Assert.Empty(Loaded.Broken);
        Assert.Empty(validator.Validate(Loaded.Content));
    }

    [Fact]
    public void It_covers_every_enemy_and_has_a_fight_of_two_waves()
    {
        var used = Loaded.Content.Encounters.SelectMany(e => e.Waves).SelectMany(w => w.Enemies).Select(e => e.Enemy);

        Assert.True(Loaded.Content.Encounters.Count >= 8);
        Assert.Empty(Data.Enemies.Select(e => e.Id).Except(used));
        Assert.Contains(Loaded.Content.Encounters, e => e.Waves.Count == 2);
    }

    [Fact]
    public void The_route_runs_to_30_with_bosses_and_the_campaign_has_5_stages()
    {
        var route = Loaded.Content.Route!;
        var campaign = Assert.Single(Loaded.Content.Campaigns);

        Assert.Equal(new[] { 1, 11, 21 }, route.Segments.Select(s => s.From));
        Assert.Equal(30, route.Segments[^1].To);
        Assert.Equal(new[] { 10, 20, 30 }, route.Overrides.Select(o => o.Stage));
        Assert.Equal((CampaignStatus.Published, 1, 4, 5), (campaign.Status, campaign.PartyMin, campaign.PartyMax, campaign.Stages.Count));
    }

    [Fact]
    public void Files_are_in_the_form_the_game_master_page_writes()
    {
        string Text(string name) => File.ReadAllText(Path.Combine(Directory_, name)).Replace("\r\n", "\n");

        Assert.All(Loaded.Content.Encounters, e => Assert.Equal(StageContentFiles.Write(e), Text($"encounters/{e.Id}.json")));
        Assert.All(Loaded.Content.Campaigns, c => Assert.Equal(StageContentFiles.Write(c), Text($"campaigns/{c.Id}.json")));
        Assert.Equal(StageContentFiles.Write(Loaded.Content.Route!), Text("route.json"));
    }
}
