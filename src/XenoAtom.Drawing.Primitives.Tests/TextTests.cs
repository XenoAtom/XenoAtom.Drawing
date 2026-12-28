using System.Globalization;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests;

/// <summary>The text of all values: the same in every culture, and what is written can be read.</summary>
[TestClass]
public sealed class TextTests
{
    [TestMethod]
    [DataRow("")]
    [DataRow("de-DE")]
    [DataRow("fr-FR")]
    [DataRow("sv-SE")]
    public void Text_IsTheSameInEveryCulture(string culture)
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CreateCulture(culture);
        try
        {
            Check(new PointF64(1.5, -2), "1.5, -2", "1.50, -2.00");
            Check(new PointF32(1.5f, -2), "1.5, -2", "1.50, -2.00");
            Check(new Point32(1, -2), "1, -2", "1.00, -2.00");
            Check(new SizeF64(0.1, 1e300), "0.1, 1E+300", null);
            Check(new SizeF32(0.1f, 4.5f), "0.1, 4.5", "0.10, 4.50");
            Check(new Size32(int.MinValue, int.MaxValue), "-2147483648, 2147483647", "-2147483648.00, 2147483647.00");
            Check(new InsetsF64(1, 2.5, 3, 4), "1, 2.5, 3, 4", "1.00, 2.50, 3.00, 4.00");
            Check(new RectF64(1, 2.5, 3, 4), "1, 2.5, 3, 4", "1.00, 2.50, 3.00, 4.00");
            Check(new RectF32(1, 2.5f, 3, 4), "1, 2.5, 3, 4", "1.00, 2.50, 3.00, 4.00");
            Check(new Rect32(1, 2, 3, 4), "1, 2, 3, 4", "1.00, 2.00, 3.00, 4.00");
            Check(new Matrix3x2F64(1, 2, 3, 4, 5, 6.5), "1, 2, 3, 4, 5, 6.5", "1.00, 2.00, 3.00, 4.00, 5.00, 6.50");
            Check(new Matrix3x2F32(1, 2, 3, 4, 5, 6.5f), "1, 2, 3, 4, 5, 6.5", "1.00, 2.00, 3.00, 4.00, 5.00, 6.50");
            Check(new MatrixPartsF64(new(1, 2), 3, 4.5, new(5, 6)), "1, 2, 3, 4.5, 5, 6", "1.00, 2.00, 3.00, 4.50, 5.00, 6.00");
            Check(new Matrix4x4F64(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16.5), "1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16.5", "1.00, 2.00, 3.00, 4.00, 5.00, 6.00, 7.00, 8.00, 9.00, 10.00, 11.00, 12.00, 13.00, 14.00, 15.00, 16.50");
            Check(new RoundedRectF64(new RectF64(0, 0, 40, 20), 1, 2, 3, 4.5), "0, 0, 40, 20, 1, 1, 2, 2, 3, 3, 4.5, 4.5", null);
            Check(Color.FromLinear(0.5f, 0, 1.5f, 0.25f), "color(srgb-linear 0.5 0 1.5 / 0.25)", "color(srgb-linear 0.50 0.00 1.50 / 0.25)");
            Check(Color.FromLinear(0.5f, -1, 1e-10f), "color(srgb-linear 0.5 -1 1E-10)", "color(srgb-linear 0.50 -1.00 0.00)");
            Check(Color.FromSrgb(0x33, 0x66, 0x99), "#336699", "color(srgb-linear 0.03 0.13 0.32)");
            Check(Color.FromSrgb(0x33, 0x66, 0x99, 0x80), "#33669980", "color(srgb-linear 0.03 0.13 0.32 / 0.50)");
            Check(new PointF64(double.NaN, double.NegativeInfinity), "NaN, -Infinity", "NaN, -Infinity");
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [TestMethod]
    public void Text_KeepsEveryBit()
    {
        var random = new RandomNumbers(1);
        for (var i = 0; i < 2000; i++)
        {
            var point = new PointF64(random.NextAny(), random.NextAny());
            Assert.AreEqual(point, PointF64.Parse(point.ToString()));
            var rect = new RectF32((float)random.NextAny(), (float)random.NextAny(), (float)random.NextAny(), (float)random.NextAny());
            Assert.AreEqual(rect, RectF32.Parse(rect.ToString()));
            var matrix = new Matrix3x2F64(random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny());
            Assert.AreEqual(matrix, Matrix3x2F64.Parse(matrix.ToString()));
            var parts = new MatrixPartsF64(new(random.NextAny(), random.NextAny()), random.NextAny(), random.NextAny(), new(random.NextAny(), random.NextAny()));
            Assert.AreEqual(parts, MatrixPartsF64.Parse(parts.ToString()));
            var matrix4 = new Matrix4x4F64(
                random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny(),
                random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny(),
                random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny(),
                random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny());
            Assert.AreEqual(matrix4, Matrix4x4F64.Parse(matrix4.ToString()));
        }
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("1")]
    [DataRow("1,")]
    [DataRow(",1")]
    [DataRow("1, 2,")]
    [DataRow("1, 2, 3")]
    [DataRow("1; 2")]
    [DataRow("1 2")]
    [DataRow("a, 2")]
    public void Parse_RefusesOtherForms(string text)
    {
        Assert.IsFalse(PointF64.TryParse(text, out var point));
        Assert.AreEqual(default, point);
        Assert.IsFalse(SizeF32.TryParse(text, out _));
        Assert.IsFalse(Point32.TryParse(text, out _));
        Assert.IsFalse(RectF64.TryParse(text, out _));
        Assert.IsFalse(Matrix3x2F64.TryParse(text, out _));
        Assert.IsFalse(MatrixPartsF64.TryParse(text, out _));
        Assert.IsFalse(Matrix4x4F64.TryParse(text, out _));
        var exception = Assert.ThrowsExactly<FormatException>(() => PointF64.Parse(text));
        Assert.Contains("PointF64", exception.Message);
        Assert.Contains("x, y", exception.Message);
    }

    [TestMethod]
    public void Parse_AcceptsSpaces_AndRefusesNull()
    {
        Assert.AreEqual(new PointF64(1, 2), PointF64.Parse("  1 ,2  "));
        Assert.IsFalse(Point32.TryParse("1.5, 2", out _));
        Assert.ThrowsExactly<ArgumentNullException>(() => PointF64.Parse(null!));
        Assert.IsFalse(TryParse<PointF64>(null));

        static bool TryParse<T>(string? text) where T : IParsable<T> => T.TryParse(text, null, out _);
    }

    // The invariant globalization mode knows no cultures, so the ones that matter are built here.
    private static CultureInfo CreateCulture(string name)
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        if (name.Length > 0)
        {
            culture.NumberFormat.NumberDecimalSeparator = ",";
            culture.NumberFormat.NumberGroupSeparator = name == "de-DE" ? "." : "\u00A0";
            culture.NumberFormat.NegativeSign = name == "sv-SE" ? "\u2212" : "-";
        }
        return culture;
    }

