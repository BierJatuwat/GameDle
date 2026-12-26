namespace IdleRpg.Core;

/// <summary>Basis point arithmetic: 10000 = 100%.</summary>
public static class Bp
{
    public const int One = 10000;

    /// <summary>value * bp / 10000, rounded down (toward negative infinity).</summary>
    public static long Mul(long value, int bp)
    {
        var product = checked(value * bp);
        var quotient = product / One;
        return product % One < 0 ? quotient - 1 : quotient;
    }
}
