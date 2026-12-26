namespace IdleRpg.Sim;

/// <summary>One comparison: the favoured build must clear the preset faster than the other.</summary>
public sealed record GateCheck(
    string Preset, string Faster, string Slower, int NeededBp, bool UsedDamagePerSecond, int GainBp, bool Passed);

/// <summary>Task 08's question: do area and single-target builds excel at different stages?</summary>
public static class Gate
{
    public const int Stage = 5;
    public const int Fights = 500;

    // Below this win rate clear time says little, so damage per second is compared instead.
    private const int MinWinRateBp = 5000;

    private static readonly (string Preset, string Faster, string Slower, int NeededBp)[] Checks =
    {
        ("swarm", "fighter-aoe", "fighter-single", 2500),
        ("swarm", "sorcerer-aoe", "sorcerer-single", 2500),
        ("single", "fighter-single", "fighter-aoe", 1000),
        ("single", "sorcerer-single", "sorcerer-aoe", 1000),
    };

    /// <summary>
    /// Gain is the share of the slower build's time that the faster one saves. With damage per
    /// second, the time for equal damage is its inverse.
    /// </summary>
    public static IReadOnlyList<GateCheck> Judge(IReadOnlyList<CellReport> cells)
    {
        CellReport Cell(string build, string preset) =>
            cells.FirstOrDefault(c => c.Build == build && c.Preset == preset)
            ?? throw new ArgumentException($"The gate needs build '{build}' on preset '{preset}'.");

        return Checks.Select(check =>
        {
            var fast = Cell(check.Faster, check.Preset);
            var slow = Cell(check.Slower, check.Preset);
            var useDps = fast.WinRateBp < MinWinRateBp || slow.WinRateBp < MinWinRateBp;
            var (part, whole) = useDps
                ? (slow.DamagePerSecond, fast.DamagePerSecond)
                : (fast.MedianClearMs!.Value, (long)slow.MedianClearMs!.Value);
            var gain = whole == 0 ? 0 : (int)((whole - part) * 10000 / whole);
            return new GateCheck(
                check.Preset, check.Faster, check.Slower, check.NeededBp, useDps, gain, gain >= check.NeededBp);
        }).ToList();
    }
}
