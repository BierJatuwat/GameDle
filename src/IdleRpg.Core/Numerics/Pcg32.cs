using System;

namespace IdleRpg.Core;

/// <summary>PCG32 (XSH RR 64/32). The only source of randomness in Core.</summary>
public sealed class Pcg32
{
    private const ulong Multiplier = 6364136223846793005UL;

    private readonly ulong _increment;
    private ulong _state;

    public Pcg32(ulong seed, ulong stream = 0)
    {
        unchecked
        {
            _increment = (stream << 1) | 1UL;
            _state = 0;
            NextUInt();
            _state += seed;
            NextUInt();
        }
    }

    public uint NextUInt()
    {
        unchecked
        {
            var old = _state;
            _state = old * Multiplier + _increment;
            var xorShifted = (uint)(((old >> 18) ^ old) >> 27);
            var rotation = (int)(old >> 59);
            return (xorShifted >> rotation) | (xorShifted << (-rotation & 31));
        }
    }

    /// <summary>Uniform value in [min, maxInclusive]. Consumes nothing when only one value is possible.</summary>
    public int NextInt(int min, int maxInclusive)
    {
        if (maxInclusive < min)
        {
            throw new ArgumentOutOfRangeException(nameof(maxInclusive), "maxInclusive must be >= min.");
        }

        if (min == maxInclusive)
        {
            return min;
        }

        var range = (ulong)((long)maxInclusive - min) + 1;
        if (range > uint.MaxValue)
        {
            return unchecked((int)NextUInt() + min);
        }

        // Rejection sampling: discard the low values that would bias the modulo.
        var bound = (uint)range;
        var threshold = unchecked(0u - bound) % bound;
        uint value;
        do
        {
            value = NextUInt();
        }
        while (value < threshold);

        return (int)(min + (long)(value % bound));
    }

    /// <summary>True with probability bp / 10000. Certain outcomes do not consume a roll.</summary>
    public bool Roll(int bp)
    {
        if (bp <= 0)
        {
            return false;
        }

        if (bp >= Bp.One)
        {
            return true;
        }

        return NextInt(0, Bp.One - 1) < bp;
    }
}
