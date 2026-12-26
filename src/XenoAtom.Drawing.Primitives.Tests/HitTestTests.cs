using XenoAtom.Drawing.Helpers;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests;

/// <summary>What is inside of a path. The judge is the winding number of <see cref="ReferenceRasterizer"/>, or exact numbers.</summary>
[TestClass]
public sealed class HitTestTests
{
    [TestMethod]
    public void HugeTriangles_HaveTheirDiagonalInTheRightPlace()
    {
        var triangle = GeometryPath.Parse("M-1e308 -1e308L1e308 1e308H-1e308Z");
        Assert.IsTrue(triangle.Contains(new(-1e307, 0), FillRule.NonZero));
        Assert.IsFalse(triangle.Contains(new(1e307, 0), FillRule.NonZero));
    }

    [TestMethod]
    public void Neighbors_AgreeAtTheExtremumOfACurve()
    {
        var left = GeometryPath.Parse("M0 0H1Q8 50 2 100H0Z");
        var right = GeometryPath.Parse("M25 100H2Q8 50 1 0H25Z");
        var point = new PointF64(62.0 / 13, 700.0 / 13);
        Assert.AreNotEqual(left.Contains(point, FillRule.NonZero), right.Contains(point, FillRule.NonZero));
    }

    [TestMethod]
    public void ATinyTriangle_KeepsItsLeftEdge()
    {
        const double unit = double.Epsilon;
        var path = new PathBuilder().AddPolygon(default, new(unit, 4 * unit), new(0, 4 * unit)).Build();
        Assert.IsTrue(path.Contains(new(0, unit), FillRule.NonZero));
    }

    [TestMethod]
    public void Shapes_ContainTheirLeftAndTopEdges()
    {
        var rect = new RectF64(1, 2, 4, 6);
        PointF64[] corners = [new(1, 2), new(4, 2), new(4, 6), new(1, 6)];
        for (var first = 0; first < 4; first++)
        {
            foreach (var step in new[] { 1, 3 })
            {
                var builder = new PathBuilder().MoveTo(corners[first]);
                for (var i = 1; i < 4; i++)
                {
                    builder.LineTo(corners[(first + i * step) % 4]);
                }

                // An open contour is filled as a closed one.
                foreach (var path in new[] { builder.Build(), builder.Close().Build() })
                {
                    for (var i = 0; i < 16 * 16; i++)
                    {
                        var point = new PointF64(i % 16 * 0.5, i / 16 * 0.5);
                        Assert.AreEqual(rect.Contains(point), path.Contains(point, FillRule.NonZero), $"{point}");
                        Assert.AreEqual(rect.Contains(point), path.Contains(point, FillRule.EvenOdd), $"{point}");
                    }
                }
            }
        }
    }

    [TestMethod]
    public void Polygons_HaveTheExactWinding()
    {
        // Among small whole numbers, many points are on an edge or at the height of a corner.
        var random = new RandomNumbers(1);
        for (var round = 0; round < 4000; round++)
        {
            // Many lines have a way of their own.
            var points = Enumerable.Range(0, 2 + random.NextInt(round < 3000 ? 7 : 40)).Select(_ => new PointF64(random.NextSmall(), random.NextSmall())).ToArray();
            var path = new PathBuilder().MoveTo(points[0]).LinesTo(points.AsSpan(1)).Close().Build();
            for (var i = 0; i < 11 * 11 * 4; i++)
            {
                var point = new PointF64(i % 22 * 0.5 - 5, i / 22 * 0.5 - 5);
                CheckWinding(path, point, GetExactWinding(points, point), $"Round {round} at {point}");
            }
        }

        static int GetExactWinding(PointF64[] points, PointF64 point)
        {
            var winding = 0;
            for (var i = 0; i < points.Length; i++)
            {
                PointF64 from = points[i], to = points[(i + 1) % points.Length];
                if (from.Y <= point.Y == to.Y <= point.Y)
                {
                    continue;
                }
                var (top, bottom) = from.Y < to.Y ? (from, to) : (to, from);
                ExactNumber x = point.X, y = point.Y;
                if ((x - top.X) * ((ExactNumber)bottom.Y - top.Y) >= (y - top.Y) * ((ExactNumber)bottom.X - top.X))
                {
                    winding += from.Y < to.Y ? -1 : 1;
                }
            }
            return winding;
        }
    }

