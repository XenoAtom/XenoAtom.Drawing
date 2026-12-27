using System.Numerics;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests;

/// <summary>
/// Rectangles against their definition: a set of points, with the left and the top edge and without the right and the bottom one.
/// </summary>
[TestClass]
public sealed class RectTests
{
    private const int Rounds = 50_000;

    private static readonly double[] s_edges = [double.NaN, double.NegativeInfinity, -2, -1, -0.0, 0, 1, 2, 3, double.PositiveInfinity];

    [TestMethod]
    public void F64_Edges_AreKept()
    {
        var rect = new RectF64(1, 2, 30, 40);
        Assert.AreEqual((1.0, 2.0, 30.0, 40.0), (rect.Left, rect.Top, rect.Right, rect.Bottom));
        Assert.AreEqual((29.0, 38.0), (rect.Width, rect.Height));
        Assert.AreEqual(new SizeF64(29, 38), rect.Size);
        Assert.AreEqual(new PointF64(1, 2), rect.TopLeft);
        Assert.AreEqual(new PointF64(30, 2), rect.TopRight);
        Assert.AreEqual(new PointF64(30, 40), rect.BottomRight);
        Assert.AreEqual(new PointF64(1, 40), rect.BottomLeft);
        Assert.AreEqual(new PointF64(15.5, 21), rect.Center);
        Assert.AreEqual(rect, new RectF64(new PointF64(1, 2), new PointF64(30, 40)));
        Assert.AreEqual(rect, new RectF64(new PointF64(1, 2), new SizeF64(29, 38)));
        Assert.AreEqual(rect, RectF64.FromSize(1, 2, 29, 38));
        Assert.AreEqual(rect, RectF64.FromPoints(new(30, 2), new(1, 40)));
        Assert.AreEqual(new RectF64(0, 1, 31, 41), rect.Inflate(1));
        Assert.AreEqual(new RectF64(0, 0, 33, 44), rect.Inflate(new InsetsF64(1, 2, 3, 4)));
        Assert.AreEqual(new RectF64(2, 4, 27, 36), rect.Deflate(new InsetsF64(1, 2, 3, 4)));
        Assert.IsTrue(rect.Deflate(new InsetsF64(20)).IsEmpty);
        Assert.AreEqual(new RectF64(2, 3, 29, 39), rect.Deflate(1));
        Assert.AreEqual(rect.Inflate(1), rect.Deflate(-1));
        Assert.IsTrue(rect.Deflate(20).IsEmpty);
        Assert.IsTrue(rect.Deflate(double.NaN).IsEmpty);
        Assert.AreEqual(new RectF64(11, 0, 40, 38), rect.Offset(new SizeF64(10, -2)));
        Assert.AreEqual(new RectF64(2, 4, 60, 80), rect * 2);
        Assert.AreEqual(new RectF64(0.5, 1, 15, 20), rect / 2);
        Assert.AreEqual(new PointF64(double.MaxValue, 0), new RectF64(double.MaxValue, -1, double.MaxValue, 1).Center);
    }

