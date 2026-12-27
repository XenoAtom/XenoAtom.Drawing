using System.Globalization;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests;

[TestClass]
public sealed class PathBuilderTests
{
    [TestMethod]
    public void Contours_StartWithAMove()
    {
        var builder = new PathBuilder();
        Assert.IsTrue(builder.IsEmpty);
        Assert.AreEqual(PointF64.Zero, builder.CurrentPoint);
        Assert.AreSame(GeometryPath.Empty, builder.Build());

        // A second start replaces the first one. After the end, the next line starts where the contour did.
        builder.MoveTo(new(9, 9)).MoveTo(new(1, 2)).LineTo(new(3, 4)).QuadraticTo(new(5, 6), new(7, 8));
        Assert.AreEqual(new PointF64(7, 8), builder.CurrentPoint);
        builder.Close().Close();
        Assert.AreEqual(new PointF64(1, 2), builder.CurrentPoint);
        builder.CubicTo(new(11, 12), new(13, 14), new(15, 16)).MoveTo(new(17, 18));
        Assert.IsFalse(builder.IsEmpty);

        // The last start has nothing, so it is not a part of the path.
        CheckPath(builder.Build(),
            [PathVerb.Move, PathVerb.Line, PathVerb.Quadratic, PathVerb.Close, PathVerb.Move, PathVerb.Cubic],
            [new(1, 2), new(3, 4), new(5, 6), new(7, 8), new(1, 2), new(11, 12), new(13, 14), new(15, 16)]);

        // But it is still where the builder goes on. A closed contour without lines is a dot for a stroke with caps.
        builder.Close();
        Assert.AreEqual(PathVerb.Close, builder.Build().Verbs[^1]);
    }

    [TestMethod]
    public void Lines_NeedAStart()
    {
        var builder = new PathBuilder();
        Assert.ThrowsExactly<InvalidOperationException>(() => builder.LineTo(new(1, 1)));
        Assert.ThrowsExactly<InvalidOperationException>(() => builder.LinesTo(new(1, 1), new(2, 2)));
        Assert.ThrowsExactly<InvalidOperationException>(() => builder.QuadraticTo(default, default));
        Assert.ThrowsExactly<InvalidOperationException>(() => builder.CubicTo(default, default, default));
        Assert.ThrowsExactly<InvalidOperationException>(() => builder.ArcTo(new(1, 1), 0, ArcSize.Small, SweepDirection.Counterclockwise, new(1, 1)));
        Assert.ThrowsExactly<ArgumentNullException>(() => builder.AddPath(null!));
        Assert.IsTrue(builder.Close().LinesTo().AddPolygon().IsEmpty);
    }

    [TestMethod]
    public void ABuilder_CanBeUsedAgain()
    {
        var builder = new PathBuilder().MoveTo(new(1, 2)).LinesTo(new(3, 4), new(5, 6));
        var first = builder.Build();
        builder.LineTo(new(7, 8));
        var second = builder.Build();
        builder.Clear();
        Assert.IsTrue(builder.IsEmpty);
        Assert.ThrowsExactly<InvalidOperationException>(() => builder.LineTo(new(1, 1)));
        builder.MoveTo(new(-1, -1)).LineTo(new(-2, -2));
        CheckPath(first, [PathVerb.Move, PathVerb.Line, PathVerb.Line], [new(1, 2), new(3, 4), new(5, 6)]);
        CheckPath(second, [PathVerb.Move, PathVerb.Line, PathVerb.Line, PathVerb.Line], [new(1, 2), new(3, 4), new(5, 6), new(7, 8)]);
        CheckPath(builder.Build(), [PathVerb.Move, PathVerb.Line], [new(-1, -1), new(-2, -2)]);
    }

    [TestMethod]
    public void AddPath_KeepsContoursApart()
    {
        var other = new PathBuilder().AddRect(new(0, 0, 1, 2)).MoveTo(new(5, 5)).LineTo(new(6, 6)).Build();
        var builder = new PathBuilder().MoveTo(new(8, 8)).LineTo(new(9, 9)).MoveTo(new(7, 7));
        builder.AddPath(GeometryPath.Empty);
        Assert.AreEqual(new PointF64(7, 7), builder.CurrentPoint);

        // The open contour at the end goes on.
        builder.AddPath(other, Matrix3x2F64.CreateScale(2)).LineTo(new(20, 20)).Close();
        Assert.AreEqual(new PointF64(10, 10), builder.CurrentPoint);
        CheckPath(builder.Build(),
            [PathVerb.Move, PathVerb.Line, PathVerb.Move, PathVerb.Line, PathVerb.Line, PathVerb.Line, PathVerb.Close, PathVerb.Move, PathVerb.Line, PathVerb.Line, PathVerb.Close],
            [new(8, 8), new(9, 9), new(0, 0), new(2, 0), new(2, 4), new(0, 4), new(10, 10), new(12, 12), new(20, 20)]);

        // After a closed one, the next line starts where that one did.
        builder.Clear().AddPath(new PathBuilder().AddPolygon(new(1, 1), new(2, 1), new(2, 2)).Build()).LineTo(new(3, 3));
        CheckPath(builder.Build(),
            [PathVerb.Move, PathVerb.Line, PathVerb.Line, PathVerb.Close, PathVerb.Move, PathVerb.Line],
            [new(1, 1), new(2, 1), new(2, 2), new(1, 1), new(3, 3)]);
    }

