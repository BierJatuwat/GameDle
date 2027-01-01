using System.Text.Json;
using System.Text.RegularExpressions;
using IdleRpg.Core;
using IdleRpg.Data;
using IdleRpg.Web;

namespace IdleRpg.Tests;

/// <summary>Every mechanic has its words, and every number in them is the game's own (task 52).</summary>
public class GlossaryTests
{
    private static readonly GameData Data = GameData.Load(TestPaths.Data);

    private static readonly GlossaryPage Page = Glossary.Of(Data, new FileContentSource(TestPaths.GameData));

    private static IEnumerable<string> Covered => Page.Terms.SelectMany(t => t.Covers);

    [Fact]
    public void Every_gauge_subclass_status_and_stat_is_explained()
    {
        var wanted = Data.ClassTiers.Gauges.Select(g => "gauge:" + g.Id)
            .Concat(Data.ClassTiers.Gauges.SelectMany(g => g.Uses).Select(u => "use:" + u.Id))
            .Concat(Enum.GetNames<StatusId>().Select(s => "status:" + s))
            .Concat(Enum.GetNames<StatId>().Select(s => "stat:" + s));

        Assert.Empty(wanted.Except(Covered));
    }

    [Fact]
    public void The_general_words_of_the_task_are_there()
    {
        var ids = Page.Terms.Select(t => t.Id).ToList();

        Assert.Empty(new[] { "capacity", "rank", "awake", "cooldown", "cast", "interrupt", "aoe", "proc" }.Except(ids));
        Assert.Equal(ids.Count, ids.Distinct().Count());
        Assert.All(Page.Terms, t => Assert.Contains(Page.Categories, c => c.Id == t.Category));
    }

    [Fact]
    public void Every_value_a_text_names_exists()
    {
        Assert.All(Page.Terms, t => Assert.DoesNotContain("{", t.Summary + t.Detail));
    }

    [Fact]
    public void No_number_is_typed_into_a_text()
    {
        using var file = JsonDocument.Parse(File.ReadAllText(Path.Combine(TestPaths.GameData, Glossary.Key)));

        foreach (var term in file.RootElement.GetProperty("terms").EnumerateArray())
        {
            var text = term.GetProperty("summary").GetString() + " " + term.GetProperty("detail").GetString();
            Assert.DoesNotMatch("[0-9]", Regex.Replace(text, @"\{[^}]*\}", ""));
        }
    }
}