    [TestMethod]
    public void F64_Sets_MatchTheirDefinition()
    {
        // All pairs of edges, special numbers included, against the definition for one axis.
        var random = new RandomNumbers(1);
        for (var i = 0; i < Rounds; i++)
        {
            var (a, b) = (NextRect(random), NextRect(random));
            var (aIsEmpty, bIsEmpty) = (IsEmpty(a), IsEmpty(b));
            Assert.AreEqual(aIsEmpty, a.IsEmpty, $"{a}");

            var isShared = !aIsEmpty && !bIsEmpty && Math.Max(a.Left, b.Left) < Math.Min(a.Right, b.Right) && Math.Max(a.Top, b.Top) < Math.Min(a.Bottom, b.Bottom);
            var shared = isShared ? new RectF64(Math.Max(a.Left, b.Left), Math.Max(a.Top, b.Top), Math.Min(a.Right, b.Right), Math.Min(a.Bottom, b.Bottom)) : RectF64.Empty;
            Assert.AreEqual(shared, RectF64.Intersect(a, b), $"{a} and {b}");
            Assert.AreEqual(isShared, a.IntersectsWith(b), $"{a} and {b}");

            var union = aIsEmpty ? bIsEmpty ? RectF64.Empty : b : bIsEmpty ? a : new RectF64(Math.Min(a.Left, b.Left), Math.Min(a.Top, b.Top), Math.Max(a.Right, b.Right), Math.Max(a.Bottom, b.Bottom));
            Assert.AreEqual(union, RectF64.Union(a, b), $"{a} and {b}");

            Assert.AreEqual(!bIsEmpty && RectF64.Intersect(a, b) == b, a.Contains(b), $"{a} and {b}");
            var point = new PointF64(NextEdge(random), NextEdge(random));
            Assert.AreEqual(point.X >= a.Left && point.X < a.Right && point.Y >= a.Top && point.Y < a.Bottom, a.Contains(point), $"{a} and {point}");

            var isFinite = double.IsFinite(a.Left) && double.IsFinite(a.Top) && double.IsFinite(a.Right) && double.IsFinite(a.Bottom);
            Assert.AreEqual(isFinite, a.IsFinite, $"{a}");
            var isEqual = a.Left == b.Left && a.Top == b.Top && a.Right == b.Right && a.Bottom == b.Bottom;
            Assert.AreEqual(isEqual, a == b);
            Assert.AreEqual(!isEqual, a != b);
            Assert.AreEqual(a.Left.Equals(b.Left) && a.Top.Equals(b.Top) && a.Right.Equals(b.Right) && a.Bottom.Equals(b.Bottom), a.Equals(b));
            Assert.IsTrue(a.Equals((object)a));
            Assert.AreEqual(a.GetHashCode(), new RectF64(a.Left, a.Top, a.Right, a.Bottom).GetHashCode());
        }
    }

    [TestMethod]
    public void F32AndInt_DoWhatF64Does()
    {
        // Every result of a float or an int is exact in double, for these numbers.
        var random = new RandomNumbers(2);
        for (var i = 0; i < Rounds; i++)
        {
            var (a, b) = ((RectF32)NextRect(random), (RectF32)NextRect(random));
            var (wideA, wideB) = ((RectF64)a, (RectF64)b);
            Assert.AreEqual((a.Left, a.Top, a.Right, a.Bottom), ((float)wideA.Left, (float)wideA.Top, (float)wideA.Right, (float)wideA.Bottom));
            Assert.AreEqual(wideA.IsEmpty, a.IsEmpty);
            Assert.AreEqual(wideA.IsFinite, a.IsFinite);
            Assert.AreEqual(RectF64.Intersect(wideA, wideB), RectF32.Intersect(a, b), $"{a} and {b}");
            Assert.AreEqual(RectF64.Union(wideA, wideB), RectF32.Union(a, b), $"{a} and {b}");
            Assert.AreEqual(wideA.IntersectsWith(wideB), a.IntersectsWith(b));
            Assert.AreEqual(wideA.Contains(wideB), a.Contains(b));
            var point = new PointF32((float)NextEdge(random), (float)NextEdge(random));
            Assert.AreEqual(wideA.Contains(point), a.Contains(point), $"{a} and {point}");
            Assert.AreEqual(wideA == wideB, a == b);
            Assert.AreEqual(wideA.Equals(wideB), a.Equals(b));
            Assert.AreEqual(wideA.RoundOut(), a.RoundOut());
            Assert.AreEqual(wideA.Inflate(1.5), a.Inflate(1.5f));
            Assert.AreEqual(wideA.Offset(new SizeF64(1, -2)), a.Offset(new SizeF32(1, -2)));
            Assert.AreEqual(wideA * 2, a * 2);
            Assert.AreEqual(wideA / 2, a / 2);
            Assert.AreEqual((Rect32)wideA, (Rect32)a);

            var (c, d) = (NextRect32(random), NextRect32(random));
            RectF64 wideC = c, wideD = d;
            Assert.AreEqual(new RectF64(c.Left, c.Top, c.Right, c.Bottom), wideC);
            Assert.AreEqual(new RectF32(c.Left, c.Top, c.Right, c.Bottom), (RectF32)c);
            Assert.AreEqual(wideC.IsEmpty, c.IsEmpty);
            Assert.AreEqual(RectF64.Intersect(wideC, wideD), Rect32.Intersect(c, d), $"{c} and {d}");
            Assert.AreEqual(RectF64.Union(wideC, wideD), Rect32.Union(c, d), $"{c} and {d}");
            Assert.AreEqual(wideC.IntersectsWith(wideD), c.IntersectsWith(d));
            Assert.AreEqual(wideC.Contains(wideD), c.Contains(d));
            var pixel = new Point32(random.NextInt(7) - 3, random.NextInt(7) - 3);
            Assert.AreEqual(wideC.Contains(pixel), c.Contains(pixel));
            Assert.AreEqual(c == d, c.Equals(d));
            Assert.AreEqual(wideC.Inflate(-1), c.Inflate(-1));
            Assert.AreEqual(wideC.Offset(new SizeF64(3, 4)), c.Offset(new Size32(3, 4)));
            Assert.AreEqual(new Size32(c.Right - c.Left, c.Bottom - c.Top), c.Size);
            Assert.AreEqual(new Rect32(new Point32(c.Left, c.Top), new Point32(c.Right, c.Bottom)), Rect32.FromSize(c.Left, c.Top, c.Width, c.Height));
        }
    }