    [TestMethod]
    public void Arcs_AreOnTheEllipse()
    {
        // The matrix makes the ellipse of the unit circle, so its inverse takes the curves back to it.
        var random = new RandomNumbers(1);
        for (var round = 0; round < 2000; round++)
        {
            var center = new PointF64(random.NextSmall() * 10, random.Next(-1e3, 1e3));
            var radius = new SizeF64(Math.Abs(random.NextFinite()) + 1e-3, Math.Abs(random.NextFinite()) + 1e-3);
            var rotation = random.Next(-10, 10);
            double start = random.NextInt(3) == 0 ? random.NextSmall() * Math.PI / 4 : random.Next(-10, 10), sweep = random.NextInt(3) == 0 ? random.NextSmall() * Math.PI / 2 : random.Next(-7, 7);
            var matrix = Matrix3x2F64.CreateScale(radius.Width, radius.Height) * Matrix3x2F64.CreateRotation(rotation) * Matrix3x2F64.CreateTranslation((SizeF64)center);
            Assert.IsTrue(matrix.TryInvert(out var inverse));

            // The coordinates of a tiny or a thin ellipse are rounded more than the curve deviates.
            var rounding = 1e-14 * (1e3 + radius.Width + radius.Height) / Math.Min(radius.Width, radius.Height);
            var path = new PathBuilder().ArcAround(center, radius, rotation, start, sweep).Build();
            if (sweep == 0)
            {
                Assert.IsTrue(path.IsEmpty);
                continue;
            }
            CheckArc(path.Transform(inverse), start, Math.Clamp(sweep, -2 * Math.PI, 2 * Math.PI), rounding, $"Round {round}: {center}, {radius}, {rotation}, {start}, {sweep}");
        }
    }

    [TestMethod]
    public void ArcTo_TakesTheWayOfItsFlags()
    {
        // An arc between two points of a known ellipse. The flags say which of the four it is.
        var random = new RandomNumbers(2);
        for (var round = 0; round < 2000; round++)
        {
            var radius = new SizeF64(random.Next(0.1, 100), random.Next(0.1, 100));
            var rotation = random.Next(-4, 4);
            var matrix = Matrix3x2F64.CreateScale(radius.Width, radius.Height) * Matrix3x2F64.CreateRotation(rotation) * Matrix3x2F64.CreateTranslation(random.Next(-100, 100), random.Next(-100, 100));
            Assert.IsTrue(matrix.TryInvert(out var inverse));
            double start = random.Next(-3, 3), sweep = random.Next(-6.2, 6.2);
            PointF64 from = matrix.Transform(new PointF64(Math.Cos(start), Math.Sin(start))), to = matrix.Transform(new PointF64(Math.Cos(start + sweep), Math.Sin(start + sweep)));
            var path = new PathBuilder().MoveTo(from).ArcTo(new(-radius.Width, radius.Height), rotation, Math.Abs(sweep) > Math.PI ? ArcSize.Large : ArcSize.Small, sweep > 0 ? SweepDirection.Clockwise : SweepDirection.Counterclockwise, to).Build();
            Assert.AreEqual(from, path.Points[0]);
            Assert.AreEqual(to, path.Points[^1]);

            // Close to half of the ellipse, its center moves a lot when the points are rounded.
            var sensitivity = 1 / Math.Max(1e-4, Math.Abs(Math.Cos(sweep / 2))) / Math.Min(1, Math.Abs(sweep));
            CheckArc(path.Transform(inverse), start, sweep, 1e-10 * sensitivity, $"Round {round}: {radius}, {rotation}, {start}, {sweep}");
        }
    }

