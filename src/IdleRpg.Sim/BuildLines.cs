using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Sim;

/// <summary>
/// Which line a build belongs to (task 44): one of the five classes, or one of the ten pairs. A build of
/// three classes counts as its two highest; equals go to the class listed first.
/// </summary>
public static class BuildLines
{
    public static IReadOnlyList<string> All { get; } = BuildGenerator.Classes.Select(c => c.ToString())
        .Concat(BuildGenerator.Classes.SelectMany((a, i) =>
            BuildGenerator.Classes.Skip(i + 1).Select(b => Name(a, b))))
        .ToList();

    public static string Name(ClassId a, ClassId b) => a < b ? $"{a}+{b}" : $"{b}+{a}";

    public static string Of(IReadOnlyList<ClassId> history)
    {
        var top = history.GroupBy(c => c)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key)
            .Select(g => g.Key)
            .Take(2)
            .ToList();
        return top.Count == 1 ? top[0].ToString() : Name(top[0], top[1]);
    }

    /// <summary>The classes a line is named after.</summary>
    public static IReadOnlyList<ClassId> Parts(string line) =>
        line.Split('+').Select(Enum.Parse<ClassId>).ToList();

    /// <summary>
    /// Whether two builds of one line are so alike that only the better is kept: the same weapon, and no more
    /// than this many equipped skills of the fuller one are missing from the other.
    /// </summary>
    public static bool Alike(GameData data, CharacterBuild a, CharacterBuild b, int maxDifferent)
    {
        var first = a.Loadout.Select(e => e.SkillId).ToHashSet(StringComparer.Ordinal);
        var shared = b.Loadout.Count(e => first.Contains(e.SkillId));
        return Math.Max(a.Loadout.Count, b.Loadout.Count) - shared <= maxDifferent && Weapon(data, a) == Weapon(data, b);
    }

    /// <summary>The kind of weapon in hand, "" with none.</summary>
    public static string Weapon(GameData data, CharacterBuild build) =>
        Wearing.Of(data.Items, build, data.Skills).Effects.Weapon ?? build.Weapon ?? "";
}