    private static void Check<T>(T value, string text, string? withTwoDigits) where T : struct, ISpanFormattable, ISpanParsable<T>
    {
        Assert.AreEqual(text, value.ToString());
        Assert.AreEqual(text, value.ToString(null, null));
        Assert.AreEqual(text, $"{value}");
        Assert.AreEqual(text, string.Format(CultureInfo.CurrentCulture, "{0}", value));
        Assert.AreEqual(value, T.Parse(text, null));
        Assert.AreEqual(value, T.Parse(text.AsSpan(), CultureInfo.CurrentCulture));
        Assert.IsTrue(T.TryParse(text, CultureInfo.CurrentCulture, out var parsed));
        Assert.AreEqual(value, parsed);
        if (withTwoDigits is not null)
        {
            Assert.AreEqual(withTwoDigits, value.ToString("F2", CultureInfo.CurrentCulture));
            Assert.AreEqual(withTwoDigits, $"{value:F2}");
        }

        // A span that is exactly long enough, and all that are too short.
        var buffer = new char[text.Length];
        Assert.IsTrue(value.TryFormat(buffer, out var written, default, null));
        Assert.AreEqual(text, new string(buffer, 0, written));
        for (var length = 0; length < text.Length; length++)
        {
            Assert.IsFalse(value.TryFormat(buffer.AsSpan(0, length), out written, default, null));
            Assert.AreEqual(0, written);
        }

        // A format that gives more characters than the buffer of the implementation has.
        var longText = value.ToString("F99", null);
        buffer = new char[longText.Length];
        Assert.IsTrue(value.TryFormat(buffer, out written, "F99", null));
        Assert.AreEqual(longText, new string(buffer, 0, written));
    }
}