    [TestMethod]
    public void Round_MovesEachEdgeToTheNearestPixel()
    {
        var random = new RandomNumbers(4);
        for (var i = 0; i < Rounds; i++)
        {
            var rect = random.NextInt(2) == 0
                ? new RectF64(random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny())
                : RectF64.FromPoints(new(random.NextFinite(), random.NextFinite()), new(random.NextFinite(), random.NextFinite()));
            var rounded = new RectF64(GetNearest(rect.Left), GetNearest(rect.Top), GetNearest(rect.Right), GetNearest(rect.Bottom));
            Assert.AreEqual(IsEmpty(rounded) ? Rect32.Empty : rounded.RoundOut(), rect.Round(), $"{rect}");

            // Neighbors have the same edge.
            var (left, right) = (new RectF64(rect.Left, 0, rect.Top, 9), new RectF64(rect.Top, 0, rect.Right, 9));
            Assert.IsTrue(left.Round().IsEmpty || right.Round().IsEmpty || left.Round().Right == right.Round().Left);
        }
        Assert.AreEqual(new Rect32(2, -2, 3, 0), new RectF64(1.5, -2.5, 2.6, -0.5).Round());
        Assert.AreEqual(new Rect32(1, 2, 3, 4), new RectF64(1, 2, 3, 4).Round());
        Assert.AreEqual(new Rect32(0, 0, 1, 1), new RectF64(Math.BitDecrement(0.5), 0, 0.5, 1).Round());
        Assert.AreEqual(Rect32.Empty, new RectF64(0.6, 0, 1.4, 1).Round());
        Assert.AreEqual(int.MaxValue, new RectF64(double.NegativeInfinity, 0, double.PositiveInfinity, 1).Round().Width);

        // A box at a scale, as in the docs
        RectF64 pixels = (new RectF64(10, 10, 20, 21) * 1.25).Round();
        Assert.AreEqual(new RectF64(13, 13, 25, 26), pixels);

        static double GetNearest(double edge) => edge - Math.Floor(edge) >= 0.5 ? Math.Ceiling(edge) : Math.Floor(edge);
    }

    [TestMethod]
    public void RoundOut_GivesTheSmallestPixelsAroundTheRectangle()
    {
        var random = new RandomNumbers(3);
        for (var i = 0; i < Rounds; i++)
        {
            var rect = random.NextInt(2) == 0
                ? new RectF64(random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny())
                : RectF64.FromPoints(new(random.NextFinite(), random.NextFinite()), new(random.NextFinite(), random.NextFinite()));
            var actual = rect.RoundOut();
            if (IsEmpty(rect))
            {
                Assert.AreEqual(Rect32.Empty, actual, $"{rect}");
                continue;
            }

            Assert.AreEqual(new Rect32(Expected(Math.Floor(rect.Left)), Expected(Math.Floor(rect.Top)), Expected(Math.Ceiling(rect.Right)), Expected(Math.Ceiling(rect.Bottom))), actual, $"{rect}");
            Assert.IsTrue(actual.Width >= 0 && actual.Height >= 0);
        }
        Assert.AreEqual(new Rect32(1, -3, 2, 0), new RectF64(1.5, -2.1, 1.6, -0.1).RoundOut());
        Assert.AreEqual(new Rect32(1, 2, 3, 4), new RectF64(1, 2, 3, 4).RoundOut());
        Assert.AreEqual(int.MaxValue, new RectF64(double.NegativeInfinity, 0, double.PositiveInfinity, 1).RoundOut().Width);

        static int Expected(double edge) => (int)Math.Clamp(edge, -(1 << 30), (1 << 30) - 1);
    }

