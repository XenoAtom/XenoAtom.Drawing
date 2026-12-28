using System.Numerics;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests;

/// <summary>Points and sizes against the obvious computation of each number.</summary>
[TestClass]
public sealed class PointTests
{
    private const int Rounds = 20_000;

    [TestMethod]
    public void F64_Operators_MatchTheScalarComputation()
    {
        var random = new RandomNumbers(1);
        for (var i = 0; i < Rounds; i++)
        {
            double x = random.NextAny(), y = random.NextAny(), z = random.NextAny(), w = random.NextAny(), s = random.NextAny();
            var (p, q) = (new PointF64(x, y), new PointF64(z, w));
            var (a, b) = (new SizeF64(x, y), new SizeF64(z, w));
            Equal(x + z, y + w, p + b);
            Equal(x - z, y - w, p - b);
            Equal(x - z, y - w, (PointF64)(p - q));
            Equal(x * s, y * s, p * s);
            Equal(x / s, y / s, p / s);
            Equal(x + z, y + w, (PointF64)(a + b));
            Equal(x - z, y - w, (PointF64)(a - b));
            Equal(-x, -y, (PointF64)(-a));
            Equal(x * s, y * s, (PointF64)(a * s));
            Equal(x / s, y / s, (PointF64)(a / s));
            Equal(Math.Min(x, z), Math.Min(y, w), PointF64.Min(p, q));
            Equal(Math.Max(x, z), Math.Max(y, w), PointF64.Max(p, q));
            Equal(Math.Min(x, z), Math.Min(y, w), (PointF64)SizeF64.Min(a, b));
            Equal(Math.Max(x, z), Math.Max(y, w), (PointF64)SizeF64.Max(a, b));
            SameBits(x * z + y * w, SizeF64.Dot(a, b));
            SameBits(x * w - y * z, SizeF64.Cross(a, b));
            Assert.AreEqual(x * x + y * y, a.LengthSquared);
            Assert.AreEqual(Math.Sqrt(x * x + y * y), a.Length);
            Assert.AreEqual((p - q).Length, PointF64.Distance(p, q));
            Assert.AreEqual(!(x > 0) || !(y > 0), a.IsEmpty);
            Assert.AreEqual(double.IsFinite(x) && double.IsFinite(y), p.IsFinite);
            Assert.AreEqual(p.IsFinite, a.IsFinite);
            Assert.AreEqual(x == z && y == w, p == q);
            Assert.AreEqual(!(x == z && y == w), p != q);
            Assert.AreEqual(x == z && y == w, a == b);
            Assert.AreEqual(x.Equals(z) && y.Equals(w), p.Equals(q));
            Assert.AreEqual(x.Equals(z) && y.Equals(w), a.Equals((object)b));
            Assert.IsTrue(p.Equals(new PointF64(x, y)));
            Assert.AreEqual(p.GetHashCode(), new PointF64(x, y).GetHashCode());
        }

        static void Equal(double x, double y, PointF64 actual)
        {
            Assert.AreEqual(x, actual.X);
            Assert.AreEqual(y, actual.Y);
            var (dx, dy) = actual;
            Assert.AreEqual((x, y), (dx, dy));
        }

        // The bits of a NaN are not the same on all processors.
        static void SameBits(double expected, double actual)
            => Assert.AreEqual(BitConverter.DoubleToInt64Bits(double.IsNaN(expected) ? double.NaN : expected), BitConverter.DoubleToInt64Bits(double.IsNaN(actual) ? double.NaN : actual));
    }

    [TestMethod]
    public void Products_AreRoundedBeforeTheyAreAdded()
    {
        // The product is a little less than 1, and rounds to 1. An instruction that multiplies and adds at once would keep the difference.
        const double a = 1 + 1.0 / (1 << 27), b = 1 - 1.0 / (1 << 27);
        Assert.AreEqual(0, SizeF64.Dot(new(a, 1), new(b, -1)));
        Assert.AreEqual(0, SizeF64.Cross(new(a, 1), new(1, b)));

        var matrix = new Matrix3x2F64(b, 0, 0, b, -1, -1);
        Assert.AreEqual(PointF64.Zero, matrix.Transform(new PointF64(a, a)));
        var points = new PointF64[9];
        Array.Fill(points, new(a, a));
        matrix.Transform(points, points);
        CollectionAssert.AreEqual(new PointF64[9], points);
    }