    [TestMethod]
    public void ManyLines_AgreeWithOneByOne()
    {
        // A path that starts with many lines goes another way than one that starts with a contour of a single line, which contains nothing.
        var random = new RandomNumbers(8);
        for (var round = 0; round < 3000; round++)
        {
            PointF64 Next() => new(random.NextSmall(), random.NextSmall());
            PathBuilder path = new(), other = new PathBuilder().MoveTo(Next()).LineTo(Next());
            for (var i = random.NextInt(4); i >= 0; i--)
            {
                var start = Next();
                var lines = Enumerable.Range(0, random.NextInt(3) == 0 ? random.NextInt(3) : random.NextInt(30)).Select(_ => Next()).ToArray();
                PointF64 control = Next(), end = Next();
                var (hasCurve, isClosed) = (random.NextInt(3) == 0, random.NextInt(2) == 0);
                foreach (var builder in new[] { path, other })
                {
                    builder.MoveTo(start).LinesTo(lines);
                    if (hasCurve)
                    {
                        builder.QuadraticTo(control, end).LinesTo(lines);
                    }
                    if (isClosed)
                    {
                        builder.Close();
                    }
                }
            }
            GeometryPath first = path.Build(), second = other.Build();
            for (var i = 0; i < 50; i++)
            {
                var point = Next() * 0.5;
                var expected = PathWinding.GetWinding(second.Verbs, second.Points, point);
                Assert.AreEqual(expected, PathWinding.GetWinding(first.Verbs, first.Points, point), $"Round {round} at {point}");
            }
        }
    }

    [TestMethod]
    public void Curves_AgreeWithManyLines()
    {
        var random = new RandomNumbers(2);
        var count = 0;
        for (var round = 0; round < 400; round++)
        {
            var isSmall = random.NextInt(2) == 0;
            PointF64 Next() => isSmall ? new(random.NextSmall() * 100, random.NextSmall() * 100) : new(random.Next(-500, 500), random.Next(-500, 500));
            var builder = new PathBuilder();
            for (var i = random.NextInt(3); i >= 0; i--)
            {
                builder.MoveTo(Next());
                for (var j = random.NextInt(3); j >= 0; j--)
                {
                    _ = random.NextInt(3) switch { 0 => builder.LineTo(Next()), 1 => builder.QuadraticTo(Next(), Next()), _ => builder.CubicTo(Next(), Next(), Next()) };
                }
            }

            var path = builder.Build();
            const double Error = 1e-4;
            var recorder = new LineRecorder();
            PathFlattener.Flatten(path, Matrix3x2F64.Identity, Error, ref recorder);
            var reference = recorder.ToRasterizer();
            var edges = recorder.Contours.SelectMany(contour => contour.Points.Zip(contour.Points.Skip(1).Append(contour.Points[0]))).ToArray();
            for (var i = 0; i < 60; i++)
            {
                // Half of the points are next to an edge.
                var point = Next();
                if (i % 2 == 0)
                {
                    var (from, to) = edges[random.NextInt(edges.Length)];
                    point = PointF64.Lerp(from, to, random.Next(0, 1)) + new SizeF64(random.Next(-1, 1), random.Next(-1, 1)) * Math.ScaleB(1, -random.NextInt(12));
                }
                if (edges.All(edge => GetDistance(point, edge.First, edge.Second) > 2 * Error))
                {
                    CheckWinding(path, point, reference.GetWinding(point), $"Round {round} at {point}");
                    count++;
                }
            }
        }
        Assert.IsTrue(count > 18_000, $"{count} points");
    }

    [TestMethod]
    public void Curves_AreExactUpToRounding()
    {
        // y = x² from -1 to 1, closed at the bottom, and y = (x / 3)³ from 0 to 3, closed by the line y = x / 3.
        var parabola = new PathBuilder().MoveTo(new(-1, 1)).QuadraticTo(new(0, -1), new(1, 1)).Close().Build();
        var cubic = new PathBuilder().MoveTo(new(0, 0)).CubicTo(new(1, 0), new(2, 0), new(3, 1)).Close().Build();
        var random = new RandomNumbers(6);
        for (var round = 0; round < 20_000; round++)
        {
            // From 0.01 down to a few last bits.
            var distance = Math.ScaleB(random.NextInt(2) == 0 ? 0.01 : -0.01, -random.NextInt(42));
            var x = random.Next(-0.99, 0.99);
            Assert.AreEqual(distance > 0, parabola.Contains(new(x, x * x + distance), FillRule.NonZero), $"{distance} below x² at {x}");
            x = random.Next(0.35, 2.65);
            Assert.AreEqual(distance > 0, cubic.Contains(new(x, x / 3 * (x / 3) * (x / 3) + distance), FillRule.NonZero), $"{distance} below x³ at {x}");
        }
    }

