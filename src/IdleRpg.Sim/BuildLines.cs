using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Sim;

/// <summary>
/// Which line a build belongs to (task 44): one class, or one pair of them. A build of three classes counts
/// as its two highest; equals go to the class listed first in the data.
/// </summary>
public static class BuildLines
{
    public static IReadOnlyList<string> All(IReadOnlyList<ClassId> classes) => classes.Select(c => c.ToString())
        .Concat(classes.SelectMany((a, i) => classes.Skip(i + 1).Select(b => $"{a}+{b}")))
        .ToList();

    public static string Of(IReadOnlyList<ClassId> classes, IReadOnlyList<ClassId> history)
    {
        var top = classes
            .Select(c => (Class: c, Levels: history.Count(h => h == c)))
            .Where(c => c.Levels > 0)
            .OrderByDescending(c => c.Levels)
            .Take(2)
            .Select(c => c.Class)
            .ToList();
        // A pair is written in the order of the data, whichever has more levels.
        return top.Count == 1 ? top[0].ToString() : string.Join('+', classes.Where(top.Contains));
    }

    /// <summary>The classes a line is named after.</summary>
    public static IReadOnlyList<ClassId> Parts(string line) =>
        line.Split('+').Select(n => new ClassId(n)).ToList();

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