    [TestMethod]
    public void Lerp_IsExactAtBothEnds_AndForEqualValues()
    {
        var random = new RandomNumbers(4);
        for (var i = 0; i < 1000; i++)
        {
            var a = new RectF64(random.NextFinite(), random.NextFinite(), random.NextFinite(), random.NextFinite());
            var b = new RectF64(random.NextFinite(), random.NextFinite(), random.NextFinite(), random.NextFinite());
            var t = random.Next(-1, 2);
            Assert.AreEqual(a, RectF64.Lerp(a, b, 0));
            Assert.AreEqual(b, RectF64.Lerp(a, b, 1));
            Assert.AreEqual(a, RectF64.Lerp(a, a, t));
            Assert.AreEqual(PointF64.Lerp(a.TopLeft, b.TopLeft, t), RectF64.Lerp(a, b, t).TopLeft);
            Assert.AreEqual(PointF64.Lerp(a.BottomRight, b.BottomRight, t), RectF64.Lerp(a, b, t).BottomRight);
            var (c, d) = ((RectF32)a, (RectF32)b);
            Assert.AreEqual(c, RectF32.Lerp(c, d, 0));
            Assert.AreEqual(d, RectF32.Lerp(c, d, 1));
            Assert.AreEqual(PointF32.Lerp(c.TopRight, d.TopRight, (float)t), RectF32.Lerp(c, d, (float)t).TopRight);
        }
    }

    [TestMethod]
    public void RoundedRect_FollowsTheRuleOfCssForLargeRadii()
    {
        // The factor f of CSS Backgrounds 3, 5.5: the smallest quotient of a side and the sum of the two radii on it.
        var random = new RandomNumbers(5);
        for (var i = 0; i < Rounds; i++)
        {
            var rect = RectF64.FromSize(random.Next(-100, 100), random.Next(-100, 100), random.Next(0.001, 100), random.Next(0.001, 100));
            SizeF64 NextRadius() => random.NextInt(5) == 0 ? new(random.NextSmall(), random.NextSmall()) : new(random.Next(0, 80), random.Next(0, 80));
            SizeF64[] radii = [NextRadius(), NextRadius(), NextRadius(), NextRadius()];
            var shape = new RoundedRectF64(rect, radii[0], radii[1], radii[2], radii[3]);
            for (var j = 0; j < 4; j++)
            {
                radii[j] = radii[j].Width > 0 && radii[j].Height > 0 ? radii[j] : SizeF64.Zero;
            }
            double[] quotients =
            [
                rect.Width / (radii[0].Width + radii[1].Width), rect.Height / (radii[1].Height + radii[2].Height),
                rect.Width / (radii[2].Width + radii[3].Width), rect.Height / (radii[3].Height + radii[0].Height),
            ];
            var factor = Math.Min(1, quotients.Where(q => !double.IsNaN(q)).DefaultIfEmpty(1).Min());
            SizeF64[] actual = [shape.TopLeftRadius, shape.TopRightRadius, shape.BottomRightRadius, shape.BottomLeftRadius];
            for (var j = 0; j < 4; j++)
            {
                if (factor == 1)
                {
                    Assert.AreEqual(radii[j], actual[j]);
                }
                Assert.AreEqual(radii[j].Width * factor, actual[j].Width, 1e-12, $"{shape}");
                Assert.AreEqual(radii[j].Height * factor, actual[j].Height, 1e-12, $"{shape}");
            }

            // Corners overlap by no more than rounding errors, and a shape made again from its radii is the same.
            Assert.IsTrue(actual[0].Width + actual[1].Width <= rect.Width * (1 + 1e-14) && actual[3].Width + actual[2].Width <= rect.Width * (1 + 1e-14), $"{shape}");
            Assert.IsTrue(actual[0].Height + actual[3].Height <= rect.Height * (1 + 1e-14) && actual[1].Height + actual[2].Height <= rect.Height * (1 + 1e-14), $"{shape}");
            Assert.AreEqual(shape, new RoundedRectF64(rect, actual[0], actual[1], actual[2], actual[3]));
            Assert.AreEqual(shape, RoundedRectF64.Parse(shape.ToString()));

            // The fast case gives what the general one gives.
            var uniform = new RoundedRectF64(rect, radii[0]);
            var general = new RoundedRectF64(rect, radii[0], radii[0], radii[0], radii[0]);
            Assert.IsTrue(uniform.HasUniformRadius);
            Assert.AreEqual(uniform, new RoundedRectF64(rect, uniform.TopLeftRadius));
            Assert.AreEqual(uniform, uniform.Offset(SizeF64.Zero));
            Assert.AreEqual(general.TopLeftRadius.Width, uniform.TopLeftRadius.Width, 1e-12);
            Assert.AreEqual(general.TopLeftRadius.Height, uniform.TopLeftRadius.Height, 1e-12);
        }
    }

