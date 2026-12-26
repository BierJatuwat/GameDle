using IdleRpg.Core;

namespace IdleRpg.Tests;

public class NumericsTests
{
    [Fact]
    public void Pcg32_matches_reference_values()
    {
        // pcg32_srandom(42, 54) from the reference PCG implementation.
        var rng = new Pcg32(42, 54);
        var values = Enumerable.Range(0, 5).Select(_ => rng.NextUInt()).ToArray();

        Assert.Equal(new uint[] { 0xa15c02b7, 0x7b47f409, 0xba1d3330, 0x83d2f293, 0xbfa4784b }, values);
    }

    [Fact]
    public void Pcg32_same_seed_same_sequence()
    {
        var a = new Pcg32(123, 7);
        var b = new Pcg32(123, 7);
        for (var i = 0; i < 1000; i++)
        {
            Assert.Equal(a.NextUInt(), b.NextUInt());
        }
    }

    [Fact]
    public void Different_stream_gives_different_sequence()
    {
        var a = new Pcg32(123, 1);
        var b = new Pcg32(123, 2);

        Assert.NotEqual(
            Enumerable.Range(0, 5).Select(_ => a.NextUInt()).ToArray(),
            Enumerable.Range(0, 5).Select(_ => b.NextUInt()).ToArray());
    }

    [Fact]
    public void NextInt_covers_the_inclusive_range()
    {
        var rng = new Pcg32(1);
        var seen = new HashSet<int>();
        for (var i = 0; i < 1000; i++)
        {
            var value = rng.NextInt(-2, 2);
            Assert.InRange(value, -2, 2);
            seen.Add(value);
        }

        Assert.Equal(5, seen.Count);
    }

    [Fact]
    public void NextInt_handles_the_full_int_range()
    {
        var rng = new Pcg32(42, 54);

        Assert.Equal(unchecked((int)(0xa15c02b7u + 0x80000000u)), rng.NextInt(int.MinValue, int.MaxValue));
    }

    [Fact]
    public void Certain_outcomes_consume_no_roll()
    {
        var rng = new Pcg32(42, 54);

        Assert.False(rng.Roll(0));
        Assert.True(rng.Roll(10000));
        Assert.Equal(5, rng.NextInt(5, 5));
        Assert.Equal(0xa15c02b7u, rng.NextUInt());
    }

    [Theory]
    [InlineData(100, 6000, 60)]
    [InlineData(99, 5000, 49)]
    [InlineData(-99, 5000, -50)]
    [InlineData(3_000_000_000L, 10000, 3_000_000_000L)]
    public void Bp_multiplies_and_rounds_down(long value, int bp, long expected)
    {
        Assert.Equal(expected, Bp.Mul(value, bp));
    }
}
