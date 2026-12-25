using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests;

/// <summary>Lengths are compared with formulas, and with very many short lines.</summary>
[TestClass]
public sealed class PathMeasureTests
{
    [TestMethod]
    public void Lines_HaveExactPlaces()
    {
        // 4 + 6 + 4 + 6, where the last line is made by Close. Then an open contour with 5.
        var path = new PathBuilder().AddRect(new(1, 2, 5, 8)).MoveTo(new(10, 10)).LineTo(new(13, 14)).Build();
        var measure = new PathMeasure(path);
        Assert.AreSame(path, measure.Path);
        Assert.AreEqual(25.0, measure.Length);
        CheckPoint(measure, 0, new(1, 2), new(1, 0));
        CheckPoint(measure, -5, new(1, 2), new(1, 0));
        CheckPoint(measure, 1, new(2, 2), new(1, 0));

        // At a corner, and between two contours, what comes next counts.
        CheckPoint(measure, 4, new(5, 2), new(0, 1));
        CheckPoint(measure, 17, new(1, 5), new(0, -1));
        CheckPoint(measure, 20, new(10, 10), new(0.6, 0.8));
        CheckPoint(measure, 22.5, new(11.5, 12), new(0.6, 0.8));
        CheckPoint(measure, 25, new(13, 14), new(0.6, 0.8));
        CheckPoint(measure, double.PositiveInfinity, new(13, 14), new(0.6, 0.8));

        static void CheckPoint(PathMeasure measure, double distance, PointF64 point, SizeF64 direction)
        {
            Assert.IsTrue(measure.TryGetPoint(distance, out var actual, out var actualDirection));
            Assert.AreEqual(0, PointF64.Distance(point, actual), 1e-14, $"{actual} at {distance}");
            Assert.AreEqual(0, (direction - actualDirection).Length, 1e-14, $"{actualDirection} at {distance}");
        }
    }

    [TestMethod]
    public void Parabola_HasTheLengthOfItsFormula()
    {
        // y = x² from -1 to 1, in several sizes.
        var expected = Math.Sqrt(5) + Math.Asinh(2) / 2;
        foreach (var scale in new[] { 1e-300, 1e-160, 1, 12345, 1e160, 1e300 })
        {
            var measure = new PathMeasure(new PathBuilder().MoveTo(new(-scale, scale)).QuadraticTo(new(0, -scale), new(scale, scale)).Build());
            Assert.AreEqual(expected, measure.Length / scale, 1e-12, $"{scale}");
            Assert.IsTrue(measure.TryGetPoint(measure.Length / 2, out var middle, out var direction));
            Assert.AreEqual(0, PointF64.Distance(default, new(middle.X / scale, middle.Y / scale)), 1e-11, $"{scale}");
            Assert.AreEqual(0, (direction - new SizeF64(1, 0)).Length, 1e-11, $"{scale}");
        }
    }

    [TestMethod]
    public void Curves_HaveTheLengthOfManyLines()
    {
        var random = new RandomNumbers(1);
        for (var round = 0; round < 300; round++)
        {
            // Small whole numbers give cusps, loops, and curves that go back over themselves.
            var isSmall = round % 2 == 0;
            PointF64 Next() => isSmall ? new(random.NextSmall(), random.NextSmall()) : new(random.Next(-4, 4), random.Next(-4, 4));
            var path = new PathBuilder().MoveTo(Next()).CubicTo(Next(), Next(), Next()).QuadraticTo(Next(), Next()).Build();
            double expected = 0;
            var recorder = new LineRecorder();
            PathFlattener.Flatten(path, Matrix3x2F64.Identity, 1e-8, ref recorder);
            foreach (var (points, _) in recorder.Contours)
            {
                expected += points.Zip(points.Skip(1), PointF64.Distance).Sum();
            }

            // The lines are a little shorter than the curve.
            Assert.AreEqual(expected, new PathMeasure(path).Length, 2e-7, $"Round {round}: {string.Join(" ", path.Points.ToArray())}");
        }
    }

    [TestMethod]
    public void Points_AndPartsBelongTogether()
    {
        var random = new RandomNumbers(2);
        for (var round = 0; round < 300; round++)
        {
            PointF64 Next() => round % 2 == 0 ? new(random.NextSmall(), random.NextSmall()) : new(random.Next(-4, 4), random.Next(-4, 4));
            var builder = new PathBuilder().MoveTo(Next()).CubicTo(Next(), Next(), Next()).LineTo(Next());
            if (random.NextInt(2) == 0)
            {
                builder.Close();
            }
            var path = builder.MoveTo(Next()).QuadraticTo(Next(), Next()).LineTo(Next()).Close().Build();
            var measure = new PathMeasure(path);
            double start = random.Next(0, measure.Length), end = random.Next(start, measure.Length);
            if (measure.Length == 0 || end - start < 1e-3)
            {
                continue;
            }

            var part = measure.GetPart(start, end);
            var message = $"Round {round}, {start} to {end}";
            Assert.AreEqual(end - start, new PathMeasure(part).Length, 1e-8, message);
            measure.TryGetPoint(start, out var first, out var direction);
            Assert.AreEqual(0, PointF64.Distance(first, part.Points[0]), 1e-12, message);
            Assert.AreEqual(1, direction.Length, 1e-12, message);
            measure.TryGetPoint(end, out var last, out _);
            Assert.AreEqual(0, PointF64.Distance(last, part.Points[^1]), 1e-7, message);

            // A distance in the part is the same place as in the whole path.
            var partMeasure = new PathMeasure(part);
            for (var i = 1; i < 8; i++)
            {
                var distance = (end - start) * i / 8;
                partMeasure.TryGetPoint(distance, out var inPart, out _);
                measure.TryGetPoint(start + distance, out var inPath, out _);
                Assert.AreEqual(0, PointF64.Distance(inPart, inPath), 1e-7, message);
            }
        }
    }

