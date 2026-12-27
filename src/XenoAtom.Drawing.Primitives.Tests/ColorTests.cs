using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Helpers;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests;

/// <summary>Colors against the definitions and the published values of CSS Color 4.</summary>
[TestClass]
public sealed class ColorTests
{
    // The curve of sRGB as the specification writes it, not as the library does.
    private static double Decode(double value) => value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);

    [TestMethod]
    public void Tables_AreTheCurveOfSrgb()
    {
        for (var i = 0; i < 256; i++)
        {
            Assert.AreEqual((float)Decode(i / 255.0), SrgbTables.Linear[i], $"{i}");
            Assert.AreEqual((float)(i / 255.0), SrgbTables.Alpha[i], $"{i}");
        }

        // The sum grows with the low bits, so the first and the last number of each piece, and those around a threshold, say all.
        var value = 0;
        for (var i = 0; i < SrgbTables.Steps.Length; i++)
        {
            var first = SrgbTables.LowestBits + ((uint)i << SrgbTables.BucketShift);
            var next = first + (1u << SrgbTables.BucketShift);
            Check(first, value += value < 255 && GetThreshold(value + 1) == first ? 1 : 0);
            if (value < 255 && GetThreshold(value + 1) is var threshold && threshold < next)
            {
                Check(threshold - 1, value);
                Check(threshold, ++value);
            }
            Check(next - 1, value);

            void Check(uint bits, int expected) => Assert.AreEqual((uint)expected, SrgbTables.Steps[i] + bits >> SrgbTables.BucketShift, $"{i}, {bits:X}");
        }
        Assert.AreEqual(255, value);
        Assert.AreEqual((SrgbTables.HighestBits - SrgbTables.LowestBits >> SrgbTables.BucketShift) + 1, (uint)SrgbTables.Steps.Length);
    }

    // The bits of the first float that is rounded to a value.
    private static uint GetThreshold(int value)
    {
        var middle = Decode((value - 0.5) / 255);
        var threshold = (float)middle;
        return BitConverter.SingleToUInt32Bits(threshold >= middle ? threshold : MathF.BitIncrement(threshold));
    }

    [TestMethod]
    public void EightBits_SurviveTheRoundTrip()
    {
        for (var i = 0; i < 256; i++)
        {
            // Each number has another value, so that no two can be exchanged.
            var color = new ColorRgba8((byte)i, (byte)(i + 50), (byte)(i + 100), (byte)(i + 150));
            Color linear = color;
            Assert.AreEqual(color, (ColorRgba8)linear);
            Assert.AreEqual((float)Decode(color.R / 255.0), linear.R);
            Assert.AreEqual((float)Decode(color.G / 255.0), linear.G);
            Assert.AreEqual((float)Decode(color.B / 255.0), linear.B);
            Assert.AreEqual((float)(color.A / 255.0), linear.A);
            Assert.AreEqual(linear, Color.FromSrgb(color.R, color.G, color.B, color.A));
            Assert.AreEqual(linear.WithAlpha(1), Color.FromSrgb(color.R, color.G, color.B));
        }
    }

    [TestMethod]
    public void EightBits_ChangeExactlyAtTheMiddle()
    {
        for (var i = 1; i < 256; i++)
        {
            var threshold = BitConverter.UInt32BitsToSingle(GetThreshold(i));
            var below = MathF.BitDecrement(threshold);
            Assert.AreEqual(new ColorRgba8((byte)i, (byte)(i - 1), (byte)i, 255), (ColorRgba8)Color.FromLinear(threshold, below, threshold));
            Assert.AreEqual(new ColorRgba8((byte)(i - 1), (byte)i, (byte)(i - 1), 255), (ColorRgba8)Color.FromLinear(below, threshold, below));

            // The alpha has no curve. The product with 255 is exact here, but not with float: it would move some of these to the other side.
            var alpha = (float)((i - 0.5) / 255);
            while (alpha * 255.0 < i - 0.5)
            {
                alpha = MathF.BitIncrement(alpha);
            }
            while (MathF.BitDecrement(alpha) * 255.0 >= i - 0.5)
            {
                alpha = MathF.BitDecrement(alpha);
            }
            Assert.AreEqual(i, ((ColorRgba8)Color.FromLinear(0, 0, 0, alpha)).A);
            Assert.AreEqual(i - 1, ((ColorRgba8)Color.FromLinear(0, 0, 0, MathF.BitDecrement(alpha))).A);
        }

        var random = new RandomNumbers(1);
        for (var i = 0; i < 100_000; i++)
        {
            var color = Color.FromLinear(Next(), Next(), Next(), Next());
            var expected = new ColorRgba8(Encode(color.R), Encode(color.G), Encode(color.B), (byte)Math.Round(color.A * 255.0));
            Assert.AreEqual(expected, (ColorRgba8)color, color.ToString("G9", null));
        }

        // As many dark colors as light ones.
        float Next() => (float)Math.Pow(random.Next(0, 1), 1 + random.NextInt(6));

        static byte Encode(double value) => (byte)Math.Round(255 * (value <= 0.0031308 ? value * 12.92 : 1.055 * Math.Pow(value, 1 / 2.4) - 0.055));
    }

    [TestMethod]
    [DataRow(float.NaN, 0)]
    [DataRow(float.NegativeInfinity, 0)]
    [DataRow(-1f, 0)]
    [DataRow(-0f, 0)]
    [DataRow(float.Epsilon, 0)]
    [DataRow(1f, 255)]
    [DataRow(1.0000001f, 255)]
    [DataRow(1000f, 255)]
    [DataRow(float.MaxValue, 255)]
    [DataRow(float.PositiveInfinity, 255)]
    public void EightBits_ClipOtherNumbers(float value, int expected)
    {
        var number = (byte)expected;
        Assert.AreEqual(new ColorRgba8(number, 0, 0, 0), (ColorRgba8)Color.FromLinear(value, 0, 0, 0));
        Assert.AreEqual(new ColorRgba8(0, number, 0, 0), (ColorRgba8)Color.FromLinear(0, value, 0, 0));
        Assert.AreEqual(new ColorRgba8(0, 0, number, 0), (ColorRgba8)Color.FromLinear(0, 0, value, 0));
        Assert.AreEqual(new ColorRgba8(0, 0, 0, number), (ColorRgba8)Color.FromLinear(0, 0, 0, value));

        // Enough colors for vectors of each width.
        var colors = new Color[7];
        var result = new ColorRgba8[7];
        Array.Fill(colors, Color.FromLinear(value, 0.5f, value, value));
        Color.ToSrgb(colors, result);
        CollectionAssert.AreEqual(Enumerable.Repeat(new ColorRgba8(number, 188, number, number), 7).ToArray(), result);
    }

    [TestMethod]
    public void ManyColors_GiveWhatASingleOneGives()
    {
        var random = new RandomNumbers(2);
        var untouched = Color.FromLinear(1, 2, 3, 4);
        var untouched8 = new ColorRgba8(1, 2, 3, 4);
        for (var count = 0; count <= 70; count++)
        {
            var colors = new ColorRgba8[count];
            var linear = new Color[count];
            for (var i = 0; i < count; i++)
            {
                colors[i] = new((byte)random.NextInt(256), (byte)random.NextInt(256), (byte)random.NextInt(256), (byte)random.NextInt(256));
                linear[i] = random.NextInt(3) == 0
                    ? Color.FromLinear((float)random.NextAny(), (float)random.NextAny(), (float)random.NextAny(), (float)random.NextAny())
                    : Color.FromLinear((float)random.Next(0, 1), (float)random.Next(0, 1), (float)random.Next(0, 1), (float)random.Next(0, 1));
            }

            // The space after the result stays as it is.
            var toLinear = new Color[count + 3];
            var toSrgb = new ColorRgba8[count + 3];
            Array.Fill(toLinear, untouched);
            Array.Fill(toSrgb, untouched8);
            Color.FromSrgb(colors, toLinear);
            Color.ToSrgb(linear, toSrgb);
            for (var i = 0; i < count + 3; i++)
            {
                Assert.AreEqual(i < count ? colors[i] : untouched, toLinear[i], $"{i} of {count}");
                Assert.AreEqual(i < count ? (ColorRgba8)linear[i] : untouched8, toSrgb[i], $"{i} of {count}");
            }
        }
    }

    [TestMethod]
    public void ManyColors_AreExactForAllNumbers()
    {
        // The vectors of one color use the tables, which another test proves. Wider ones compute the curve: here with each number that is not
        // cut off, for the colors and for the alpha.
        if (!Vector256.IsHardwareAccelerated)
        {
            return;
        }

        const int count = 1 << 16;
        Parallel.For(0x3900, 0x3F81, high =>
        {
            var colors = new Color[count];
            var result = new ColorRgba8[count];
            for (var i = 0; i < count; i++)
            {
                var number = BitConverter.Int32BitsToSingle(high << 16 | i);
                colors[i] = Color.FromLinear(number, number, number, number);
            }
            Color.ToSrgb(colors, result);
            for (var i = 0; i < count; i++)
            {
                if (result[i] != (ColorRgba8)colors[i])
                {
                    Assert.Fail($"{colors[i].R:G9}: {result[i]} and not {(ColorRgba8)colors[i]}");
                }
            }
        });
    }

    [TestMethod]
    public void ManyColors_RefuseWrongSpans()
    {
        var colors = new Color[8];
        var colors8 = new ColorRgba8[8];
        Assert.AreEqual("result", Assert.ThrowsExactly<ArgumentException>(() => Color.FromSrgb(colors8, colors.AsSpan(1))).ParamName);
        Assert.AreEqual("result", Assert.ThrowsExactly<ArgumentException>(() => Color.ToSrgb(colors, colors8.AsSpan(1))).ParamName);
        Assert.AreEqual("result", Assert.ThrowsExactly<ArgumentException>(() => Color.FromSrgb(AsColors8(colors)[..2], colors)).ParamName);
        Assert.AreEqual("result", Assert.ThrowsExactly<ArgumentException>(() => Color.ToSrgb(colors.AsSpan(0, 2), AsColors8(colors))).ParamName);

        // One byte in common, at the end of each one.
        var bytes = new byte[20];
        Assert.ThrowsExactly<ArgumentException>(() => Color.FromSrgb(MemoryMarshal.Cast<byte, ColorRgba8>(bytes.AsSpan(15, 4)), MemoryMarshal.Cast<byte, Color>(bytes)));
        Assert.ThrowsExactly<ArgumentException>(() => Color.ToSrgb(MemoryMarshal.Cast<byte, Color>(bytes), MemoryMarshal.Cast<byte, ColorRgba8>(bytes.AsSpan(15, 4))));
        Color.FromSrgb(MemoryMarshal.Cast<byte, ColorRgba8>(bytes.AsSpan(16, 4)), MemoryMarshal.Cast<byte, Color>(bytes));

        // Side by side is no overlap, and neither is nothing.
        Color.FromSrgb(AsColors8(colors)[..4], colors.AsSpan(1));
        Color.FromSrgb([], []);
        Color.ToSrgb([], []);

        static Span<ColorRgba8> AsColors8(Color[] colors) => MemoryMarshal.Cast<Color, ColorRgba8>(colors);
    }

    [TestMethod]
    public void ManyColors_CanHaveMoreThanTwoGigabytes()
    {
        // The spans claim more memory than there is, and nothing touches it. A source with colors could really be in there, so it is empty.
        var color = new Color[1];
        Color.FromSrgb([], MemoryMarshal.CreateSpan(ref color[0], 1 << 27));
        var color8 = new ColorRgba8[1];
        Color.ToSrgb([], MemoryMarshal.CreateSpan(ref color8[0], 1 << 29));
    }

    [TestMethod]
    public void ManyColors_AllocateNothing()
    {
        var colors = new Color[100];
        var colors8 = new ColorRgba8[100];
        var before = 0L;
        for (var i = 0; i < 2; i++)
        {
            before = GC.GetAllocatedBytesForCurrentThread();
            Color.FromSrgb(colors8, colors);
            Color.ToSrgb(colors, colors8);
        }
        Assert.AreEqual(before, GC.GetAllocatedBytesForCurrentThread());
    }

    [TestMethod]
    public void OtherSpaces_GiveThePublishedValues()
    {
        // The same colors in several spaces, from the examples of CSS Color 4. Each tolerance is what the examples differ by among each other:
        // some have three digits, and those with five agree to four. OtherSpaces_FollowTheirDefinition has the strict check.
        AreClose(Color.FromSrgb(0x76, 0x54, 0xCD), Color.FromOklab(0.5443237f, 0.0681665f, -0.1656703f), 1e-5);
        AreClose(Color.FromLinear(0.435, 0.017, 0.055), Color.FromEncodedSrgb(0.691, 0.139, 0.259), 1e-3);
        AreClose(Color.FromLinear(1, 0, 0), Color.FromDisplayP3(0.91748756f, 0.20028681f, 0.13856059f), 1e-6);
        AreClose(Color.FromOklch(0.65f, 0.15f, 270), Color.FromDisplayP3(0.445f, 0.529f, 0.891f), 2e-3);
        AreClose(Color.FromOklch(0.65f, 0.15f, 270), Color.FromRec2020(0.522f, 0.557f, 0.892f), 2e-3);
        AreClose(Color.FromOklch(0.65f, 0.25f, 270), Color.FromDisplayP3(0.3731f, 0.4673f, 1.105f), 2e-3);
        AreClose(Color.FromOklch(0.65f, 0.25f, 270), Color.FromRec2020(0.4929f, 0.5062f, 1.094f), 2e-3);
        AreClose(Color.FromOklch(0.65, 0.25, 270), Color.FromEncodedSrgb(0.3475, 0.4707, 1.146), 2e-3);
        AreClose(Color.FromEncodedSrgb(0.41587, 0.503670, 0.36664), Color.FromDisplayP3(0.43313, 0.50108, 0.37950), 5e-5);
        AreClose(Color.FromEncodedSrgb(0.41587, 0.503670, 0.36664), Color.FromRec2020(0.47428, 0.52316, 0.41425), 5e-5);
        AreClose(Color.FromRec2020(0.42053f, 0.979780f, 0.00579f), Color.FromDisplayP3(-0.350289f, 1.00707f, -0.144209f), 5e-5);
        AreClose(Color.FromRec2020(0.54f, 0.9f, 0), Color.FromOklch(0.8072f, 0.3296f, 141.6f), 2e-3);
        AreClose(Color.FromRec2020(0.54f, 0.9f, 0), Color.FromDisplayP3(0.3265f, 0.9165f, -0.1262f), 5e-4);
        Assert.AreEqual("#6c88ea", ((ColorRgba8)Color.FromOklch(0.65f, 0.15f, 270)).ToString());
        Assert.AreEqual(265.1f, Color.FromLinear(0.5f, 1, 3).ToOklch().HueDegrees, 0.05f);
    }

    [TestMethod]
    public void OtherSpaces_FollowTheirDefinition()
    {
        // Through XYZ, from the primaries of each space and the white of D65. The library goes the short way.
        var srgb = ToXyz(0.64, 0.33, 0.30, 0.60, 0.15, 0.06);
        var p3 = ToXyz(0.680, 0.320, 0.265, 0.690, 0.150, 0.060);
        var rec2020 = ToXyz(0.708, 0.292, 0.170, 0.797, 0.131, 0.046);

        // Published with CSS Color 4.
        double[] xyzToLms =
        [
            0.8190224379967030, 0.3619062600528904, -0.1288737815209879,
            0.0329836539323885, 0.9292868615863434, 0.0361446663506424,
            0.0481771893596242, 0.2642395317527308, 0.6335478284694309,
        ];
        double[] lmsToOklab =
        [
            0.2104542683093140, 0.7936177747023054, -0.0040720430116193,
            1.9779985324311684, -2.4285922420485799, 0.4505937096174110,
            0.0259040424655478, 0.7827717124575296, -0.8086757549230774,
        ];

        var random = new RandomNumbers(3);
        for (var i = 0; i < 1000; i++)
        {
            var (r, g, b) = (random.Next(-0.2, 1.2), random.Next(-0.2, 1.2), random.Next(-0.2, 1.2));
            CheckRgb(ColorSpaces.FromDisplayP3(r, g, b), p3, Mirror(r, Decode), Mirror(g, Decode), Mirror(b, Decode));
            CheckRgb(ColorSpaces.FromRec2020(r, g, b), rec2020, Mirror(r, Power), Mirror(g, Power), Mirror(b, Power));

            var lms = Multiply(xyzToLms, Multiply(srgb, [r, g, b]));
            var lab = Multiply(lmsToOklab, [Math.Cbrt(lms[0]), Math.Cbrt(lms[1]), Math.Cbrt(lms[2])]);
            var (lightness, a, b2) = ColorSpaces.ToOklab(r, g, b);
            CheckNumbers(lab, [lightness, a, b2]);
            var back = ColorSpaces.FromOklab(lightness, a, b2);
            CheckNumbers([r, g, b], [back.R, back.G, back.B]);

            var encoded = ColorSpaces.ToSrgb(r, g, b);
            var decoded = ColorSpaces.FromSrgb(encoded.R, encoded.G, encoded.B);
            CheckNumbers([r, g, b], [decoded.R, decoded.G, decoded.B]);
        }

        void CheckRgb((double R, double G, double B) actual, double[] toXyz, double r, double g, double b)
            => CheckNumbers(Multiply(toXyz, [r, g, b]), Multiply(srgb, [actual.R, actual.G, actual.B]));

        static void CheckNumbers(double[] expected, double[] actual)
        {
            for (var i = 0; i < 3; i++)
            {
                Assert.AreEqual(expected[i], actual[i], 1e-7);
            }
        }

        static double Power(double value) => Math.Pow(value, 2.4);

        static double Mirror(double value, Func<double, double> curve) => value < 0 ? -curve(-value) : curve(value);

        static double[] Multiply(double[] m, double[] v) =>
        [
            m[0] * v[0] + m[1] * v[1] + m[2] * v[2],
            m[3] * v[0] + m[4] * v[1] + m[5] * v[2],
            m[6] * v[0] + m[7] * v[1] + m[8] * v[2],
        ];

        // The light of the primaries is chosen so that all three together are white.
        static double[] ToXyz(double xr, double yr, double xg, double yg, double xb, double yb)
        {
            double[] red = [xr / yr, 1, (1 - xr - yr) / yr];
            double[] green = [xg / yg, 1, (1 - xg - yg) / yg];
            double[] blue = [xb / yb, 1, (1 - xb - yb) / yb];
            double[] white = [0.3127 / 0.3290, 1, (1 - 0.3127 - 0.3290) / 0.3290];
            var all = Determinant(red, green, blue);
            var r = Determinant(white, green, blue) / all;
            var g = Determinant(red, white, blue) / all;
            var b = Determinant(red, green, white) / all;
            return [red[0] * r, green[0] * g, blue[0] * b, r, g, b, red[2] * r, green[2] * g, blue[2] * b];
        }

        static double Determinant(double[] a, double[] b, double[] c)
            => a[0] * (b[1] * c[2] - b[2] * c[1]) - b[0] * (a[1] * c[2] - a[2] * c[1]) + c[0] * (a[1] * b[2] - a[2] * b[1]);
    }

    [TestMethod]
    [DataRow(0f, 1f, 0.5f, "#ff0000")]
    [DataRow(60f, 1f, 0.5f, "#ffff00")]
    [DataRow(120f, 1f, 0.5f, "#00ff00")]
    [DataRow(180f, 1f, 0.5f, "#00ffff")]
    [DataRow(240f, 1f, 0.5f, "#0000ff")]
    [DataRow(300f, 1f, 0.5f, "#ff00ff")]
    [DataRow(360f, 1f, 0.5f, "#ff0000")]
    [DataRow(-120f, 1f, 0.5f, "#0000ff")]
    [DataRow(-840f, 1f, 0.5f, "#0000ff")]
    [DataRow(120f, 1f, 0.25f, "#008000")]
    [DataRow(210f, 0.5f, 0.4f, "#336699")]
    [DataRow(77f, 0f, 0.2f, "#333333")]
    [DataRow(77f, 1f, 1f, "#ffffff")]
    [DataRow(77f, 1f, 0f, "#000000")]
    public void Hsl_GivesTheColorsOfSrgb(float hue, float saturation, float lightness, string expected)
        => Assert.AreEqual(expected, ((ColorRgba8)Color.FromHsl(hue, saturation, lightness)).ToString());

    [TestMethod]
    public void Hue_RepeatsAfterWholeTurns()
    {
        // Every float of this size is a whole number, and its remainder is exact.
        const float hue = 1e30f;
        Assert.AreEqual(Color.FromHsl(hue % 360, 1, 0.5f), Color.FromHsl(hue, 1, 0.5f));
        Assert.AreEqual(Color.FromHsl(-hue % 360, 1, 0.5f), Color.FromHsl(-hue, 1, 0.5f));
        Assert.AreEqual(Color.FromOklch(0.5f, 0.2f, hue % 360), Color.FromOklch(0.5f, 0.2f, hue));
        Assert.AreNotEqual(Color.FromHsl(0, 0, 0.5f), Color.FromHsl(hue, 1, 0.5f));
    }

    [TestMethod]
    public void OtherSpaces_GoThereAndBack()
    {
        var random = new RandomNumbers(4);
        for (var i = 0; i < 2000; i++)
        {
            var color = Color.FromLinear((float)random.Next(-0.2, 1.2), (float)random.Next(-0.2, 1.2), (float)random.Next(-0.2, 1.2), 0.25f);
            var (red, green, blue) = color.ToEncodedSrgb();
            AreClose(color, Color.FromEncodedSrgb(red, green, blue, 0.25), 1e-6);
            var (lightness, a, b) = color.ToOklab();
            AreClose(color, Color.FromOklab(lightness, a, b, 0.25f), 3e-6);
            var (lightness2, chroma, hue) = color.ToOklch();
            Assert.AreEqual(lightness, lightness2);
            Assert.IsTrue(chroma >= 0 && hue is >= 0 and < 360, $"{chroma} {hue}");
            AreClose(color, Color.FromOklch(lightness, chroma, hue, 0.25f), 3e-6);
        }

        // A gray has no hue. An angle just below 0 is not 360.
        for (var i = 0; i < 256; i++)
        {
            var (lightness, chroma, hue) = Color.FromSrgb((byte)i, (byte)i, (byte)i).ToOklch();
            Assert.AreEqual((0f, 0f), (chroma, hue));
            Assert.AreEqual(i / 255f, lightness, 0.13f);
        }
        Assert.AreEqual(1f, Colors.White.ToOklab().Lightness);
        var pink = Color.FromOklch(0.6f, 0.2f, 0);
        var blueLight = pink.B;
        for (var i = 0; i < 200; i++)
        {
            blueLight = MathF.BitIncrement(blueLight);
        }
        var before = 0;
        for (var i = 0; i < 400; i++)
        {
            var hue = Color.FromLinear(pink.R, pink.G, blueLight).ToOklch().HueDegrees;
            Assert.IsTrue(hue is >= 0 and < 360, $"{hue:G9}");
            before += hue > 180 ? 1 : 0;
            blueLight = MathF.BitDecrement(blueLight);
        }
        Assert.IsTrue(before is > 100 and < 300, $"{before}");
        Assert.AreEqual(29.2f, Colors.Red.ToOklch().HueDegrees, 0.05f);
    }

    [TestMethod]
    public void Alpha_IsKeptByAllSpaces()
    {
        Color[] colors =
        [
            Color.FromLinear(1, 0, 0, 0.5), Color.FromLinear(new Vector4(1, 0, 0, 0.5f)), Color.FromEncodedSrgb(1, 0, 0, 0.5), Color.FromDisplayP3(1, 0, 0, 0.5),
            Color.FromRec2020(1, 0, 0, 0.5f), Color.FromHsl(0, 1, 0.5f, 0.5f), Color.FromOklab(0.6f, 0, 0, 0.5f), Color.FromOklch(0.6f, 0, 0, 0.5f),
        ];
        Color[] opaque =
        [
            Color.FromLinear(1, 0, 0), Color.FromLinear(new Vector4(1, 0, 0, 1)), Color.FromEncodedSrgb(1, 0, 0), Color.FromDisplayP3(1, 0, 0),
            Color.FromRec2020(1, 0, 0), Color.FromHsl(0, 1, 0.5f), Color.FromOklab(0.6f, 0, 0), Color.FromOklch(0.6f, 0, 0),
        ];
        for (var i = 0; i < colors.Length; i++)
        {
            Assert.AreEqual(0.5f, colors[i].A, $"{i}");
            Assert.AreEqual(opaque[i], colors[i].WithAlpha(1), $"{i}");
        }
    }

    [TestMethod]
    public void Premultiplied_GoesThereAndBack()
    {
        var color = Color.FromLinear(0.5f, 2, -1, 0.25f);
        Assert.AreEqual(new Vector4(0.125f, 0.5f, -0.25f, 0.25f), color.ToPremultiplied());
        Assert.AreEqual(color, Color.FromPremultiplied(color.ToPremultiplied()));
        Assert.AreEqual(new Vector4(0.5f, 2, -1, 0.25f), color.ToLinear());

        // Light without alpha is no color.
        Assert.AreEqual(Colors.Transparent, Color.FromPremultiplied(new(1, 2, 3, 0)));
        Assert.AreEqual(Vector4.Zero, Color.FromLinear(1, 2, 3, 0).ToPremultiplied());
    }

    [TestMethod]
    [DataRow(ColorSpace.Linear)]
    [DataRow(ColorSpace.EncodedSrgb)]
    [DataRow(ColorSpace.Oklab)]
    [DataRow(ColorSpace.Oklch)]
    [DataRow(ColorSpace.Lab)]
    [DataRow(ColorSpace.Lch)]
    [DataRow(ColorSpace.Hsl)]
    [DataRow(ColorSpace.Hwb)]
    [DataRow(ColorSpace.DisplayP3)]
    [DataRow(ColorSpace.A98Rgb)]
    [DataRow(ColorSpace.ProPhotoRgb)]
    [DataRow(ColorSpace.Rec2020)]
    public void Lerp_IsExactAtTheEnds_AndForEqualColors(ColorSpace interpolation)
    {
        var random = new RandomNumbers(5);
        for (var i = 0; i < 2000; i++)
        {
            var from = Next();
            var to = Next();
            Assert.AreEqual(from, Color.Lerp(from, to, 0, interpolation));
            Assert.AreEqual(to, Color.Lerp(from, to, 1, interpolation));
            Assert.AreEqual(from, Color.Lerp(from, from, (float)random.Next(0, 1), interpolation));
        }

        Color Next() => Color.FromLinear((float)random.Next(-1, 2), (float)random.Next(-1, 2), (float)random.Next(-1, 2), random.NextInt(3) / 2f);
    }

    [TestMethod]
    public void Lerp_CountsAColorAsMuchAsItsAlpha()
    {
        // As with premultiplied colors.
        var random = new RandomNumbers(6);
        for (var i = 0; i < 2000; i++)
        {
            var from = Color.FromLinear((float)random.Next(0, 1), (float)random.Next(0, 1), (float)random.Next(0, 1), (float)random.Next(0.1, 1));
            var to = Color.FromLinear((float)random.Next(0, 1), (float)random.Next(0, 1), (float)random.Next(0, 1), (float)random.Next(0.1, 1));
            var amount = (float)random.Next(0, 1);
            var expected = Color.FromPremultiplied(Vector4.Lerp(from.ToPremultiplied(), to.ToPremultiplied(), amount));
            AreClose(expected, Color.Lerp(from, to, amount), 2e-6);
        }

        // The way to transparent keeps the color, in every space.
        foreach (var interpolation in Enum.GetValues<ColorSpace>())
        {
            AreClose(Colors.Orange.WithAlpha(0.75f), Color.Lerp(Colors.Orange, Colors.Transparent, 0.25f, interpolation), 1e-6);
            AreClose(Colors.Orange.WithAlpha(0.25f), Color.Lerp(Colors.Transparent, Colors.Orange, 0.25f, interpolation), 1e-6);
            Assert.AreEqual(0, Color.Lerp(Colors.Orange.WithAlpha(0), Colors.Blue.WithAlpha(0), 0.5f, interpolation).A);
        }
    }

    [TestMethod]
    public void Lerp_UsesTheChosenSpace()
    {
        Assert.AreEqual(Color.FromLinear(0.5f, 0.5f, 0.5f), Color.Lerp(Colors.Black, Colors.White, 0.5f));
        Assert.AreEqual(Color.Lerp(Colors.Red, Colors.Blue, 0.3f), Color.Lerp(Colors.Red, Colors.Blue, 0.3f, ColorSpace.Linear));
        AreClose(Color.FromEncodedSrgb(0.5, 0.5, 0.5), Color.Lerp(Colors.Black, Colors.White, 0.5, ColorSpace.EncodedSrgb), 1e-6);
        AreClose(Color.FromOklab(0.5f, 0, 0), Color.Lerp(Colors.Black, Colors.White, 0.5f, ColorSpace.Oklab), 1e-6);

        // An amount outside of 0 to 1 continues the line. Colors with 8 bits become linear light first.
        Assert.AreEqual(Color.FromLinear(1.5f, 1.5f, 1.5f), Color.Lerp(Colors.Black, Colors.White, 1.5f));
        AreClose(Color.FromOklab(1.5f, 0, 0), Color.Lerp(Colors.Black, Colors.White, 1.5f, ColorSpace.Oklab), 1e-5);
        Assert.AreEqual(Color.FromLinear(0.5f, 0.5f, 0.5f), Color.Lerp(new ColorRgba8(0, 0, 0), new ColorRgba8(255, 255, 255), 0.5f));

        Assert.AreEqual("space", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Color.Lerp(Colors.Red, Colors.Red, 0, (ColorSpace)12)).ParamName);
    }

    [TestMethod]
    public void Numbers_AreRoundedToFloat()
    {
        // 0.1 and 0.7 are other numbers as float and as double.
        Assert.AreEqual(new Vector4(0.1f, 0.3f, 0.6f, 0.7f), Color.FromLinear(0.1, 0.3, 0.6, 0.7).ToLinear());
        Assert.AreEqual(new Vector4(0.1f, 0.3f, 0.6f, 1), Color.FromLinear(0.1, 0.3, 0.6).ToLinear());
        Assert.AreEqual(Color.FromLinear(1, 0, 0, 0.7f), Colors.Red.WithAlpha(0.7));
        Assert.AreEqual(0.7f, GlyphColor.FromText(0.7).Alpha);
        foreach (var interpolation in Enum.GetValues<ColorSpace>())
        {
            Assert.AreEqual(Color.Lerp(Colors.Red, Colors.Blue, 0.7f, interpolation), Color.Lerp(Colors.Red, Colors.Blue, 0.7, interpolation));
        }

        // The other spaces are computed with double, and only the result is rounded.
        AreEqual(ColorSpaces.FromDisplayP3(0.1, 0.3, 0.6), Color.FromDisplayP3(0.1, 0.3, 0.6, 0.7));
        AreEqual(ColorSpaces.FromRec2020(0.1, 0.3, 0.6), Color.FromRec2020(0.1, 0.3, 0.6, 0.7));
        AreEqual(ColorSpaces.FromHsl(210.1, 0.3, 0.6), Color.FromHsl(210.1, 0.3, 0.6, 0.7));
        AreEqual(ColorSpaces.FromOklab(0.6, 0.1, -0.1), Color.FromOklab(0.6, 0.1, -0.1, 0.7));

        static void AreEqual((double R, double G, double B) expected, Color actual)
            => Assert.AreEqual(new Vector4((float)expected.R, (float)expected.G, (float)expected.B, 0.7f), actual.ToLinear());
    }

    [TestMethod]
    public void Numbers_StayWhereTheyAre()
    {
        var color = Color.FromLinear(1, 2, 3, 4);
        var (r, g, b, alpha) = color;
        Assert.AreEqual((1f, 2f, 3f, 4f), (r, g, b, alpha));
        Assert.AreEqual((1f, 2f, 3f, 4f), (color.R, color.G, color.B, color.A));
        Assert.AreEqual(1, Color.FromLinear(1, 2, 3).A);

        var color8 = new ColorRgba8(1, 2, 3, 200);
        var (r8, g8, b8, alpha8) = color8;
        Assert.AreEqual((1, 2, 3, 200), (r8, g8, b8, alpha8));
        Assert.AreEqual((1, 2, 3, 200), (color8.R, color8.G, color8.B, color8.A));
        Assert.AreEqual(new ColorRgba8(1, 2, 3), color8.WithAlpha(255));
        Assert.AreEqual(255, new ColorRgba8(1, 2, 3).A);
    }

    [TestMethod]
    public void Equality_ComparesEveryNumber()
    {
        var color = Color.FromLinear(1, 2, 3, 4);
        Color[] others = [Color.FromLinear(0, 2, 3, 4), Color.FromLinear(1, 0, 3, 4), Color.FromLinear(1, 2, 0, 4), Color.FromLinear(1, 2, 3, 0)];
        foreach (var other in others)
        {
            Assert.IsTrue(color != other && !(color == other) && !color.Equals(other) && !color.Equals((object)other));
        }
        Assert.IsTrue(color == Color.FromLinear(1, 2, 3, 4) && color.Equals((object)Color.FromLinear(1, 2, 3, 4)));
        Assert.AreEqual(color.GetHashCode(), Color.FromLinear(1, 2, 3, 4).GetHashCode());

        var none = Color.FromLinear(float.NaN, 0, -0f, 1);
        Assert.IsTrue(none != Color.FromLinear(float.NaN, 0, 0, 1));
        Assert.AreEqual(none, Color.FromLinear(float.NaN, 0, 0, 1));
        Assert.AreEqual(none.GetHashCode(), Color.FromLinear(float.NaN, 0, 0, 1).GetHashCode());
        Assert.IsFalse(none.IsFinite);
        Assert.IsFalse(Color.FromLinear(0, 0, 0, float.PositiveInfinity).IsFinite);
        Assert.IsTrue(color.IsFinite);

        var color8 = new ColorRgba8(1, 2, 3, 4);
        ColorRgba8[] others8 = [new(0, 2, 3, 4), new(1, 0, 3, 4), new(1, 2, 0, 4), new(1, 2, 3, 0)];
        foreach (var other in others8)
        {
            Assert.IsTrue(color8 != other && !(color8 == other) && !color8.Equals(other) && !color8.Equals((object)other));
        }
        Assert.IsTrue(color8 == new ColorRgba8(1, 2, 3, 4) && color8.Equals((object)new ColorRgba8(1, 2, 3, 4)));
        Assert.AreEqual(color8.GetHashCode(), new ColorRgba8(1, 2, 3, 4).GetHashCode());
    }

    [TestMethod]
    public void Colors_AreTheColorsOfTheirNames()
    {
        var properties = typeof(Colors).GetProperties(BindingFlags.Public | BindingFlags.Static);
        Assert.HasCount(142, properties);
        foreach (var property in properties)
        {
            var color = (Color)property.GetValue(null)!;
            Assert.AreEqual(color, Color.Parse(property.Name), property.Name);
            Assert.AreEqual(color, ColorRgba8.Parse(property.Name.ToLowerInvariant()), property.Name);

            // Both ways to write gray.
            Assert.AreEqual(color, Color.Parse(property.Name.Replace("Gray", "Grey", StringComparison.Ordinal)), property.Name);
        }

        // Some of the table of CSS, typed by hand.
        Assert.AreEqual("#6495ed", Colors.CornflowerBlue.ToString());
        Assert.AreEqual("#663399", Colors.RebeccaPurple.ToString());
        Assert.AreEqual("#008000", Colors.Green.ToString());
        Assert.AreEqual("#a9a9a9", Colors.DarkGray.ToString());
        Assert.AreEqual("#ffa500", Colors.Orange.ToString());
        Assert.AreEqual("#ffffff", Colors.White.ToString());
        Assert.AreEqual("#00000000", Colors.Transparent.ToString());
        Assert.AreEqual(default, Colors.Transparent);
    }

    [TestMethod]
    [DataRow("#336699", 0x33, 0x66, 0x99, 0xFF)]
    [DataRow("#33669980", 0x33, 0x66, 0x99, 0x80)]
    [DataRow("#369", 0x33, 0x66, 0x99, 0xFF)]
    [DataRow("#369c", 0x33, 0x66, 0x99, 0xCC)]
    [DataRow("#AbCdEf", 0xAB, 0xCD, 0xEF, 0xFF)]
    [DataRow("  #FFF ", 0xFF, 0xFF, 0xFF, 0xFF)]
    [DataRow("CornflowerBLUE", 0x64, 0x95, 0xED, 0xFF)]
    [DataRow("Transparent", 0, 0, 0, 0)]
    [DataRow("LightGoldenRodYellow", 0xFA, 0xFA, 0xD2, 0xFF)]
    public void Parse_ReadsColorsOfCss(string text, int r, int g, int b, int alpha)
    {
        var expected = new ColorRgba8((byte)r, (byte)g, (byte)b, (byte)alpha);
        Assert.AreEqual(expected, ColorRgba8.Parse(text));
        Assert.AreEqual(expected, Color.Parse(text));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("#")]
    [DataRow("#12")]
    [DataRow("#12345")]
    [DataRow("#1234567")]
    [DataRow("#123456789")]
    [DataRow("#12345g")]
    [DataRow("#12345\u0661")]
    [DataRow("336699")]
    [DataRow("# 336699")]
    [DataRow("bluish")]
    [DataRow("a name that is longer than all others")]
    [DataRow("color(srgb-linear 1 2)")]
    [DataRow("color(srgb-linear 1 2 3 4)")]
    [DataRow("color(srgb-linear 1 2 3 /)")]
    [DataRow("color(srgb-linear 1 2 3 / 4 / 5)")]
    [DataRow("color(srgb-linear 1 2 3")]
    [DataRow("color(srgb-linear 1,5 2 3)")]
    [DataRow("color(srgb-linear ")]
    [DataRow("color(srgb-linear )")]
    [DataRow("color(srgb 1 2 3)")]
    public void Parse_RefusesOtherColors(string text)
    {
        Assert.IsFalse(Color.TryParse(text, out var color));
        Assert.AreEqual(default, color);
        Assert.IsFalse(ColorRgba8.TryParse(text, out var color8));
        Assert.AreEqual(default, color8);
        Assert.Contains("#rrggbb", Assert.ThrowsExactly<FormatException>(() => Color.Parse(text)).Message);
        Assert.Contains("#rrggbb", Assert.ThrowsExactly<FormatException>(() => ColorRgba8.Parse(text)).Message);
    }

    [TestMethod]
    public void Text_OfColors()
    {
        var random = new RandomNumbers(7);
        for (var i = 0; i < 2000; i++)
        {
            var color = Color.FromLinear((float)random.NextAny(), (float)random.NextAny(), (float)random.NextAny(), (float)random.NextAny());
            Assert.AreEqual(color, Color.Parse(color.ToString()));
        }

        Assert.AreEqual(Color.FromLinear(1, 2, 3, 0.5f), Color.Parse(" Color(sRGB-linear  1   2 3/0.5 ) "));
        Assert.AreEqual("#ABCDEF", new ColorRgba8(0xAB, 0xCD, 0xEF).ToString("X", null));
        Assert.AreEqual("#abcdef", new ColorRgba8(0xAB, 0xCD, 0xEF).ToString("x", null));
        Assert.ThrowsExactly<FormatException>(() => new ColorRgba8(1, 2, 3).ToString("F2", null));

        // Longer than every buffer that the implementation tries first.
        var zeros = new string('0', 499);
        Assert.AreEqual($"color(srgb-linear 0.5{zeros} 0.0{zeros} 1.0{zeros} / 0.5{zeros})", Color.FromLinear(0.5f, 0, 1, 0.5f).ToString("F500", null));
        Assert.ThrowsExactly<ArgumentNullException>(() => Color.Parse(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => ColorRgba8.Parse(null!));
    }

    private static void AreClose(Color expected, Color actual, double tolerance)
    {
        var difference = Vector4.Abs(expected.ToLinear() - actual.ToLinear());
        Assert.IsTrue(Math.Max(Math.Max(difference.X, difference.Y), Math.Max(difference.Z, difference.W)) <= tolerance, $"{expected:G9} and {actual:G9}");
    }
}
