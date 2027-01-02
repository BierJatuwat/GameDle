using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Sim;

/// <summary>
/// Which line a build belongs to (task 53): every class it has at least one level of, in the order of the data.
/// </summary>
public static class BuildLines
{
    /// <summary>Every set of one class up to the most, smallest first; most 0 is no limit.</summary>
    public static IReadOnlyList<string> All(IReadOnlyList<ClassId> classes, int most = RunPlan.StandardMaxClasses)
    {
        most = most <= 0 ? classes.Count : Math.Min(most, classes.Count);
        var lines = new List<string>();
        var picked = new List<ClassId>();
        void Pick(int from, int left)
        {
            if (left == 0)
            {
                lines.Add(string.Join('+', picked));
                return;
            }

            for (var i = from; i <= classes.Count - left; i++)
            {
                picked.Add(classes[i]);
                Pick(i + 1, left - 1);
                picked.RemoveAt(picked.Count - 1);
            }
        }

        for (var size = 1; size <= most; size++)
        {
            Pick(0, size);
        }

        return lines;
    }

    public static string Of(IReadOnlyList<ClassId> classes, IReadOnlyList<ClassId> history) =>
        string.Join('+', classes.Where(history.Contains));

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