    [TestMethod]
    public void Parts_KeepCurvesAndClosedContours()
    {
        var path = new PathBuilder().AddRect(new(0, 0, 10, 10)).MoveTo(new(20, 0)).QuadraticTo(new(30, 0), new(30, 10)).AddEllipse(new(40, 0, 50, 10)).Build();
        var measure = new PathMeasure(path);
        Assert.AreSame(path, measure.GetPart(0, measure.Length));
        Assert.AreSame(path, measure.GetPart(double.NegativeInfinity, double.PositiveInfinity));

        // The whole rectangle, and more: it stays closed. With a little less, it is open.
        CollectionAssert.AreEqual(new[] { PathVerb.Move, PathVerb.Line, PathVerb.Line, PathVerb.Line, PathVerb.Close, PathVerb.Move, PathVerb.Quadratic }, measure.GetPart(0, 45).Verbs.ToArray());
        CollectionAssert.AreEqual(new[] { PathVerb.Move, PathVerb.Line, PathVerb.Line, PathVerb.Line, PathVerb.Close }, measure.GetPart(0, 40).Verbs.ToArray());
        CollectionAssert.AreEqual(new[] { PathVerb.Move, PathVerb.Line, PathVerb.Line, PathVerb.Line, PathVerb.Line }, measure.GetPart(0, 39.9).Verbs.ToArray());
        var part = measure.GetPart(5, 15);
        CollectionAssert.AreEqual(new[] { new PointF64(5, 0), new(10, 0), new(10, 5) }, part.Points.ToArray());

        // The ellipse is closed by its last curve, without a line.
        var ellipse = measure.GetPart(measure.Length - 20, measure.Length);
        Assert.AreEqual(PathVerb.Cubic, ellipse.Verbs[^1]);
        var both = measure.GetPart(41, measure.Length);
        Assert.AreEqual(PathVerb.Close, both.Verbs[^1]);
        CollectionAssert.AreEqual(path.Points[^12..].ToArray(), both.Points[^12..].ToArray());
    }

    [TestMethod]
    public void SpecialPaths_HaveNoLength()
    {
        foreach (var path in new[]
                 {
                     GeometryPath.Empty,
                     new PathBuilder().MoveTo(new(5, 5)).LineTo(new(5, 5)).Build(),
                     new PathBuilder().MoveTo(new(5, 5)).LineTo(new(double.NaN, 5)).Build(),
                     new PathBuilder().MoveTo(new(5, 5)).CubicTo(new(5, 5), new(5, 5), new(5, double.PositiveInfinity)).Build(),
                 })
        {
            var measure = new PathMeasure(path);
            Assert.AreEqual(0.0, measure.Length);
            Assert.IsFalse(measure.TryGetPoint(0, out _, out _));
            Assert.IsTrue(measure.GetPart(0, 1).IsEmpty);
        }

        var line = new PathMeasure(new PathBuilder().MoveTo(new(0, 0)).LineTo(new(10, 0)).Build());
        Assert.IsFalse(line.TryGetPoint(double.NaN, out _, out _));
        foreach (var (start, end) in new[] { (5.0, 5.0), (6, 5), (-2, -1), (-2, 0), (10, 11), (double.NaN, 5), (5, double.NaN) })
        {
            Assert.IsTrue(line.GetPart(start, end).IsEmpty, $"{start} to {end}");
        }
        Assert.ThrowsExactly<ArgumentNullException>(() => new PathMeasure(null!));

        // Whatever the numbers are, it ends and gives finite numbers for a path whose length can be one.
        var random = new RandomNumbers(3);
        for (var round = 0; round < 5000; round++)
        {
            PointF64 Any() => new(random.NextAny(), random.NextAny());
            var path = new PathBuilder().MoveTo(Any()).QuadraticTo(Any(), Any()).CubicTo(Any(), Any(), Any()).Build();
            var measure = new PathMeasure(path);
            var isSmall = path.IsFinite && Math.Max(path.Bounds.Width, path.Bounds.Height) < 1e300;
            Assert.IsTrue(!isSmall || double.IsFinite(measure.Length), $"Round {round}: {measure.Length}");
            if (measure.TryGetPoint(measure.Length * 0.3, out var point, out var direction) && isSmall)
            {
                Assert.IsTrue(point.IsFinite && Math.Abs(direction.Length - 1) < 1e-9, $"Round {round}: {point}, {direction}");
            }
            measure.GetPart(measure.Length * 0.2, measure.Length * 0.7);
        }
    }
}