    [TestMethod]
    public void F32_Operators_MatchTheScalarComputation()
    {
        var random = new RandomNumbers(2);
        for (var i = 0; i < Rounds; i++)
        {
            float x = (float)random.NextAny(), y = (float)random.NextAny(), z = (float)random.NextAny(), w = (float)random.NextAny(), s = (float)random.NextAny();
            var (p, q) = (new PointF32(x, y), new PointF32(z, w));
            var (a, b) = (new SizeF32(x, y), new SizeF32(z, w));
            Equal(x + z, y + w, p + b);
            Equal(x - z, y - w, p - b);
            Equal(x - z, y - w, (PointF32)(p - q));
            Equal(x * s, y * s, p * s);
            Equal(x / s, y / s, p / s);
            Equal(x + z, y + w, (PointF32)(a + b));
            Equal(x - z, y - w, (PointF32)(a - b));
            Equal(-x, -y, (PointF32)(-a));
            Equal(x * s, y * s, (PointF32)(a * s));
            Equal(x / s, y / s, (PointF32)(a / s));
            Equal(MathF.Min(x, z), MathF.Min(y, w), PointF32.Min(p, q));
            Equal(MathF.Max(x, z), MathF.Max(y, w), PointF32.Max(p, q));
            Equal(MathF.Min(x, z), MathF.Min(y, w), (PointF32)SizeF32.Min(a, b));
            Equal(MathF.Max(x, z), MathF.Max(y, w), (PointF32)SizeF32.Max(a, b));
            Assert.AreEqual(x * z + y * w, SizeF32.Dot(a, b));
            Assert.AreEqual(x * w - y * z, SizeF32.Cross(a, b));
            Assert.AreEqual(MathF.Sqrt(x * x + y * y), a.Length);
            Assert.AreEqual((p - q).Length, PointF32.Distance(p, q));
            Assert.AreEqual(!(x > 0) || !(y > 0), a.IsEmpty);
            Assert.AreEqual(float.IsFinite(x) && float.IsFinite(y), p.IsFinite && a.IsFinite);
            Assert.AreEqual(x == z && y == w, p == q);
            Assert.AreEqual(x == z && y == w, a == b);
            Assert.AreEqual(x.Equals(z) && y.Equals(w), p.Equals(q));
            Assert.AreEqual(x.Equals(z) && y.Equals(w), a.Equals((object)b));
            Assert.AreEqual(p.GetHashCode(), new PointF32(x, y).GetHashCode());
            Assert.AreEqual(new Vector2(x, y), (Vector2)p);
            Assert.AreEqual(a, (SizeF32)new Vector2(x, y));
        }

        static void Equal(float x, float y, PointF32 actual)
        {
            Assert.AreEqual(x, actual.X);
            Assert.AreEqual(y, actual.Y);
        }
    }

    [TestMethod]
    public void Int_Operators_MatchTheScalarComputation()
    {
        int[] values = [0, 1, -1, 7, -100, int.MaxValue, int.MinValue];
        foreach (var x in values)
        {
            foreach (var y in values)
            {
                var (p, q) = (new Point32(x, y), new Point32(y, 3));
                var (a, b) = (new Size32(x, y), new Size32(y, 3));
                Assert.AreEqual(new Point32(unchecked(x + y), unchecked(y + 3)), p + b);
                Assert.AreEqual(new Point32(unchecked(x - y), unchecked(y - 3)), p - b);
                Assert.AreEqual(new Size32(unchecked(x - y), unchecked(y - 3)), p - q);
                Assert.AreEqual(new Size32(unchecked(x + y), unchecked(y + 3)), a + b);
                Assert.AreEqual(new Size32(unchecked(x - y), unchecked(y - 3)), a - b);
                Assert.AreEqual(new Size32(unchecked(-x), unchecked(-y)), -a);
                Assert.AreEqual(new Point32(unchecked(x * 3), unchecked(y * 3)), p * 3);
                Assert.AreEqual(new Point32(Math.Min(x, y), Math.Min(y, 3)), Point32.Min(p, q));
                Assert.AreEqual(new Size32(Math.Max(x, y), Math.Max(y, 3)), Size32.Max(a, b));
                Assert.AreEqual(x <= 0 || y <= 0, a.IsEmpty);
                Assert.AreEqual(x == y && y == 3, p == q);
                Assert.AreEqual(new PointF64(x, y), p);
                Assert.AreEqual(new PointF32(x, y), (PointF32)p);
                Assert.AreEqual(a, (Size32)p);
            }
        }
    }

