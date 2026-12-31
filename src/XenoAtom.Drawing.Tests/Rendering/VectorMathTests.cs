using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Helpers;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Rendering;

/// <summary>Compares the functions for four numbers with the ones of <see cref="Math"/>.</summary>
[TestClass]
public sealed class VectorMathTests
{
    private static readonly float[] s_powers = [1 / 2.4f, 0.58333333f, 2.4f];

    [TestMethod]
    [DataRow(-14, 4, 3e-6)] // Colors
    [DataRow(-50, 50, 2e-5)]
    public void Pow_IsCloseToTheExactOne(int minExponent, int maxExponent, double error)
    {
        var random = new RandomNumbers(1);
        var worst = 0.0;
        for (var i = 0; i < 100_000; i++)
        {
            var value = (float)Math.ScaleB(random.Next(1, 2), minExponent + random.NextInt(maxExponent - minExponent));
            var power = s_powers[i % s_powers.Length];
            var result = GetAll(VectorMath.Pow(Vector128.Create(value), power));
            var exact = Math.Pow(value, power);
            worst = Math.Max(worst, Math.Abs(result - exact) / exact);
        }
        Assert.IsLessThan(error, worst);
        Assert.AreEqual(1f, GetAll(VectorMath.Pow(Vector128<float>.One, 2.4f)));
    }

    [TestMethod]
    public void AnglesAndPowersOfE_AreCloseToTheExactOnes()
    {
        const int count = 20_000;
        for (var i = 0; i <= count; i++)
        {
            var place = (float)i / count;
            var angle = (place * 2 - 1) * MathF.PI / 2;
            Assert.AreEqual(Math.Sin(angle), GetAll(VectorMath.Sin(Vector128.Create(angle))), 3e-7, $"{angle}");
            Assert.AreEqual(Math.Asin(place), GetAll(VectorMath.Asin(Vector128.Create(place))), 3e-7, $"{place}");
            var power = place * -80;
            Assert.AreEqual(1, GetAll(VectorMath.Exp(Vector128.Create(power))) / Math.Exp(power), 1e-5, $"{power}");
        }
        Assert.AreEqual((1f, 0f), (GetAll(VectorMath.Exp(default)), GetAll(VectorMath.Sin(default))));
    }

    [TestMethod]
    public void Srgb_IsCloseToTheExactOne()
    {
        for (var i = -40_000; i <= 40_000; i++)
        {
            var value = i / 20_000f;
            var size = Math.Abs((double)value);
            var light = size <= 0.04045 ? size / 12.92 : Math.Pow((size + 0.055) / 1.055, 2.4);
            var number = size <= 0.0031308 ? size * 12.92 : 1.055 * Math.Pow(size, 1 / 2.4) - 0.055;
            Assert.AreEqual(Math.CopySign(light, value), GetAll(VectorMath.DecodeSrgb(Vector128.Create(value))), 1e-5, $"{value}");
            Assert.AreEqual(Math.CopySign(number, value), GetAll(VectorMath.EncodeSrgb(Vector128.Create(value))), 2e-6, $"{value}");
        }
    }

    [TestMethod]
    public void LinesOfSrgb_AreCloseToTheExactCurve()
    {
        ref var lines = ref SrgbLines.Reference;
        var largest = 0.0;
        for (var bits = 0; bits < BitConverter.SingleToInt32Bits(1); bits += 1009)
        {
            var light = BitConverter.Int32BitsToSingle(bits);
            var number = light <= 0.0031308 ? light * 12.92 : 1.055 * Math.Pow(light, 1 / 2.4) - 0.055;
            largest = Math.Max(largest, Math.Abs(number - GetAll(SrgbLines.Encode(Vector128.Create(light), ref lines))));
        }
        Assert.IsLessThan(0.001 / 255, largest);

        // The ends are exact. Everything else is clipped, and no index is outside of the table.
        foreach (var (light, number) in ((float, float)[])[(0, 0), (-0f, 0), (1, 1), (float.Epsilon, 0), (-1, 0), (float.NegativeInfinity, 0), (float.NaN, 0), (1.0000001f, 1), (1e30f, 1), (float.PositiveInfinity, 1)])
        {
            Assert.AreEqual(number, GetAll(SrgbLines.Encode(Vector128.Create(light), ref lines)), 1e-40f, $"{light}");
        }
        var mixed = SrgbLines.Encode(Vector128.Create(1, float.NaN, 0.5f, -2), ref lines);
        Assert.AreEqual(Vector128.Create(1, 0, SrgbLines.Encode(Vector128.Create(0.5f), ref lines)[0], 0), mixed);
    }

