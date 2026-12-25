using System.Reflection;

namespace IdleRpg.Tests;

public class CorePurityTests
{
    private static readonly string[] ForbiddenTokens =
    {
        "System.Random", "DateTime", "Stopwatch", "Guid.NewGuid", "float ", "double ",
    };

    [Fact]
    public void Core_references_only_netstandard()
    {
        var references = Assembly.Load("IdleRpg.Core")
            .GetReferencedAssemblies()
            .Select(a => a.Name);

        Assert.All(references, name => Assert.Equal("netstandard", name));
    }

    [Fact]
    public void Core_source_has_no_forbidden_tokens()
    {
        var coreDir = Path.Combine(FindRepositoryRoot(), "src", "IdleRpg.Core");
        var files = Directory.EnumerateFiles(coreDir, "*.cs", SearchOption.AllDirectories)
            .Where(path => !IsBuildOutput(Path.GetRelativePath(coreDir, path)))
            .ToList();
        Assert.NotEmpty(files);

        var violations =
            from file in files
            from line in File.ReadLines(file).Select((text, index) => (text, number: index + 1))
            from token in ForbiddenTokens
            where line.text.Contains(token, StringComparison.Ordinal)
            select $"{Path.GetRelativePath(coreDir, file)}:{line.number} contains '{token}'";

        Assert.Empty(violations);
    }

    private static bool IsBuildOutput(string relativePath)
    {
        var top = relativePath.Split(Path.DirectorySeparatorChar)[0];
        return top is "bin" or "obj";
    }

    private static string FindRepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "IdleRpg.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("IdleRpg.slnx not found above the test directory.");
    }
}