    [TestMethod]
    public void AnArcAndItsReverse_HaveTheSamePoints()
    {
        // Two shapes with a common edge would have a gap otherwise. SVG path data is where such shapes come from most often.
        var random = new RandomNumbers(5);
        for (var round = 0; round < 2000; round++)
        {
            // Whole numbers give ends on a vertical or a horizontal line, and pieces whose ends have the same X up to rounding.
            double size = round % 2 == 0 ? 8 : 1000, degrees = round % 3 == 0 ? random.NextInt(8) * 45 : random.Next(-400, 400);
            PointF64 Next() => round % 3 == 0 ? new(random.NextInt(5) * size / 4, random.NextInt(5) * size / 4) : new(random.Next(-size, size), random.Next(-size, size));
            PointF64 start = Next(), end = Next();
            if (start == end)
            {
                continue;
            }
            // Some are too small, and grow.
            var radius = new SizeF64(random.Next(0.2, 2) * size, round % 4 == 0 ? size : random.Next(0.2, 2) * size);
            bool isLarge = round % 5 < 2, isClockwise = round % 7 < 3;

            var points = Create(start, end, isClockwise);
            var reverse = Create(end, start, !isClockwise);
            Array.Reverse(reverse);
            Assert.IsTrue(points.AsSpan().SequenceEqual(reverse), $"Round {round}: {string.Join(' ', points)} and {string.Join(' ', reverse)}");

            PointF64[] Create(PointF64 from, PointF64 to, bool isClockwise)
            {
                var path = new PathBuilder().MoveTo(from).ArcTo(radius, Math.IEEERemainder(degrees, 360) * (Math.PI / 180), isLarge ? ArcSize.Large : ArcSize.Small, isClockwise ? SweepDirection.Clockwise : SweepDirection.Counterclockwise, to).Build();
                var text = string.Create(CultureInfo.InvariantCulture, $"M{from.X:R} {from.Y:R}A{radius.Width:R} {radius.Height:R} {degrees:R} {(isLarge ? 1 : 0)} {(isClockwise ? 1 : 0)} {to.X:R} {to.Y:R}");
                var parsed = GeometryPath.Parse(text);
                Assert.IsTrue(path.Verbs.SequenceEqual(parsed.Verbs) && path.Points.SequenceEqual(parsed.Points), $"Round {round}: {text}");
                return path.Points.ToArray();
            }
        }
    }

    [TestMethod]
    public void ArcTo_OfSpecialEllipses()
    {
        // Too small: it grows to half of an ellipse with the same proportions.
        var path = new PathBuilder().MoveTo(new(0, 0)).ArcTo(new(1, 2), 0, ArcSize.Small, SweepDirection.Clockwise, new(10, 0)).Build();
        CheckArc(path.Transform(Matrix3x2F64.CreateTranslation(-5, 0) * Matrix3x2F64.CreateScale(1.0 / 5, 1.0 / 10)), Math.PI, Math.PI, 1e-12, "Too small");

        // Without a width or infinite: a line. Without a way: nothing.
        foreach (var radius in new SizeF64[] { new(0, 5), new(5, 0), new(double.PositiveInfinity, double.PositiveInfinity) })
        {
            CheckPath(new PathBuilder().MoveTo(new(1, 1)).ArcTo(radius, 1, ArcSize.Small, SweepDirection.Clockwise, new(2, 3)).Build(), [PathVerb.Move, PathVerb.Line], [new(1, 1), new(2, 3)]);
        }
        Assert.IsTrue(new PathBuilder().MoveTo(new(1, 1)).ArcTo(new(5, 5), 1, ArcSize.Large, SweepDirection.Clockwise, new(1, 1)).Build().IsEmpty);
        Assert.IsFalse(new PathBuilder().MoveTo(new(1, 1)).ArcTo(new(double.NaN, 5), 1, ArcSize.Large, SweepDirection.Clockwise, new(2, 1)).Build().IsFinite);

        // So large that the center would lose everything after the point: the height of the arc is still right.
        foreach (var radius in new[] { 1e6, 1e9, 1e12, 1e15 })
        {
            path = new PathBuilder().MoveTo(new(0, 0)).ArcTo(new(radius, radius), 0, ArcSize.Small, SweepDirection.Clockwise, new(1000, 0)).Build();
            Assert.AreEqual(2, path.Verbs.Length);
            var height = path.Points[1].Y * 0.375 + path.Points[2].Y * 0.375;
            Assert.AreEqual(-500 * 500 / (2 * radius), height, 1e-5 * 500 * 500 / radius + 1e-13, $"Radius {radius}");
        }
    }

