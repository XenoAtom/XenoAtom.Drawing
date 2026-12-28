using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Tests;

/// <summary>
/// What the values compute with vectors, against the methods of .NET for one number. All bits are compared, so that a zero with the wrong sign is
/// an error. The code under test is optimized at once, because each processor has instructions of its own.
/// </summary>
[TestClass]
public sealed class VectorHelperTests
{
    private const MethodImplOptions Optimized = MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization;

    private static readonly double[] s_numbers =
    [
        0.0, -0.0, 1, -1, 0.5, -0.5, 1.9, -1.9, 2.5, Math.PI, 1e-300, -1e-300, double.Epsilon, -double.Epsilon, 1e300, -1e300, double.MaxValue, double.MinValue,
        double.PositiveInfinity, double.NegativeInfinity, double.NaN, BitConverter.UInt64BitsToDouble(0x7FF8_0000_0000_007B), BitConverter.UInt64BitsToDouble(0xFFF8_0000_0000_0001),
        BitConverter.UInt64BitsToDouble(0x7FF0_0000_0000_0001), float.Epsilon, -float.Epsilon,
        int.MaxValue, int.MinValue, int.MaxValue + 0.5, int.MaxValue + 1.0, int.MinValue - 0.5, int.MinValue - 1.0, uint.MaxValue, long.MaxValue, long.MinValue,
    ];

    [TestMethod]
    public void MinAndMax_AreThoseOfMath()
    {
        foreach (var x in s_numbers)
        {
            foreach (var y in s_numbers)
            {
                var (left, right) = (Vector128.Create(x, y), Vector128.Create(y, x));
                Same(Math.Min(x, y), Math.Min(y, x), Min(left, right), $"minimum of {x} and {y}");
                Same(Math.Max(x, y), Math.Max(y, x), Max(left, right), $"maximum of {x} and {y}");
                Same(Math.Min(x, y), Math.Max(x, y), Vector128.Create(Min(x, y), Max(x, y)), $"{x} and {y}");

                var (a, b) = ((float)x, (float)y);
                var (min, max) = (Min(Vector128.Create(a, b, b, 1), Vector128.Create(b, a, 1, b)), Max(Vector128.Create(a, b, b, 1), Vector128.Create(b, a, 1, b)));
                Same(MathF.Min(a, b), MathF.Min(b, a), Vector128.Create((double)min[0], min[1]), $"minimum of {a} and {b}");
                Same(MathF.Max(a, b), MathF.Max(b, a), Vector128.Create((double)max[0], max[1]), $"maximum of {a} and {b}");
                Same(MathF.Min(b, 1), MathF.Min(1, b), Vector128.Create((double)min[2], min[3]), $"minimum of {b} and 1");
                Same(MathF.Max(b, 1), MathF.Max(1, b), Vector128.Create((double)max[2], max[3]), $"maximum of {b} and 1");
            }
        }

        // The bits of a NaN are not the same on all processors.
        static void Same(double first, double second, Vector128<double> actual, string message)
        {
            Assert.AreEqual(BitConverter.DoubleToInt64Bits(double.IsNaN(first) ? double.NaN : first), BitConverter.DoubleToInt64Bits(double.IsNaN(actual[0]) ? double.NaN : actual[0]), message);
            Assert.AreEqual(BitConverter.DoubleToInt64Bits(double.IsNaN(second) ? double.NaN : second), BitConverter.DoubleToInt64Bits(double.IsNaN(actual[1]) ? double.NaN : actual[1]), message);
        }
    }

    [TestMethod]
    public void Conversions_AreThoseOfCSharp()
    {
        foreach (var x in s_numbers)
        {
            foreach (var y in s_numbers)
            {
                var value = Vector128.Create(x, y);
                var integers = ToInt32(value);
                Assert.AreEqual(((int)x, (int)y), (integers[0], integers[1]), $"{x} and {y}");
                Assert.AreEqual(Vector128.Create((double)integers[0], integers[1]), ToDouble(integers));

                var singles = NarrowLower(value);
                Same((float)x, singles[0]);
                Same((float)y, singles[1]);
            }
        }

        static void Same(float expected, float actual)
            => Assert.AreEqual(BitConverter.SingleToInt32Bits(float.IsNaN(expected) ? float.NaN : expected), BitConverter.SingleToInt32Bits(float.IsNaN(actual) ? float.NaN : actual));
    }

    [TestMethod]
    public void AllTrue_NeedsEveryLane()
    {
        for (var mask = 0; mask < 16; mask++)
        {
            var lanes = Vector128.Create(mask & 1, mask & 2, mask & 4, mask & 8);
            var comparison = Vector128.GreaterThan(lanes, Vector128<int>.Zero).AsSingle();
            var isLowerTrue = (mask & 3) == 3;
            var isUpperTrue = (mask & 12) == 12;
            Assert.AreEqual(isLowerTrue && isUpperTrue, IsAllTrue(comparison), $"{mask}");
            Assert.AreEqual(mask == 0, IsNoneTrue(comparison), $"{mask}");
            Assert.AreEqual(isLowerTrue, IsLowerTrue(comparison), $"{mask}");

            var two = Vector128.GreaterThan(Vector128.Create((long)(mask & 1), mask & 2), Vector128<long>.Zero).AsDouble();
            Assert.AreEqual(isLowerTrue, IsAllTrue(two), $"{mask}");
            Assert.AreEqual((mask & 3) == 0, IsNoneTrue(two), $"{mask}");
        }
    }