    [TestMethod]
    public void RoundedRect_SpecialRadii()
    {
        var rect = new RectF64(0, 0, 40, 20);
        Assert.AreEqual(new SizeF64(10, 10), new RoundedRectF64(rect, 1e300).TopLeftRadius);
        Assert.AreEqual(new SizeF64(10, 10), new RoundedRectF64(rect, double.PositiveInfinity).TopLeftRadius);
        Assert.IsTrue(new RoundedRectF64(rect, -1).IsRect);
        Assert.IsTrue(new RoundedRectF64(rect, double.NaN).IsRect);
        Assert.IsTrue(new RoundedRectF64(rect, new SizeF64(5, 0)).IsRect);
        Assert.IsTrue(new RoundedRectF64(rect, new SizeF64(double.PositiveInfinity, 5)).IsRect);
        Assert.IsTrue(new RoundedRectF64(rect, new SizeF64(5, double.PositiveInfinity)).IsRect);
        Assert.IsTrue(((RoundedRectF64)rect).IsRect);
        Assert.AreEqual(rect, ((RoundedRectF64)rect).Rect);
        var infinite = new RoundedRectF64(rect, double.PositiveInfinity, double.NaN, -3, double.PositiveInfinity);
        Assert.AreEqual(10, infinite.TopLeftRadius.Height, 1e-12);
        Assert.AreEqual(10, infinite.BottomLeftRadius.Height, 1e-12);
        Assert.AreEqual(SizeF64.Zero, infinite.TopRightRadius);
        Assert.IsTrue(new RoundedRectF64(RectF64.Empty, 5) is { IsEmpty: true, IsRect: true });
        Assert.IsTrue(new RoundedRectF64(new RectF64(double.NaN, 0, 1, 1), 5) is { IsEmpty: true, IsRect: true });
    }

    [TestMethod]
    public void RoundedRect_Contains_CoversTheRightArea()
    {
        // The area of the points found on a fine grid, against the formula: a corner takes (1 - π/4) of its box away.
        var shape = new RoundedRectF64(new RectF64(1, 2, 9, 8), new SizeF64(3, 2), new SizeF64(1, 1), new SizeF64(4, 3), SizeF64.Zero);
        const int steps = 100;
        var count = 0;
        for (var y = 0; y < 10 * steps; y++)
        {
            for (var x = 0; x < 10 * steps; x++)
            {
                count += shape.Contains(new((x + 0.5) / steps, (y + 0.5) / steps)) ? 1 : 0;
            }
        }
        var expected = 8 * 6 - (1 - Math.PI / 4) * (3 * 2 + 1 * 1 + 4 * 3);
        Assert.AreEqual(expected, count / (double)(steps * steps), 0.02);
        Assert.IsFalse(shape.Contains(new(1, 2)));
        Assert.IsTrue(shape.Contains(new(1, 4)));
        Assert.IsTrue(shape.Contains(new(4, 2)));
        Assert.IsFalse(shape.Contains(new(9, 5)));
        Assert.IsFalse(shape.Contains(new(double.NaN, 5)));
    }

