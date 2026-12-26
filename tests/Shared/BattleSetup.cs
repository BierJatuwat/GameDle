using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Tests;

/// <summary>Builds fights for tests on top of the real combat config.</summary>
internal static class BattleSetup
{
    public static readonly CombatConfig Config = GameData.Load(TestPaths.Data).Combat;

    public static HexCell At(int col, int row) => HexCell.FromOffset(col, row);

    public static UnitStats Stats(
        int hp = 500, int atk = 60, int range = 1, int intervalMs = 1500, int moveMs = 500,
        int evasionBp = 0, int accuracyBp = 9000) =>
        new(hp, atk, atk, accuracyBp, evasionBp, Armor: 0, MagicResist: 0, CritChanceBp: 500,
            CritDamageBp: 15000, range, intervalMs, moveMs);

    public static UnitSpec Player(
        HexCell? cell, UnitStats? stats = null, Behavior behavior = Behavior.Frontline,
        params UnitTag[] tags) =>
        new(Side.Player, "hero", stats ?? Stats(), behavior, AtkType.P, tags, cell);

    public static UnitSpec Enemy(
        HexCell? cell, UnitStats? stats = null, Behavior behavior = Behavior.Frontline) =>
        new(Side.Enemy, "grunt", stats ?? Stats(), behavior, AtkType.P, Array.Empty<UnitTag>(), cell);

    public static BattleInput Input(
        IReadOnlyList<UnitSpec> units, ulong seed = 1,
        IReadOnlyList<UnitSpec>? reserves = null, int maxEnemies = 14) =>
        new(Config, units, reserves ?? Array.Empty<UnitSpec>(), new[] { 5, 6, 7 }, maxEnemies, seed);

    public static BattleResult Run(params UnitSpec[] units) => BattleEngine.Run(Input(units));
}
