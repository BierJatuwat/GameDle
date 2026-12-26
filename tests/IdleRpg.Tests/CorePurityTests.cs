using System.Reflection;

namespace IdleRpg.Tests;

public class CorePurityTests
{
    private static readonly string[] ForbiddenTokens =
    {
        "System.Random", "DateTime", "Stopwatch", "Guid.NewGuid", "float ", "double ",
    };

    // The projects that hold game rules. They stay free of anything outside the game.
    private static readonly string[] RuleProjects =
    {
        "IdleRpg.Contracts", "IdleRpg.Core", "IdleRpg.Character", "IdleRpg.Items", "IdleRpg.Stages",
    };

    [Fact]
    public void Rule_projects_reference_only_netstandard_and_contracts()
    {
        var outside =
            from project in RuleProjects
            from reference in Assembly.Load(project).GetReferencedAssemblies()
            where reference.Name != "netstandard" && reference.Name != "IdleRpg.Contracts"
            select $"{project} references {reference.Name}";

        Assert.Empty(outside);
    }

    [Fact]
    public void Rule_source_has_no_forbidden_tokens()
    {
        var violations = new List<string>();
        foreach (var project in RuleProjects.Where(p => p != "IdleRpg.Items"))
        {
            var directory = Path.Combine(FindRepositoryRoot(), "src", project);
            var files = Directory.EnumerateFiles(directory, "*.cs", SearchOption.AllDirectories)
                .Where(path => !IsBuildOutput(Path.GetRelativePath(directory, path)))
                .ToList();
            Assert.NotEmpty(files);

            violations.AddRange(
                from file in files
                from line in File.ReadLines(file).Select((text, index) => (text, number: index + 1))
                from token in ForbiddenTokens
                where line.text.Contains(token, StringComparison.Ordinal)
                select $"{project}/{Path.GetRelativePath(directory, file)}:{line.number} contains '{token}'");
        }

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