    [TestMethod]
    public void Neighbors_ShareNoPointAndHaveNoGap()
    {
        // A rectangle, cut into two parts by a curve. The curve goes the other way in the second part.
        var random = new RandomNumbers(3);
        for (var round = 0; round < 500; round++)
        {
            double start = random.Next(20, 80), end = random.Next(20, 80);
            PointF64 control1 = new(random.Next(0, 100), random.Next(0, 100)), control2 = new(random.Next(0, 100), random.Next(0, 100));
            PathBuilder left = new PathBuilder().MoveTo(new(0, 0)).LineTo(new(start, 0)), right = new PathBuilder().MoveTo(new(100, 100)).LineTo(new(end, 100));
            switch (round % 3)
            {
                case 0:
                    left.LineTo(new(end, 100));
                    right.LineTo(new(start, 0));
                    break;
                case 1:
                    left.QuadraticTo(control1, new(end, 100));
                    right.QuadraticTo(control1, new(start, 0));
                    break;
                default:
                    left.CubicTo(control1, control2, new(end, 100));
                    right.CubicTo(control2, control1, new(start, 0));
                    break;
            }
            GeometryPath first = left.LineTo(new(0, 100)).Close().Build(), second = right.LineTo(new(100, 0)).Close().Build();
            for (var i = 0; i < 200; i++)
            {
                // As near to the curve as numbers can be: the last bits decide.
                var t = random.Next(0, 1);
                var point = GetPoint(round % 3, new(start, 0), control1, control2, new(end, 100), t);
                point = new(BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(point.X) + (long)random.NextSmall()), point.Y);
                if (point.X is >= 0 and < 100 && point.Y is >= 0 and < 100)
                {
                    // A curve with a loop goes around some points twice in one part, and once backwards in the other one.
                    Assert.AreNotEqual(first.Contains(point, FillRule.EvenOdd), second.Contains(point, FillRule.EvenOdd), $"Round {round} at {point}");
                }
            }
        }