    [TestMethod]
    public void ArcAround_AHugeStartAngleKeepsTheSweep()
    {
        const double angle = 1e30;
        var path = new PathBuilder().ArcAround(default, 1, angle, Math.PI / 2).Build();
        CheckArc(path, Math.Atan2(Math.Sin(angle), Math.Cos(angle)), Math.PI / 2, 1e-12, "A quarter turn");
    }

    [TestMethod]
    public void ArcTo_CanGrowATinyRadius()
    {
        var path = new PathBuilder().MoveTo(new(-2, 0)).ArcTo(new(double.Epsilon, double.Epsilon), 0, ArcSize.Small, SweepDirection.Clockwise, new(2, 0)).Build();
        CheckArc(path.Transform(Matrix3x2F64.CreateScale(0.5)), Math.PI, Math.PI, 1e-12, "A half turn");
    }

    [TestMethod]
    public void ArcAround_ConnectsWithTheContour()
    {
        // A piece of a cake.
        var path = new PathBuilder().MoveTo(new(5, 5)).ArcAround(new(5, 5), 2, 0, Math.PI / 2).Close().Build();
        CollectionAssert.AreEqual(new[] { PathVerb.Move, PathVerb.Line, PathVerb.Cubic, PathVerb.Cubic, PathVerb.Close }, path.Verbs.ToArray());
        Assert.AreEqual(new PointF64(7, 5), path.Points[1]);
        Assert.AreEqual(new PointF64(5, 7), path.Points[^1]);

        // Without a contour, or at the point where the last one ended, there is no line.
        path = new PathBuilder().ArcAround(new(0, 0), 1, 0, 10).ArcAround(new(2, 0), 1, Math.PI, 1).Build();
        Assert.IsFalse(path.Verbs.Contains(PathVerb.Line));
        Assert.AreEqual(10, path.Verbs.Length - 1);
        Assert.AreEqual(new PointF64(1, 0), path.Points[24]);
    }

    [TestMethod]
    [DataRow("M 30 10 A 20 5 0 0 1 10 15 A 20 5 0 0 1 -10 10 A 20 5 0 0 1 10 5 A 20 5 0 0 1 30 10 Z", false, DisplayName = "An ellipse")]
    [DataRow("M -4 5 H 24 A 6 2 0 0 1 30 7 V 13 A 6 2 0 0 1 24 15 H -4 A 6 2 0 0 1 -10 13 V 7 A 6 2 0 0 1 -4 5 Z", true, DisplayName = "A rounded rectangle")]
    public void Shapes_AreThePathsOfSvg(string text, bool isRoundedRect)
    {
        // SVG says where the outline of a shape starts, and dashes show it.
        var rect = new RectF64(-10, 5, 30, 15);
        var expected = GeometryPath.Parse(text);
        var path = (isRoundedRect ? new PathBuilder().AddRoundedRect(new(rect, new SizeF64(6, 2))) : new PathBuilder().AddEllipse(rect)).Build();
        CollectionAssert.AreEqual(expected.Verbs.ToArray(), path.Verbs.ToArray());
        for (var i = 0; i < expected.Points.Length; i++)
        {
            Assert.AreEqual(0, PointF64.Distance(expected.Points[i], path.Points[i]), 1e-12, $"Point {i}: {expected.Points[i]} and {path.Points[i]}");
        }
        Assert.AreEqual(expected.Shape, path.Shape);
        Assert.AreEqual(isRoundedRect ? PathShape.RoundedRectangle : PathShape.Ellipse, path.Shape);
    }

    [TestMethod]
    public void RoundedRect_HasNoLineThatRoundingLeft()
    {
        // Two radii that fill a side, at places where their sum is rounded.
        var random = new RandomNumbers(4);
        for (var round = 0; round < 5000; round++)
        {
            var rect = RectF64.FromSize(random.Next(-1e4, 1e4), random.Next(-1e4, 1e4), random.Next(1, 100), random.Next(1, 100));
            var part = random.Next(0.1, 0.9);
            var pill = new RoundedRectF64(rect, new SizeF64(rect.Width * part, 1), new SizeF64(rect.Width * (1 - part), 1), new SizeF64(rect.Width, 2), default);
            foreach (var shape in new[] { pill, new RoundedRectF64(rect, 1000), new RoundedRectF64(rect, rect.Size * 0.5) })
            {
                var path = new PathBuilder().AddRoundedRect(shape).Build();
                var (index, last) = (0, path.Points[0]);
                foreach (var verb in path.Verbs[1..^1])
                {
                    index += verb == PathVerb.Line ? 1 : 3;
                    Assert.IsTrue(PointF64.Distance(last, path.Points[index]) > 1e-9, $"Round {round}: {shape}");
                    last = path.Points[index];
                }
            }
        }
    }