    [TestMethod]
    public void Comparisons_LookAtTheRightLanes()
    {
        foreach (var x in s_numbers)
        {
            foreach (var y in s_numbers)
            {
                var comparison = Vector128.LessThan(Vector128.Create(x, y), Vector128.Create(y, x));
                Assert.AreEqual(x < y, IsTrue0(comparison));
                Assert.AreEqual(y < x, IsTrue1(comparison));

                // The upper halves are different, and must not change the result.
                var (a, b) = ((float)x, (float)y);
                Assert.AreEqual(a.Equals(b), EqualsLower(Vector128.Create(a, b, 1, 2), Vector128.Create(b, a, 3, 4)), $"{a} and {b}");
                Assert.AreEqual(a.Equals(b), EqualsLower(Vector128.Create(a, 7, 1, 2), Vector128.Create(b, 7, 3, 4)), $"{a} and {b}");
                Assert.AreEqual(a.Equals(b), EqualsLower(Vector128.Create(7, a, 1, 2), Vector128.Create(7, b, 3, 4)), $"{a} and {b}");
            }
        }
    }

    [TestMethod]
    public void Lanes_AreMovedAsTheirNamesSay()
    {
        var (a, b) = (Vector128.Create(2.0, 3.0), Vector128.Create(5.0, 7.0));
        Assert.AreEqual(Vector128.Create(2.0, 2.0), VectorHelper.RepeatFirst(a));
        Assert.AreEqual(Vector128.Create(3.0, 3.0), VectorHelper.RepeatSecond(a));
        Assert.AreEqual(Vector128.Create(3.0, 2.0), VectorHelper.Swap(a));
        Assert.AreEqual(Vector128.Create(2.0, 5.0), VectorHelper.ZipLower(a, b));
        Assert.AreEqual(Vector128.Create(3.0, 7.0), VectorHelper.ZipUpper(a, b));
        Assert.AreEqual(Vector128.Create(2.0, 5.0), VectorHelper.JoinLower(a, b));
        Assert.AreEqual(Vector128.Create(2.0, 7.0), VectorHelper.Combine(a, b));
        Assert.AreEqual(Vector128.Create(5.0, 12.0), VectorHelper.SumPairs(a, b));
        Assert.AreEqual(Vector128.Create(-1.0, -2.0), VectorHelper.SubtractPairs(a, b));
        Assert.AreEqual(Vector128.Create(10.0, 15.0), VectorHelper.MultiplyByFirst(a, b));
        Assert.AreEqual(Vector128.Create(14.0, 21.0), VectorHelper.MultiplyBySecond(a, b));
        Assert.AreEqual(Vector128.Create(2 * 5.0 + 3 * 11.0, 2 * 7.0 + 3 * 13.0), VectorHelper.MultiplyRow(a, b, Vector128.Create(11.0, 13.0)));
        Assert.AreEqual(Vector128.Create(3, 4, 3, 4), VectorHelper.RepeatUpper(Vector128.Create(1, 2, 3, 4)));
    }

    [MethodImpl(Optimized)]
    private static Vector128<double> Min(Vector128<double> left, Vector128<double> right) => VectorHelper.Min(left, right);

    [MethodImpl(Optimized)]
    private static Vector128<double> Max(Vector128<double> left, Vector128<double> right) => VectorHelper.Max(left, right);

    [MethodImpl(Optimized)]
    private static Vector128<float> Min(Vector128<float> left, Vector128<float> right) => VectorHelper.Min(left, right);

    [MethodImpl(Optimized)]
    private static Vector128<float> Max(Vector128<float> left, Vector128<float> right) => VectorHelper.Max(left, right);

    [MethodImpl(Optimized)]
    private static double Min(double left, double right) => VectorHelper.Min(left, right);

    [MethodImpl(Optimized)]
    private static double Max(double left, double right) => VectorHelper.Max(left, right);

    [MethodImpl(Optimized)]
    private static Vector128<int> ToInt32(Vector128<double> value) => VectorHelper.ToInt32(value);

    [MethodImpl(Optimized)]
    private static Vector128<double> ToDouble(Vector128<int> value) => VectorHelper.ToDouble(value);

    [MethodImpl(Optimized)]
    private static Vector128<float> NarrowLower(Vector128<double> value) => VectorHelper.NarrowLower(value);

    [MethodImpl(Optimized)]
    private static bool IsAllTrue<T>(Vector128<T> comparison) => VectorHelper.IsAllTrue(comparison);

    [MethodImpl(Optimized)]
    private static bool IsNoneTrue<T>(Vector128<T> comparison) => VectorHelper.IsAllTrue(~comparison);

    [MethodImpl(Optimized)]
    private static bool IsLowerTrue<T>(Vector128<T> comparison) => VectorHelper.IsLowerTrue(comparison);

    [MethodImpl(Optimized)]
    private static bool IsTrue0(Vector128<double> comparison) => VectorHelper.IsTrue(comparison, 0);

    [MethodImpl(Optimized)]
    private static bool IsTrue1(Vector128<double> comparison) => VectorHelper.IsTrue(comparison, 1);

    [MethodImpl(Optimized)]
    private static bool EqualsLower(Vector128<float> left, Vector128<float> right) => VectorHelper.EqualsLowerOrNaN(left, right);
}
