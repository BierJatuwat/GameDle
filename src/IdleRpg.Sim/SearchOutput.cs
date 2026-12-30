using System.Text;
using IdleRpg.Data;

namespace IdleRpg.Sim;

/// <summary>Writes what a search found: every build named in a table, and a file of each.</summary>
public static class SearchOutput
{
    public static void Write(SearchResult result, string folder)
    {
        var builds = Path.Combine(folder, "builds");
        Directory.CreateDirectory(builds);
        var text = new StringBuilder()
            .Append("# Search\n\n")
            .Append($"The strongest found, not the strongest there is. Size {result.Options.Size.Name}, seed ")
            .Append($"{result.Options.Seed}, data {result.ContentVersion[..12]}. Scores are those of the search ")
            .Append("itself and are too high for the winners.\n");
        foreach (var search in result.Searches)
        {
            text.Append($"\n## {search.Preset}, {(search.WithCompanion ? "with" : "without")} a companion\n\n")
                .Append($"{search.Used} measurements.\n\n| line | stage | clear ms | build | companion |\n")
                .Append("|---|---|---|---|---|\n");
            foreach (var (line, found) in Score.Rank(
                search.Kept.Select(k => (k.Key, k.Value[0])), k => k.Item2.Score, k => k.Key))
            {
                File.WriteAllText(Path.Combine(builds, found.Build.Name + ".json"), BuildJson.Write(found.Build));
                text.Append($"| {line} | {found.Stage} | {found.ClearMs} | {found.Build.Name} | ")
                    .Append($"{BuildScorer.Label(found.Build.Companion)} |\n");
            }
        }

        File.WriteAllText(Path.Combine(folder, "search.md"), text.ToString());
    }
}
