using System.Runtime.InteropServices;

namespace libmdbx.Tests;

/// <summary>Compares the C# implementations with the native ones.</summary>
public class KeysTests
{
    private const int RandomCount = 100_000;

    [DllImport("mdbx")]
    private static extern ulong mdbx_key_from_jsonInteger(long value);

    [DllImport("mdbx")]
    private static extern ulong mdbx_key_from_double(double value);

    [DllImport("mdbx")]
    private static extern uint mdbx_key_from_float(float value);

    [DllImport("mdbx")]
    private static extern ulong mdbx_key_from_int64(long value);

    [DllImport("mdbx")]
    private static extern uint mdbx_key_from_int32(int value);

    [Test]
    public async Task JsonInteger_MatchesNative()
    {
        var mismatches = Integers()
            .Where(x => Keys.FromJsonInteger(x) != mdbx_key_from_jsonInteger(x))
            .Take(10);

        await Assert.That(string.Join(", ", mismatches)).IsEqualTo("");
    }

    [Test]
    public async Task Int64_MatchesNative()
    {
        var mismatches = Integers()
            .Where(x => Keys.FromInt64(x) != mdbx_key_from_int64(x))
            .Take(10);

        await Assert.That(string.Join(", ", mismatches)).IsEqualTo("");
    }

    [Test]
    public async Task Int32_MatchesNative()
    {
        var mismatches = Integers()
            .Select(x => unchecked((int)x))
            .Concat([int.MinValue, int.MaxValue])
            .Where(x => Keys.FromInt32(x) != mdbx_key_from_int32(x))
            .Take(10);

        await Assert.That(string.Join(", ", mismatches)).IsEqualTo("");
    }

    [Test]
    public async Task Double_MatchesNative()
    {
        // Random bit patterns cover subnormals, infinities and NaNs too.
        var mismatches = Integers()
            .Select(BitConverter.Int64BitsToDouble)
            .Concat([0.0, -0.0, 1.5, -1.5, double.Epsilon, double.MinValue, double.MaxValue,
                double.NegativeInfinity, double.PositiveInfinity, double.NaN])
            .Where(x => Keys.FromDouble(x) != mdbx_key_from_double(x))
            .Take(10);

        await Assert.That(string.Join(", ", mismatches)).IsEqualTo("");
    }

    [Test]
    public async Task Float_MatchesNative()
    {
        var mismatches = Integers()
            .Select(x => BitConverter.Int32BitsToSingle(unchecked((int)x)))
            .Concat([0f, -0f, 1.5f, -1.5f, float.Epsilon, float.MinValue, float.MaxValue,
                float.NegativeInfinity, float.PositiveInfinity, float.NaN])
            .Where(x => Keys.FromFloat(x) != mdbx_key_from_float(x))
            .Take(10);

        await Assert.That(string.Join(", ", mismatches)).IsEqualTo("");
    }

    [Test]
    public async Task Keys_PreserveOrderOfValues()
    {
        double[] values = [double.NegativeInfinity, double.MinValue, -2, -1.5, -double.Epsilon, 0, double.Epsilon,
            1.5, 2, double.MaxValue, double.PositiveInfinity];

        var keys = values.Select(Keys.FromDouble).ToArray();

        await Assert.That(keys.SequenceEqual(keys.Order())).IsTrue();
        await Assert.That(Keys.FromJsonInteger(-2)).IsEqualTo(Keys.FromDouble(-2));
        await Assert.That(Keys.FromJsonInteger(2)).IsEqualTo(Keys.FromDouble(2));
    }

    /// <summary>Boundary values, neighbours of every power of two (rounding cases) and random values.</summary>
    private static IEnumerable<long> Integers()
    {
        yield return 0;
        yield return long.MinValue;
        yield return long.MaxValue;

        for (var bit = 0; bit < 63; bit++)
        {
            for (var delta = -1025L; delta <= 1025; delta++)
            {
                var value = unchecked((1L << bit) + delta);
                yield return value;
                yield return unchecked(-value);
            }
        }

        var random = new Random(42);
        var buffer = new byte[sizeof(long)];
        for (var i = 0; i < RandomCount; i++)
        {
            random.NextBytes(buffer);
            var value = BitConverter.ToInt64(buffer);

            yield return value;
            // Values of smaller magnitudes.
            yield return value >> random.Next(64);
        }
    }
}
