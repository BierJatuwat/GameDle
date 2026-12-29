using IdleRpg.Data;

namespace IdleRpg.Tests;

/// <summary>Drafts and history lie in the data folder without being part of the data (task 40).</summary>
public class AuthoringFolderTests
{
    [Fact]
    public void Neither_the_version_nor_the_tables_see_drafts_or_history()
    {
        var folder = Path.Combine(Path.GetTempPath(), "authoring-" + Path.GetRandomFileName());
        try
        {
            foreach (var file in Directory.GetFiles(TestPaths.GameData, "*", SearchOption.AllDirectories))
            {
                var to = Path.Combine(folder, Path.GetRelativePath(TestPaths.GameData, file));
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                File.Copy(file, to);
            }

            var source = new FileContentSource(folder);
            var (version, rows) = (ContentVersion.Of(source), TableConverter.Convert(source)["documents"].Rows.Count);
            foreach (var sub in new[] { "drafts/items", "history/items" })
            {
                Directory.CreateDirectory(Path.Combine(folder, sub));
                File.WriteAllText(Path.Combine(folder, sub, "one.json"), "{\"id\":\"one\"}");
            }

            Assert.Equal(version, ContentVersion.Of(source));
            Assert.Equal(rows, TableConverter.Convert(source)["documents"].Rows.Count);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }
}
