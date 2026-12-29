using IdleRpg.Data;
using IdleRpg.Sim;

namespace IdleRpg.Tests;

/// <summary>Data to tables and back changes nothing about the game (task 34).</summary>
public sealed class TableRoundTripTests
{
    private static readonly FileContentSource Files = new(TestPaths.GameData);

    private static readonly ContentTables Tables = TableConverter.Convert(Files);

    private static readonly TableContentSource Back = new(Tables);

    private static string Fights(IContentSource source) => Snapshot.Run(
        GameData.Load(source),
        BuildFile.Load(source, "definitions/character/builds/test-builds.json")
            .Concat(BuildFile.Load(source, "definitions/character/builds/companion-builds.json"))
            .ToList());

    [Fact]
    public void Every_document_comes_back()
    {
        Assert.Equal(
            Files.Keys("").Where(k => k.EndsWith(".json") || k.EndsWith(".csv")),
            Back.Keys(""));
        Assert.Equal(ContentVersion.Of(Files), ContentVersion.Of(Back));
        Assert.Equal(ContentVersion.Of(Files), Tables.ContentVersion);
    }

    [Fact]
    public void The_game_from_the_tables_fights_the_same_fights() => Assert.Equal(Fights(Files), Fights(Back));

    [Fact]
    public void Groups_stages_and_campaigns_are_the_same()
    {
        static List<string> Written(IContentSource source)
        {
            var (content, broken) = StageContentFiles.Load(source, StableIds.ContentUnder);
            Assert.Empty(broken);
            return content.Encounters.Select(StageContentFiles.Write)
                .Concat(content.Campaigns.Select(StageContentFiles.Write))
                .Append(StageContentFiles.Write(content.Route!))
                .ToList();
        }

        Assert.Equal(Written(Files), Written(Back));
    }

    [Fact]
    public void Each_kind_of_data_fills_its_tables()
    {
        // Nothing has been retired yet.
        Assert.Equal(new[] { "retired_ids" }, Tables.All.Where(t => t.Rows.Count == 0).Select(t => t.Name));
        Assert.All(Tables.All, t => Assert.Equal("content_version", t.Columns[0].Name));
        Assert.All(Tables.All, t => Assert.All(t.Rows, row => Assert.Equal(Tables.ContentVersion, row[0])));

        var data = GameData.Load(Files);
        Assert.Equal(data.Skills.Count + data.ItemSkills.Count, Tables["skills"].Rows.Count);
        Assert.Equal(data.Items.Items.Count, Tables["items"].Rows.Count);
        Assert.Equal(data.Items.Items.Sum(i => i.Rows.Count), Tables["item_rows"].Rows.Count);
        Assert.Equal(data.Enemies.Count, Tables["enemies"].Rows.Count);
        Assert.Contains(Tables["item_skills"].Rows, r => (string)r[2]! == "fireball");
        Assert.All(Tables["item_requirements"].Rows, r => Assert.NotNull(r[3]));
    }

    [Fact]
    public void Values_have_the_types_of_their_columns()
    {
        foreach (var table in Tables.All)
        {
            foreach (var row in table.Rows)
            {
                for (var i = 0; i < row.Length; i++)
                {
                    var type = table.Columns[i].Type;
                    Assert.True(
                        row[i] is null
                            || (type is ColumnType.Text or ColumnType.Jsonb && row[i] is string)
                            || (type == ColumnType.Integer && row[i] is int)
                            || (type == ColumnType.Bigint && row[i] is long)
                            || (type == ColumnType.Boolean && row[i] is bool),
                        $"{table.Name}.{table.Columns[i].Name}");
                }
            }
        }
    }
}
