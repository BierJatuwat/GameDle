using IdleRpg.Data;

namespace IdleRpg.Tests;

/// <summary>Drafts and history lie in the data folder without being part of the data (task 40).</summary>
public class AuthoringFolderTests
{
    [Fact]
    public void Drafts_and_history_are_carried_along_without_being_the_data()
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
            var version = ContentVersion.Of(source);
            foreach (var sub in new[] { "drafts/items", "history/items" })
            {
                Directory.CreateDirectory(Path.Combine(folder, sub));
                File.WriteAllText(Path.Combine(folder, sub, "one.json"), "[{\"id\":\"one\"}]");
            }

            Assert.Equal(version, ContentVersion.Of(source));
            var back = new TableContentSource(TableConverter.Convert(source));
            Assert.Equal(source.Keys("drafts"), back.Keys("drafts"));
            Assert.Equal("[{\"id\":\"one\"}]", back.Read("history/items/one.json").Text.Trim());
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }
}