    [TestMethod]
    public void Conversions_CutOffAndSaturate()
    {
        Assert.AreEqual(new Point32(1, -1), (Point32)new PointF64(1.9, -1.9));
        Assert.AreEqual(new Point32(int.MaxValue, int.MinValue), (Point32)new PointF64(1e300, double.NegativeInfinity));
        Assert.AreEqual(new Point32(0, 0), (Point32)new PointF64(double.NaN, 0.9));
        Assert.AreEqual(new Size32(int.MaxValue, int.MinValue), (Size32)new SizeF32(1e30f, float.NegativeInfinity));
        Assert.AreEqual(new Point32(0, -3), (Point32)new PointF32(float.NaN, -3.5f));
        Assert.AreEqual(new PointF32(float.PositiveInfinity, 0.1f), (PointF32)new PointF64(1e300, 0.1));
        Assert.AreEqual(new PointF64(0.1f, float.NaN), new PointF32(0.1f, float.NaN));
        Assert.AreEqual(new SizeF64(3, 4), (SizeF64)new PointF64(3, 4));
        Assert.AreEqual(new PointF32(16777216, 0), (PointF32)new Point32(16777217, 0));
    }

    [TestMethod]
    public void Lerp_IsExactAtBothEnds_AndForEqualValues()
    {
        var random = new RandomNumbers(3);
        for (var i = 0; i < Rounds; i++)
        {
            double x = random.NextFinite(), y = random.NextFinite(), z = random.NextFinite(), w = random.NextFinite(), t = random.Next(-1, 2);
            var (p, q) = (new PointF64(x, y), new PointF64(z, w));
            Assert.AreEqual(p, PointF64.Lerp(p, q, 0));
            Assert.AreEqual(q, PointF64.Lerp(p, q, 1));
            Assert.AreEqual(p, PointF64.Lerp(p, p, t));
            var (a, b) = ((SizeF32)new SizeF64(x, y), (SizeF32)new SizeF64(z, w));
            Assert.AreEqual(a, SizeF32.Lerp(a, b, 0));
            Assert.AreEqual(b, SizeF32.Lerp(a, b, 1));
            Assert.AreEqual(a, SizeF32.Lerp(a, a, (float)t));
            var (c, d) = (new InsetsF64(x, y, z, w), new InsetsF64(w, z, y, x));
            Assert.AreEqual(c, InsetsF64.Lerp(c, d, 0));
            Assert.AreEqual(d, InsetsF64.Lerp(c, d, 1));

            // Everywhere else it is within a few rounding errors of the exact line.
            ExactNumber exact = (ExactNumber)x + ((ExactNumber)z - x) * t;
            var error = ((ExactNumber)PointF64.Lerp(p, q, t).X - exact).Abs();
            Assert.IsTrue(error <= (Math.Abs(x) + Math.Abs(z)) * 4 * Math.ScaleB(1, -53), $"{x} {z} {t}: {error}");
        }
    }

    [TestMethod]
    public void Insets_AddUp()
    {
        var insets = new InsetsF64(1, 2, 3, 4);
        Assert.AreEqual((1.0, 2.0, 3.0, 4.0), (insets.Left, insets.Top, insets.Right, insets.Bottom));
        Assert.AreEqual(new SizeF64(4, 6), insets.Size);
        Assert.AreEqual(new InsetsF64(5, 5, 5, 5), new InsetsF64(5));
        Assert.AreEqual(new InsetsF64(8, 4, 8, 4), new InsetsF64(8, 4));
        Assert.AreEqual(new InsetsF64(2, 3, 4, 5), insets + new InsetsF64(1));
        Assert.AreEqual(new InsetsF64(0, 1, 2, 3), insets - new InsetsF64(1));
        Assert.AreEqual(new InsetsF64(2, 4, 6, 8), insets * 2);
        Assert.IsTrue(insets == new InsetsF64(1, 2, 3, 4) && insets != InsetsF64.Zero);
        var unknown = new InsetsF64(double.NaN);
        Assert.IsTrue(unknown.Equals(unknown) && unknown != new InsetsF64(double.NaN));
    }
}
