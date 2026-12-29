namespace IdleRpg.Sim;

/// <summary>
/// How good a build did: the highest stage it passes, and how fast it clears that one (task 43). Clear time
/// is null when it passes no stage.
/// </summary>
public readonly record struct Score(int Stage, int? ClearMs)
{
    /// <summary>Negative when the first is the better score.</summary>
    public static int Compare(Score a, Score b) =>
        a.Stage != b.Stage ? b.Stage.CompareTo(a.Stage)
        : (a.ClearMs ?? int.MaxValue).CompareTo(b.ClearMs ?? int.MaxValue);

    /// <summary>The one order every ranking uses: best first, and equals by name.</summary>
    public static IReadOnlyList<T> Rank<T>(IEnumerable<T> items, Func<T, Score> score, Func<T, string> name) =>
        items.OrderBy(score, Comparer<Score>.Create(Compare)).ThenBy(name, StringComparer.Ordinal).ToList();
}
