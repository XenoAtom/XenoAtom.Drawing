using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Tests.Colors;

/// <summary>The conversions of <see cref="Half"/> against the casts of .NET. The CI runs these tests with vectors and without.</summary>
[TestClass]
public sealed class HalfKernelTests
{
    [TestMethod]
    public void ToSingle_OfAllNumbers()
    {
        for (var bits = 0; bits < 65536; bits++)
        {
            var expected = (float)BitConverter.UInt16BitsToHalf((ushort)bits);
            var result = HalfKernels.ToSingle(Vector128.Create((uint)bits, 0, 0x3C00, 0x8000));
            Assert.AreEqual(Vector128.Create(expected, 0, 1, -0.0f).AsUInt32().WithElement(0, 0u), result.AsUInt32().WithElement(0, 0u));
            AssertSame(expected, result[0], $"{bits:X4}");
            var wide = HalfKernels.ToSingle(Vector128.Create((ushort)0, 0, 0, 0, (ushort)bits, 0, 0x3C00, 0x8000));
            Assert.AreEqual(result.AsUInt32(), wide.GetUpper().AsUInt32());
        }

        static void AssertSame(float expected, float result, string message)
        {
            Assert.AreEqual(float.IsNaN(expected), float.IsNaN(result), message);
            Assert.IsTrue(float.IsNaN(expected) || BitConverter.SingleToUInt32Bits(expected) == BitConverter.SingleToUInt32Bits(result), message);
        }
    }

    [TestMethod]
    public void ToHalf_RoundsToTheNearest()
    {
        // Each number that is a half, the middle to the next one, and the neighbors of both.
        for (var bits = 0; bits < 0x7C00; bits++)
        {
            var value = (float)BitConverter.UInt16BitsToHalf((ushort)bits);
            var middle = bits == 0x7BFF ? 65520f : (value + (float)BitConverter.UInt16BitsToHalf((ushort)(bits + 1))) / 2;
            Check(value, float.BitIncrement(value), middle, float.BitDecrement(middle));
            Check(float.BitIncrement(middle), -value, -middle, -float.BitIncrement(middle));
        }
        Check(float.MaxValue, float.MinValue, float.PositiveInfinity, float.NegativeInfinity);
        Check(float.Epsilon, -float.Epsilon, float.NaN, -float.NaN);

        var random = new Random(3);
        for (var i = 0; i < 1_000_000; i++)
        {
            Check(Next(), Next(), Next(), Next());
        }

        float Next() => BitConverter.Int32BitsToSingle(random.Next(int.MinValue, int.MaxValue));

        static void Check(float a, float b, float c, float d)
        {
            var source = Vector128.Create(a, b, c, d);
            var other = Vector128.Create(d, c, b, a);
            var result = HalfKernels.ToFiniteHalf(source, other);
            Assert.AreEqual(result, HalfKernels.ToFiniteHalf(Vector256.Create(source, other)));
            Assert.AreEqual(result, Vector128.Shuffle(result, Vector128.Create((ushort)7, 6, 5, 4, 3, 2, 1, 0)));
            for (var i = 0; i < 4; i++)
            {
                // Each NaN keeps its sign.
                var expected = float.IsNaN(source[i])
                    ? (ushort)(float.IsNegative(source[i]) ? 0xFE00 : 0x7E00)
                    : BitConverter.HalfToUInt16Bits((Half)Math.Clamp(source[i], -65504, 65504));
                if (expected != result[i])
                {
                    Assert.Fail($"{source[i]:R} is {BitConverter.UInt16BitsToHalf(result[i])} instead of {BitConverter.UInt16BitsToHalf(expected)}.");
                }
            }
        }
    }
}
