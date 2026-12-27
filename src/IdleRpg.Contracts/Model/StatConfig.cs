using System.Collections.Generic;

namespace IdleRpg.Core;

/// <summary>The six stats a character puts points into.</summary>
public enum StatId { Str, Agi, Vit, Int, Dex, Luk }

// What one point of each stat gives. Bp fields are basis points; Centi fields are hundredths.
public sealed record StrEffect(int PAtkBp, int HpBp);

public sealed record AgiEffect(int AttackSpeedBp, int EvasionBp, int CooldownSpeedBp);

public sealed record VitEffect(int HpBp, int ArmorCenti, int MagicResistCenti, int StatusResistBp);

public sealed record IntEffect(int MAtkBp, int MaxMpBp, int MpRegenBp);

public sealed record DexEffect(int AccuracyBp, int StatusPowerBp, int VarianceMinBp);

public sealed record LukEffect(int CritChanceBp, int CritDamageBp, int DropChanceBp);

/// <summary>
/// Character level and stat rules. A stat point bought within the n-th bracket of BracketSize
/// costs BracketCosts[n] stat points.
/// </summary>
public sealed record StatConfig(
    int PointsPerLevel,
    int MaxCharacterLevel,
    int StatCap,
    int BracketSize,
    IReadOnlyList<int> BracketCosts,
    StrEffect Str,
    AgiEffect Agi,
    VitEffect Vit,
    IntEffect Int,
    DexEffect Dex,
    LukEffect Luk);