        static PointF64 GetPoint(int degree, PointF64 p0, PointF64 p1, PointF64 p2, PointF64 p3, double t)
        {
            switch (degree)
            {
                case 0:
                    return PointF64.Lerp(p0, p3, t);
                case 1:
                    return PointF64.Lerp(PointF64.Lerp(p0, p1, t), PointF64.Lerp(p1, p3, t), t);
                default:
                    PointF64 p01 = PointF64.Lerp(p0, p1, t), p12 = PointF64.Lerp(p1, p2, t), p23 = PointF64.Lerp(p2, p3, t);
                    return PointF64.Lerp(PointF64.Lerp(p01, p12, t), PointF64.Lerp(p12, p23, t), t);
            }
        }
    }

    [TestMethod]
    public void Rules_DifferWhereAContourIsInAnother()
    {
        // A star that crosses itself, and a rectangle with another one in it, once in the same and once in the other direction.
        var star = new PathBuilder().MoveTo(new(50, 0)).LinesTo([new(79, 90), new(2, 35), new(98, 35), new(21, 90)]).Close().Build();
        Check(star, new(50, 50), true, false);
        Check(star, new(50, 20), true, true);
        Check(star, new(5, 5), false, false);

        var builder = new PathBuilder().AddRect(new(0, 0, 10, 10)).AddRect(new(2, 2, 8, 8));
        Check(builder.Build(), new(5, 5), true, false);
        Check(builder.Build(), new(1, 5), true, true);
        builder.Clear().AddRect(new(0, 0, 10, 10)).MoveTo(new(2, 2)).LinesTo([new(2, 8), new(8, 8), new(8, 2)]).Close();
        Check(builder.Build(), new(5, 5), false, false);

        static void Check(GeometryPath path, PointF64 point, bool isNonZero, bool isEvenOdd)
        {
            Assert.AreEqual(isNonZero, path.Contains(point, FillRule.NonZero));
            Assert.AreEqual(isEvenOdd, path.Contains(point, FillRule.EvenOdd));
            Assert.AreEqual(isNonZero, path.Contains(point));
        }
    }

    [TestMethod]
    public void Scale_DoesNotMatter()
    {
        // Products of these numbers would be infinite, or 0.
        var random = new RandomNumbers(4);
        for (var round = 0; round < 300; round++)
        {
            PointF64 Next() => new(random.Next(-1, 1), random.Next(-1, 1));
            var path = new PathBuilder().MoveTo(Next()).LineTo(Next()).QuadraticTo(Next(), Next()).CubicTo(Next(), Next(), Next()).Build();
            foreach (var exponent in new[] { -900, -500, 500, 1000, 1022 })
            {
                var scale = Math.ScaleB(1, exponent);
                var scaled = path.Transform(Matrix3x2F64.CreateScale(scale));
                for (var i = 0; i < 20; i++)
                {
                    var point = Next();
                    Assert.AreEqual(path.Contains(point, FillRule.EvenOdd), scaled.Contains(new(point.X * scale, point.Y * scale), FillRule.EvenOdd), $"Round {round}, 2^{exponent}, {point}");
                }
            }
        }
    }

    [TestMethod]
    public void SpecialNumbers_AreOutside()
    {
        var circle = new PathBuilder().AddEllipse(new(-10, -10, 10, 10)).Build();
        foreach (var special in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity, double.MaxValue })
        {
            Assert.IsFalse(circle.Contains(new(special, 0), FillRule.NonZero));
            Assert.IsFalse(circle.Contains(new(0, special), FillRule.NonZero));
        }
        Assert.IsFalse(GeometryPath.Empty.Contains(default, FillRule.NonZero));
        Assert.IsFalse(new PathBuilder().MoveTo(new(0, 0)).LinesTo([new(9, 0), new(double.NaN, 9), new(0, 9)]).Build().Contains(new(1, 1), FillRule.NonZero));

        // Whatever the numbers are, it ends.
        var random = new RandomNumbers(5);
        for (var round = 0; round < 20_000; round++)
        {
            PointF64 Any() => new(random.NextAny(), random.NextAny());
            var path = new PathBuilder().MoveTo(Any()).QuadraticTo(Any(), Any()).CubicTo(Any(), Any(), Any()).Build();
            path.Contains(Any(), FillRule.NonZero);
            path.Contains(path.Points[round % path.Points.Length], FillRule.NonZero);
        }
    }

    [TestMethod]
    public void Strokes_ContainWhatTheReferenceCovers()
    {
        var random = new RandomNumbers(7);
        int inside = 0, outside = 0;
        for (var round = 0; round < 300; round++)
        {
            var size = Math.ScaleB(1, random.NextInt(11));
            PointF64 Next() => round % 3 == 0 ? new(random.NextSmall() * size / 8, random.NextSmall() * size / 8) : new(random.Next(0, size), random.Next(0, size));
            var builder = new PathBuilder().MoveTo(Next());
            for (var i = random.NextInt(4); i >= 0; i--)
            {
                _ = random.NextInt(3) switch { 0 => builder.LineTo(Next()), 1 => builder.QuadraticTo(Next(), Next()), _ => builder.CubicTo(Next(), Next(), Next()) };
            }
            var path = random.NextInt(2) == 0 ? builder.Close().Build() : builder.Build();
            var stroke = new Stroke(size * Math.ScaleB(random.Next(0.5, 1), -random.NextInt(6)))
            {
                Join = (LineJoin)random.NextInt(3),
                Cap = (LineCap)random.NextInt(3),
                Dashes = random.NextInt(3) == 0 ? [size * random.Next(0.05, 0.5), size * random.Next(0.05, 0.5)] : [],
                DashOffset = random.Next(-size, size),
            };

            // Points on the path, up to a width away from it.
            var tolerance = stroke.Width / 4096;
            var reference = new StrokeReference(path, stroke, Matrix3x2F64.Identity, tolerance / 4);
            var measure = new PathMeasure(path);
            for (var i = 0; i < 30; i++)
            {
                measure.TryGetPoint(random.Next(0, measure.Length), out var point, out _);
                point += new SizeF64(random.Next(-1, 1), random.Next(-1, 1)) * stroke.Width;
                var contains = path.StrokeContains(point, stroke);
                Assert.IsTrue(reference.Allows(point, contains ? 1 : 0, 2 * tolerance), $"Round {round} of size {size} at {point}: {contains}, width {stroke.Width}");
                _ = contains ? inside++ : outside++;
            }
        }
        Assert.IsTrue(inside > 2000 && outside > 2000, $"{inside} inside, {outside} outside");
    }

    [TestMethod]
    public void Strokes_HaveTheEdgesOfARectangle()
    {
        // The left and the top edges belong to the line, also those of the hole: there, they are the right and the bottom edges of the line.
        var path = new PathBuilder().AddRect(new(2, 2, 8, 8)).Build();
        RectF64 outer = new(1, 1, 9, 9), hole = new(3, 3, 7, 7);
        for (var i = 0; i < 21 * 21; i++)
        {
            var point = new PointF64(i % 21 * 0.5, i / 21 * 0.5);
            Assert.AreEqual(outer.Contains(point) && !hole.Contains(point), path.StrokeContains(point, new Stroke(2)), $"{point}");
        }

        // Joins, caps and dashes count.
        var line = new PathBuilder().MoveTo(new(0, 0)).LineTo(new(10, 0)).LineTo(new(10, 10)).Build();
        Assert.IsTrue(line.StrokeContains(new(10.9, -0.9), new Stroke(2)));
        Assert.IsFalse(line.StrokeContains(new(10.9, -0.9), new Stroke(2) { Join = LineJoin.Round }));
        Assert.IsFalse(line.StrokeContains(new(-0.5, 0), new Stroke(2)));
        Assert.IsTrue(line.StrokeContains(new(-0.5, 0), new Stroke(2) { Cap = LineCap.Round }));
        Assert.IsFalse(line.StrokeContains(new(-0.9, -0.9), new Stroke(2) { Cap = LineCap.Round }));
        Assert.IsTrue(line.StrokeContains(new(-0.9, -0.9), new Stroke(2) { Cap = LineCap.Square }));
        Assert.IsTrue(line.StrokeContains(new(3, 0), new Stroke(2) { Dashes = [4, 2] }));
        Assert.IsFalse(line.StrokeContains(new(5, 0), new Stroke(2) { Dashes = [4, 2] }));
        Assert.IsTrue(line.StrokeContains(new(5, 0), new Stroke(2) { Dashes = [4, 2], DashOffset = 4 - 2 }));
    }

    [TestMethod]
    public void Strokes_OfSpecialNumbers()
    {
        var circle = new PathBuilder().AddEllipse(new(-10, -10, 10, 10)).Build();
        foreach (var special in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity, double.MaxValue })
        {
            Assert.IsFalse(circle.StrokeContains(new(special, 0), new Stroke(2)));
            Assert.IsFalse(circle.StrokeContains(new(0, special), new Stroke(2)));
        }
        foreach (var width in new[] { 0, -2, double.NaN, double.PositiveInfinity, double.Epsilon })
        {
            Assert.IsFalse(circle.StrokeContains(new(3, 3), new Stroke(width)));
        }
        Assert.IsFalse(circle.StrokeContains(new(10, 0), default));
        Assert.IsFalse(GeometryPath.Empty.StrokeContains(default, new Stroke(2)));

        // Whatever the numbers are, it ends.
        var random = new RandomNumbers(8);
        for (var round = 0; round < 5000; round++)
        {
            PointF64 Any() => new(random.NextAny(), random.NextAny());
            var path = new PathBuilder().MoveTo(Any()).QuadraticTo(Any(), Any()).CubicTo(Any(), Any(), Any()).Build();
            var stroke = new Stroke(random.NextAny()) { Dashes = round % 2 == 0 ? [] : [Math.Abs(random.NextAny()), Math.Abs(random.NextAny())], DashOffset = random.NextAny() };
            path.StrokeContains(Any(), stroke);
            path.StrokeContains(path.Points[round % path.Points.Length], stroke);
        }
    }

    [TestMethod]
    public void HitTests_AllocateNothing()
    {
        var path = new PathBuilder().AddEllipse(new(0, 0, 100, 100)).AddRect(new(5, 5, 50, 50)).Build();
        Stroke solid = new(3), dashed = new(3) { Dashes = [5, 3], Cap = LineCap.Round };
        for (var i = 0; i < 10; i++)
        {
            path.Contains(new(3, 40), FillRule.NonZero);
            path.StrokeContains(new(3, 40), solid);
            path.StrokeContains(new(3, 40), dashed);
        }
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++)
        {
            var point = new PointF64(i * 0.1, i * 0.05);
            path.Contains(point, FillRule.NonZero);
            path.StrokeContains(point, solid);
            path.StrokeContains(point, dashed);
        }
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    private static void CheckWinding(GeometryPath path, PointF64 point, int winding, string message)
    {
        Assert.AreEqual(winding != 0, path.Contains(point, FillRule.NonZero), message);
        Assert.AreEqual(winding % 2 != 0, path.Contains(point, FillRule.EvenOdd), message);
    }

    private static double GetDistance(PointF64 point, PointF64 from, PointF64 to)
    {
        var way = to - from;
        var t = way.LengthSquared > 0 ? Math.Clamp(SizeF64.Dot(point - from, way) / way.LengthSquared, 0, 1) : 0;
        return PointF64.Distance(point, from + way * t);
    }
}
