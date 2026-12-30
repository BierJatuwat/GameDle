using System.Xml.Linq;

namespace IdleRpg.Tests;

/// <summary>Which project may use which. A node only reaches another through contracts.</summary>
public class ArchitectureTests
{
    private static readonly string[] Nodes = { "Core", "Character", "Items", "Stages" };

    private static readonly Dictionary<string, string[]> Allowed = new()
    {
        ["Contracts"] = Array.Empty<string>(),
        ["Data"] = new[] { "Contracts" },
        ["Core"] = new[] { "Contracts" },
        ["Character"] = new[] { "Contracts" },
        ["Items"] = new[] { "Contracts" },
        ["Stages"] = new[] { "Contracts" },
        ["Sim"] = new[] { "Contracts", "Data" }.Concat(Nodes).ToArray(),
        // The web takes the simulator along and starts it as a program of its own (task 45).
        ["Web"] = new[] { "Contracts", "Data", "Sim" }.Concat(Nodes).ToArray(),
    };

    [Fact]
    public void Every_source_project_is_covered()
    {
        var found = Directory.EnumerateFiles(Path.Combine(TestPaths.Root, "src"), "*.csproj", SearchOption.AllDirectories)
            .Select(Name)
            .OrderBy(n => n, StringComparer.Ordinal);

        Assert.Equal(Allowed.Keys.OrderBy(n => n, StringComparer.Ordinal), found);
    }

    [Fact]
    public void Projects_only_reference_what_their_node_may()
    {
        var violations =
            from project in Allowed
            let path = Path.Combine(TestPaths.Root, "src", $"IdleRpg.{project.Key}", $"IdleRpg.{project.Key}.csproj")
            from reference in XDocument.Load(path).Descendants("ProjectReference")
            let target = Name(reference.Attribute("Include")!.Value.Replace('\\', Path.DirectorySeparatorChar))
            where !project.Value.Contains(target)
            select $"{project.Key} must not reference {target}";

        Assert.Empty(violations);
    }

    private static string Name(string csproj) =>
        Path.GetFileNameWithoutExtension(csproj)["IdleRpg.".Length..];
}
