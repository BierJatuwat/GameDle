namespace IdleRpg.Tests;

internal static class TestPaths
{
    /// <summary>The data files copied next to the test binaries.</summary>
    public static string Data => Path.Combine(AppContext.BaseDirectory, "data");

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
