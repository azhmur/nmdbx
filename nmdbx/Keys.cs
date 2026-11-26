using System.Diagnostics.CodeAnalysis;
using System.Numerics;

namespace libmdbx;

/// <summary>
/// Value-to-Key functions to avoid using custom comparators, ported from libmdbx.
/// The resulting keys are ordered as unsigned integers the same way as the source values,
/// so they are intended for tables with <see cref="MDBX_db_flags.MDBX_INTEGERKEY"/>.
/// </summary>
/// <remarks>
/// <see cref="FromJsonInteger"/> builds keys which are comparable with keys created by
/// <see cref="FromDouble"/>. So this allows mixing <see cref="long"/> and IEEE754 double values in one index
/// for JSON-numbers with restriction for integer numbers range corresponding to RFC-7159, i.e. [-2^53+1, 2^53-1].
/// See bottom of page 6 at https://tools.ietf.org/html/rfc7159
/// </remarks>
[SuppressMessage("Style", "IDE1006:Naming Styles", Justification = "Same names as in libmdbx")]
public static class Keys
{
    private const ulong Bias64 = 0x8000000000000000;
    private const uint Bias32 = 0x80000000;

    private const int DoubleMantissaSize = 52;
    private const int DoubleExponentBias = 0x3FF;
    private const ulong DoubleImplicitLead = 0x0010000000000000;
    private const ulong DoubleMantissaMax = 0x001FFFFFFFFFFFFF;

    public static ulong FromJsonInteger(long json_integer)
    {
        if (json_integer == 0)
        {
            return Bias64;
        }

        // Wraps around for long.MinValue, giving its correct magnitude.
        var magnitude = unchecked((ulong)(json_integer > 0 ? json_integer : -json_integer));

        var shift = BitOperations.LeadingZeroCount(magnitude) - (64 - DoubleMantissaSize - 1);
        ulong mantissa;
        if (shift >= 0)
        {
            mantissa = magnitude << shift;
        }
        else
        {
            mantissa = RoundMantissa(magnitude, shift);
            if (mantissa > DoubleMantissaMax)
            {
                mantissa = RoundMantissa(magnitude, --shift);
            }
        }

        var exponent = (ulong)(DoubleExponentBias + DoubleMantissaSize - shift);
        var absolute = (exponent << DoubleMantissaSize) + (mantissa - DoubleImplicitLead);

        return json_integer > 0 ? Bias64 + absolute : Bias64 - 1 - absolute;
    }

    public static ulong FromDouble(double ieee754_64bit)
    {
        var bits = BitConverter.DoubleToInt64Bits(ieee754_64bit);

        return unchecked(bits < 0 ? ulong.MaxValue - (ulong)bits : (ulong)bits + Bias64);
    }

    public static uint FromFloat(float ieee754_32bit)
    {
        var bits = BitConverter.SingleToInt32Bits(ieee754_32bit);

        return unchecked(bits < 0 ? uint.MaxValue - (uint)bits : (uint)bits + Bias32);
    }

    public static ulong FromInt64(long i64) => unchecked(Bias64 + (ulong)i64);

    public static uint FromInt32(int i32) => unchecked(Bias32 + (uint)i32);

    /// <summary>Shifts right by -shift bits, rounding half to even.</summary>
    private static ulong RoundMantissa(ulong value, int shift)
    {
        shift = -shift;
        var half = 1UL << (shift - 1);
        var leastSignificantBit = 1 & (value >> shift);
        var tieToEven = 1 ^ leastSignificantBit;

        return (value + half - tieToEven) >> shift;
    }
}