    /// <summary>The colors of a wide color space, and of a picture with more light than white.</summary>
    [TestMethod]
    public void LinesOfSrgb_AreAlsoForLightOutsideOfZeroToOne()
    {
        ref var lines = ref SrgbLines.Reference;
        var largest = 0.0;
        for (var bits = 0; bits <= BitConverter.SingleToInt32Bits((float)Half.MaxValue); bits += 1009)
        {
            var light = BitConverter.Int32BitsToSingle(bits);
            var (number, result) = (light <= 0.0031308 ? light * 12.92 : 1.055 * Math.Pow(light, 1 / 2.4) - 0.055, GetAll(SrgbLines.EncodeSigned(Vector128.Create(light), ref lines)));
            Assert.AreEqual(-result, GetAll(SrgbLines.EncodeSigned(Vector128.Create(-light), ref lines)));
            Assert.IsTrue(light > 1 || result == GetAll(SrgbLines.Encode(Vector128.Create(light), ref lines)), $"{light}");
            largest = Math.Max(largest, Math.Abs(number - result) / Math.Max(number, 1));
        }
        Assert.IsLessThan(0.002 / 255, largest);

        // No index is outside of the table.
        foreach (var (light, number) in ((float, float)[])[(0, 0), (1, 1), (-1, -1), (65536, 107.1f), (1e30f, 107.1f), (float.PositiveInfinity, 107.1f), (float.NegativeInfinity, -107.1f)])
        {
            Assert.AreEqual(number, GetAll(SrgbLines.EncodeSigned(Vector128.Create(light), ref lines)), Math.Abs(number) > 1 ? 0.1f : 0, $"{light}");
        }
        Assert.IsTrue(float.IsFinite(GetAll(SrgbLines.EncodeSigned(Vector128.Create(float.NaN), ref lines))));
    }

    [TestMethod]
    public void LinesOfSrgbDecode_AreCloseToTheExactCurve()
    {
        ref var lines = ref SrgbLines.DecodeReference;
        var largest = 0.0;
        for (var bits = 0; bits <= BitConverter.SingleToInt32Bits(108f); bits += 1009)
        {
            var number = BitConverter.Int32BitsToSingle(bits);
            var exact = number <= 0.04045 ? number / 12.92 : Math.Pow((number + 0.055) / 1.055, 2.4);
            var result = GetAll(SrgbLines.DecodeSigned(Vector128.Create(number), ref lines));
            Assert.AreEqual(-result, GetAll(SrgbLines.DecodeSigned(Vector128.Create(-number), ref lines)));
            largest = Math.Max(largest, Math.Abs(exact - result) / Math.Max(exact, 1));
        }
        Assert.IsLessThan(0.05 / 255, largest, $"max relative error = {largest}");

        // Exact at 0 and 1, symmetric for negative values, and no index is outside of the table.
        foreach (var (number, light) in ((float, float)[])[(0, 0), (1, 1), (-1, -1), (108, 66800f), (1e30f, 66800f), (float.PositiveInfinity, 66800f), (float.NegativeInfinity, -66800f)])
        {
            Assert.AreEqual(light, GetAll(SrgbLines.DecodeSigned(Vector128.Create(number), ref lines)), Math.Abs(light) > 1 ? 500f : 0, $"{number}");
        }
        Assert.IsTrue(float.IsFinite(GetAll(SrgbLines.DecodeSigned(Vector128.Create(float.NaN), ref lines))));
    }

    [TestMethod]
    public void Turns_AreTheOnesOfTheAngle()
    {
        var random = new RandomNumbers(2);
        for (var i = 0; i < 100_000; i++)
        {
            float x = (float)random.NextFinite(), y = i % 5 == 0 ? x * (float)random.Next(-2, 2) : (float)random.NextFinite();
            var exact = Math.Atan2(y, x) / Math.Tau;
            Assert.AreEqual(exact < 0 ? exact + 1 : exact, GetAll(VectorMath.GetTurns(Vector128.Create(x), Vector128.Create(y))), 3e-7, $"{x}, {y}");
        }

        // The axes are exact, and so are the lines between them.
        foreach (var (x, y, turns) in ((float, float, float)[])[(0, 0, 0), (3, 0, 0), (3, 3, 0.125f), (0, 3, 0.25f), (-3, 3, 0.375f), (-3, 0, 0.5f), (-3, -3, 0.625f), (0, -3, 0.75f), (3, -3, 0.875f)])
        {
            Assert.AreEqual(turns, GetAll(VectorMath.GetTurns(Vector128.Create(x), Vector128.Create(y))), $"{x}, {y}");
        }
    }

    [TestMethod]
    public void Results_HaveTheSameBitsOnEveryCpu()
    {
        // The numbers come from a Mac with ARM64, with and without its vectors. Functions that multiply and add in one step would give others.
        var random = new RandomNumbers(3);
        uint pow = 0, encoded = 0, lines = 0, decoded = 0, turns = 0, angles = 0;
        for (var i = 0; i < 20_000; i++)
        {
            Vector128<float> value = Vector128.Create((float)random.Next(1e-5, 4)), other = Vector128.Create((float)random.Next(-4, 4));
            Add(ref pow, VectorMath.Pow(value, s_powers[i % s_powers.Length]));
            Add(ref encoded, VectorMath.EncodeSrgb(other));
            Add(ref lines, SrgbLines.Encode(value * 0.25f, ref SrgbLines.Reference));
            Add(ref decoded, VectorMath.DecodeSrgb(other));
            Add(ref turns, VectorMath.GetTurns(other, value));
            Add(ref angles, VectorMath.Asin(value * 0.25f));
            Add(ref angles, VectorMath.Sin(other * 0.25f));
            Add(ref angles, VectorMath.Exp(other * value));
        }
        Assert.AreEqual((939263077u, 2488451516u, 2014691190u, 3112089005u, 369798280u, 3396015986u), (pow, encoded, lines, decoded, turns, angles));

        static void Add(ref uint sum, Vector128<float> result) => sum = (sum ^ BitConverter.SingleToUInt32Bits(GetAll(result))) * 16777619;
    }

    // The four results, which must be the same.
    private static float GetAll(Vector128<float> values)
    {
        Assert.AreEqual(Vector128.Create(values[0]).AsInt32(), values.AsInt32());
        return values[0];
    }
}