    [TestMethod]
    public void RoundedRect_InsetsChangeTheRadii()
    {
        var shape = new RoundedRectF64(new RectF64(0, 0, 100, 50), 10, 20, 5, 0);
        var inner = shape.Deflate(new InsetsF64(6, 2, 4, 8));
        Assert.AreEqual(new RectF64(6, 2, 96, 42), inner.Rect);
        Assert.AreEqual(new SizeF64(4, 8), inner.TopLeftRadius);
        Assert.AreEqual(new SizeF64(16, 18), inner.TopRightRadius);
        Assert.AreEqual(SizeF64.Zero, inner.BottomRightRadius);
        Assert.AreEqual(SizeF64.Zero, inner.BottomLeftRadius);
        var outer = shape.Inflate(new InsetsF64(1, 2, 3, 4));
        Assert.AreEqual(new SizeF64(11, 12), outer.TopLeftRadius);
        Assert.AreEqual(SizeF64.Zero, outer.BottomLeftRadius);
        Assert.AreEqual(new RectF64(5, 6, 105, 56), shape.Offset(new SizeF64(5, 6)).Rect);
        Assert.AreEqual(shape.TopRightRadius, shape.Offset(new SizeF64(5, 6)).TopRightRadius);
        Assert.AreEqual(shape, RoundedRectF64.Lerp(shape, outer, 0));
        Assert.AreEqual(outer, RoundedRectF64.Lerp(shape, outer, 1));
        Assert.IsTrue(shape == RoundedRectF64.Parse(shape.ToString()) && shape != outer && shape.GetHashCode() == RoundedRectF64.Lerp(shape, shape, 0.3).GetHashCode());
    }

    [TestMethod]
    public void RoundedRect_OneDistanceForAllSides()
    {
        var shape = new RoundedRectF64(new RectF64(0, 0, 100, 50), 10, 20, 5, 0);
        Assert.AreEqual(new RoundedRectF64(new RectF64(3, 3, 97, 47), 7, 17, 2, 0), shape.Deflate(3));
        Assert.AreEqual(new RoundedRectF64(new RectF64(-3, -3, 103, 53), 13, 23, 8, 0), shape.Inflate(3));

        // A corner is sharp from the distance on that is its radius
        Assert.AreEqual(new RoundedRectF64(new RectF64(10, 10, 90, 40), 0, 10, 0, 0), shape.Deflate(10));
        Assert.AreEqual(new RoundedRectF64(new RectF64(20, 20, 80, 30), 0), shape.Deflate(20));
        Assert.IsTrue(shape.Deflate(24).IsRect && !shape.Deflate(24).IsEmpty);
        Assert.IsTrue(shape.Deflate(25).IsEmpty);

        // The edges are the ones of the rectangle, also when nothing is left of it, and no radius is negative or NaN
        foreach (var amount in new[] { 0, 0.5, 5, 10, 24.5, 25, 26, 60, 1e9, double.MaxValue, double.PositiveInfinity, double.NaN })
        {
            foreach (var distance in new[] { amount, -amount })
            {
                Check(shape.Rect.Deflate(distance), shape.Deflate(new InsetsF64(distance)), shape.Deflate(distance), $"Deflate({distance})");
                Check(shape.Rect.Inflate(distance), shape.Inflate(new InsetsF64(distance)), shape.Inflate(distance), $"Inflate({distance})");
            }
        }

        static void Check(RectF64 rect, RoundedRectF64 expected, RoundedRectF64 actual, string message)
        {
            Assert.AreEqual(rect, actual.Rect, message);
            Assert.AreEqual(expected, actual, message);
            foreach (var radius in new[] { actual.TopLeftRadius, actual.TopRightRadius, actual.BottomRightRadius, actual.BottomLeftRadius })
            {
                Assert.IsTrue(radius.Width >= 0 && radius.Height >= 0, $"{message}: {radius}");
                Assert.IsTrue(!rect.IsEmpty || radius == SizeF64.Zero, $"{message}: {radius}");
            }
        }
    }

    private static double NextEdge(RandomNumbers random) => s_edges[random.NextInt(s_edges.Length)];

    private static RectF64 NextRect(RandomNumbers random) => new(NextEdge(random), NextEdge(random), NextEdge(random), NextEdge(random));

    private static Rect32 NextRect32(RandomNumbers random) => new(random.NextInt(7) - 3, random.NextInt(7) - 3, random.NextInt(7) - 3, random.NextInt(7) - 3);

    private static bool IsEmpty(RectF64 rect) => double.IsNaN(rect.Left) || double.IsNaN(rect.Top) || double.IsNaN(rect.Right) || double.IsNaN(rect.Bottom) || rect.Left >= rect.Right || rect.Top >= rect.Bottom;
}
