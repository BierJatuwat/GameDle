namespace IdleRpg.Tests;

internal static class TestPaths
{
    /// <summary>
    /// The tests' own frozen copy of the game data. Tests of how the game works read this, so tuning
    /// the numbers in data/ cannot break them.
    /// </summary>
    public static string Data => Path.Combine(AppContext.BaseDirectory, "fixtures");

    /// <summary>The data the game ships with, for the tests of the data itself.</summary>
    public static string GameData => Path.Combine(Root, "data");

    /// <summary>The repository root: the directory that holds the solution.</summary>
    public static string Root
    {
        get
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
}
