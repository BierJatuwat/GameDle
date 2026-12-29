using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Tests;

public class ContentTests
{
    private static readonly GameData Data = GameData.Load(TestPaths.GameData);

    private static readonly ContentValidator Validator =
        new(Data.Enemies, Data.Combat.Board, Data.Stage.MaxEnemiesOnBoard);

    private static Encounter Group(string id, params EncounterEnemy[] enemies) =>
        new(1, id, id, "", new[] { new EncounterWave(0, enemies) });

    private static Campaign Campaign(params CampaignStage[] stages) =>
        new(1, "c", "c", "", "", CampaignStatus.Published, 1, 4, 1, stages);

    private static List<string> Errors(StageContent content) =>
        Validator.Validate(content).Where(i => i.Level == IssueLevel.Error).Select(i => i.Code).ToList();

    private static StageContent Of(Route? route, params Encounter[] encounters) =>
        new(encounters, route, Array.Empty<Campaign>());

    [Fact]
    public void Unknown_enemies_and_bad_cells_are_errors()
    {
        var group = Group(
            "g",
            new EncounterEnemy("dragon", 1),
            new EncounterEnemy("grunt", 2) { Cells = new[] { HexCell.FromOffset(1, 6), HexCell.FromOffset(1, 6) } },
            new EncounterEnemy("grunt", 1) { Cells = new[] { HexCell.FromOffset(1, 2) } });

        Assert.Equal(new[] { "unknown-enemy", "cell-repeated", "cell-outside" }, Errors(Of(null, group)));
    }

    [Theory]
    [InlineData(2, 10, "gap")]
    [InlineData(12, 20, "gap")]
    [InlineData(10, 20, "overlap")]
    public void Segments_must_follow_each_other(int from, int to, string code)
    {
        var choice = new[] { new RouteChoice("a", "g", 0) };
        var first = from == 2 ? Array.Empty<RouteSegment>() : new[] { new RouteSegment(1, 10, choice) };
        var route = new Route(1, first.Append(new RouteSegment(from, to, choice)).ToList(), Array.Empty<RouteOverride>());

        Assert.Contains(code, Errors(Of(route, Group("g", new EncounterEnemy("grunt", 1)))));
    }

    [Fact]
    public void More_than_the_board_holds_is_a_warning_and_more_than_60_an_error()
    {
        var content = Of(null, Group("g", new EncounterEnemy("grunt", 15)), Group("h", new EncounterEnemy("grunt", 61)));
        var issues = Validator.Validate(content);

        Assert.Contains(issues, i => i.Code == "over-board" && i.Level == IssueLevel.Warning && i.Path == "encounters/g/waves/0");
        Assert.Equal(new[] { "too-many-enemies" }, Errors(content));
    }

    [Fact]
    public void A_broken_campaign_is_not_offered_and_the_others_are()
    {
        var good = Campaign(new CampaignStage("1", "", "g", 1, 0));
        var bad = good with { Id = "d", Stages = new[] { new CampaignStage("1", "", "nothing", 1, 0) } };
        var draft = good with { Id = "e", Status = CampaignStatus.Draft };
        var content = new StageContent(new[] { Group("g", new EncounterEnemy("grunt", 1)) }, null, new[] { good, bad, draft });
        var issues = Validator.Validate(content);

        Assert.True(ContentValidator.CampaignPlayable(good, issues));
        Assert.False(ContentValidator.CampaignPlayable(bad, issues));
        Assert.False(ContentValidator.CampaignPlayable(draft, issues));
    }

    [Theory]
    [InlineData("../route")]
    [InlineData("A")]
    [InlineData("")]
    public void Ids_that_are_not_safe_file_names_are_refused(string id) => Assert.False(ContentValidator.IsId(id));

    [Fact]
    public void Content_reads_back_as_it_was_written_and_a_broken_file_is_set_aside()
    {
        var directory = Directory.CreateTempSubdirectory("content").FullName;
        Directory.CreateDirectory(Path.Combine(directory, "encounters"));
        var group = Group("g", new EncounterEnemy("grunt", 2) { LevelOffset = 1, Cells = new[] { HexCell.FromOffset(2, 6) } });
        var text = StageContentFiles.Write(group);
        File.WriteAllText(Path.Combine(directory, "encounters", "g.json"), text);
        File.WriteAllText(Path.Combine(directory, "encounters", "bad.json"), "{ not json");

        var (content, broken) = StageContentFiles.Load(directory);

        Assert.Equal(text, StageContentFiles.Write(Assert.Single(content.Encounters)));
        Assert.Equal("encounters/bad.json", Assert.Single(broken).File);
        Directory.Delete(directory, true);
    }
}