    [TestMethod]
    public void NumbersThatAreNone_AreTakenAndMakeThePathInvalid()
    {
        var random = new RandomNumbers(3);
        var invalid = 0;
        for (var round = 0; round < 3000; round++)
        {
            PointF64 Next() => new(random.NextAny(), random.NextAny());
            var builder = new PathBuilder().MoveTo(Next());
            _ = random.NextInt(7) switch
            {
                0 => builder.LineTo(Next()),
                1 => builder.QuadraticTo(Next(), Next()),
                2 => builder.CubicTo(Next(), Next(), Next()),
                3 => builder.ArcTo(new(random.NextAny(), random.NextAny()), random.NextAny(), (ArcSize)random.NextInt(2), (SweepDirection)random.NextInt(2), Next()),
                4 => builder.ArcAround(Next(), new(random.NextAny(), random.NextAny()), random.NextAny(), random.NextAny(), random.NextAny()),
                5 => builder.AddEllipse(new(Next(), Next())),
                _ => builder.AddRoundedRect(new(new(Next(), Next()), random.NextAny())),
            };
            var path = builder.Build();
            Assert.AreEqual(path.Points.ToArray().All(point => point.IsFinite), path.IsFinite);
            Assert.IsTrue(path.IsFinite ? path.Bounds.IsFinite : path.Bounds == RectF64.Empty, $"Round {round}: {path.Bounds}");
            if (!path.IsFinite)
            {
                invalid++;
                Assert.AreEqual(PathShape.General, path.Shape);
                Assert.IsFalse(path.IsConvex);
            }
        }
        Assert.IsTrue(invalid > 500);
    }

    [TestMethod]
    public void AWarmBuilder_AllocatesNothing()
    {
        var builder = new PathBuilder();
        var path = new PathBuilder().AddEllipse(new(0, 0, 5, 5)).Build();
        var before = 0L;
        for (var i = 0; i < 2; i++)
        {
            before = GC.GetAllocatedBytesForCurrentThread();
            builder.Clear().MoveTo(new(1, 1)).LineTo(new(2, 2)).LinesTo(new(1, 2), new(3, 4)).QuadraticTo(new(1, 2), new(3, 4)).CubicTo(new(1, 2), new(3, 4), new(5, 6))
                .ArcTo(new(3, 2), 1, ArcSize.Large, SweepDirection.Counterclockwise, new(9, 9)).ArcAround(new(1, 1), 3, 0, 5).Close()
                .AddRect(new(1, 2, 3, 4)).AddRoundedRect(new(new(1, 2, 30, 40), 5)).AddEllipse(new(1, 2, 3, 4)).AddPath(path, Matrix3x2F64.CreateRotation(1));
        }
        Assert.AreEqual(before, GC.GetAllocatedBytesForCurrentThread());
    }

    private static void CheckPath(GeometryPath path, PathVerb[] verbs, PointF64[] points)
    {
        CollectionAssert.AreEqual(verbs, path.Verbs.ToArray());
        CollectionAssert.AreEqual(points, path.Points.ToArray());
    }

    // The path is an arc of the unit circle around the origin.
    private static void CheckArc(GeometryPath path, double start, double sweep, double rounding, string message)
    {
        var points = path.Points;
        var curveCount = path.Verbs.Length - 1;
        Assert.AreEqual(1 + curveCount * 3, points.Length, message);
        Assert.IsTrue(curveCount <= Math.Ceiling(Math.Abs(sweep) / (Math.PI / 4) - 1e-6), message);
        var worst = 0.0;
        for (var i = 0; i < curveCount; i++)
        {
            for (var j = 0; j <= 32; j++)
            {
                var point = Evaluate(points.Slice(i * 3, 4), j / 32.0);
                worst = Math.Max(worst, Math.Abs(((SizeF64)point).Length - 1));
            }
            var angle = start + sweep * (i + 1) / curveCount;
            Assert.IsTrue(PointF64.Distance(new(Math.Cos(angle), Math.Sin(angle)), points[i * 3 + 3]) <= 1e-9 + rounding, message);
        }
        Assert.IsTrue(worst <= 4.3e-6 + rounding, $"{message}: {worst}");
    }

    internal static PointF64 Evaluate(ReadOnlySpan<PointF64> curve, double t)
    {
        Span<PointF64> points = stackalloc PointF64[4];
        curve.CopyTo(points);
        for (var count = curve.Length - 1; count > 0; count--)
        {
            for (var i = 0; i < count; i++)
            {
                points[i] = PointF64.Lerp(points[i], points[i + 1], t);
            }
        }
        return points[0];
    }
}
