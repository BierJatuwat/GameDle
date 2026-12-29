namespace IdleRpg.Tests;

/// <summary>The files the server is run from say what the program can read (task 41).</summary>
public sealed class DeployTests
{
    private static string Read(string name) =>
        File.ReadAllText(Path.Combine(TestPaths.Root, "deploy", name)).Replace("\r\n", "\n");

    // --content is looked for as an argument of its own, not joined with "=".
    [Fact]
    public void The_content_folder_is_given_the_way_the_program_reads_it()
    {
        Assert.Contains("- --content\n      - /team/data/content/stages\n", Read("compose.yml"));
        Assert.Contains("'--content', '/team/data/content/stages'", Read("update.ps1"));
    }

    [Fact]
    public void Nothing_in_the_update_pushes()
    {
        var run = Read("update.ps1").Split('\n').Where(line => !line.TrimStart().StartsWith("Write-Host", StringComparison.Ordinal));

        Assert.DoesNotContain(run, line => line.Contains("push", StringComparison.OrdinalIgnoreCase) && !line.TrimStart().StartsWith('#'));
    }

    [Fact]
    public void Only_the_owners_port_is_published_and_only_to_this_machine()
    {
        var compose = Read("compose.yml");

        Assert.Contains("\"127.0.0.1:5228:5228\"", compose);
        Assert.DoesNotContain("5229:", compose);
        Assert.Equal(1, compose.Split("ports:").Length - 1);
    }
}
