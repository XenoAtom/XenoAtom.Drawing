using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests;

[TestClass]
public sealed class GeometryPathTests
{
    [TestMethod]
    public void Bounds_AreTheOnesOfTheCurves()
    {
        var random = new RandomNumbers(1);
        for (var round = 0; round < 5000; round++)
        {
            PointF64 Next() => random.NextInt(3) == 0 ? new(random.NextSmall(), random.NextSmall()) : new(random.Next(-100, 100), random.Next(-100, 100));
            var builder = new PathBuilder().MoveTo(Next());
            for (var i = random.NextInt(3); i >= 0; i--)
            {
                _ = random.NextInt(3) switch
                {
                    0 => builder.LineTo(Next()),
                    1 => builder.QuadraticTo(Next(), Next()),
                    _ => builder.CubicTo(Next(), Next(), Next()),
                };
            }

            // Near its extremum, a curve is flat: the error of the samples is the square of their distance.
            const int samples = 2000;
            var path = builder.Build();
            var (index, points) = (1, new List<PointF64> { path.Points[0] });
            foreach (var verb in path.Verbs[1..])
            {
                var count = verb == PathVerb.Line ? 2 : verb == PathVerb.Quadratic ? 3 : 4;
                for (var i = 1; i <= samples; i++)
                {
                    points.Add(PathBuilderTests.Evaluate(path.Points.Slice(index - 1, count), i / (double)samples));
                }
                index += count - 1;
            }
            var expected = RectF64.FromPoints(points.ToArray());
            var bounds = path.Bounds;
            Assert.IsTrue(bounds.Left <= expected.Left + 1e-12 && bounds.Top <= expected.Top + 1e-12 && bounds.Right >= expected.Right - 1e-12 && bounds.Bottom >= expected.Bottom - 1e-12, $"Round {round}: {bounds} is too small for {expected}");
            Assert.IsTrue(bounds.Left >= expected.Left - 1e-3 && bounds.Top >= expected.Top - 1e-3 && bounds.Right <= expected.Right + 1e-3 && bounds.Bottom <= expected.Bottom + 1e-3, $"Round {round}: {bounds} is too large for {expected}");
        }
    }

    [TestMethod]
    public void Bounds_OfHugeCurves()
    {
        const double huge = 1e308;
        var path = new PathBuilder().MoveTo(new(-huge, 0)).CubicTo(new(-huge, huge), new(huge, huge), new(huge, 0)).QuadraticTo(new(0, -huge), new(-huge, 0)).Build();
        Assert.AreEqual(-huge, path.Bounds.Left);
        Assert.AreEqual(huge, path.Bounds.Right);
        Assert.AreEqual(0.75, path.Bounds.Bottom / huge, 1e-12);
        Assert.AreEqual(-0.5, path.Bounds.Top / huge, 1e-12);

        Assert.AreEqual(RectF64.Empty, GeometryPath.Empty.Bounds);
        Assert.IsTrue(GeometryPath.Empty.IsFinite);
        Assert.IsTrue(GeometryPath.Empty.IsEmpty);
    }

    [TestMethod]
    public void Bounds_OfAQuadraticAtTheEndsOfTheNumberRange()
    {
        const double large = double.MaxValue;
        var path = new PathBuilder().MoveTo(new(-large, 0)).QuadraticTo(new(large, double.Epsilon), new(-large, 0)).Build();
        Assert.AreEqual(0, path.Bounds.Right);
        Assert.IsTrue(path.Bounds.IsFinite);
    }

    [TestMethod]
    public void Shapes_AreFound()
    {
        var random = new RandomNumbers(2);
        for (var round = 0; round < 2000; round++)
        {
            var offset = random.NextInt(2) == 0 ? 0 : random.NextFinite();
            var rect = RectF64.FromSize(offset, random.Next(-50, 50), random.Next(0.1, 100), random.Next(0.1, 100));
            double Radius() => random.NextInt(3) == 0 ? 0 : random.Next(0, 30);
            SizeF64 Corner() => new(Radius(), Radius());
            var roundedRect = new RoundedRectF64(rect, Corner(), Corner(), Corner(), Corner());

            // Quarters of a turn and mirrors keep the shape.
            var matrix = Matrix3x2F64.CreateScale(random.NextInt(2) == 0 ? -2 : 0.3, 5) * Matrix3x2F64.CreateRotation(random.NextInt(4) * Math.PI / 2) * Matrix3x2F64.CreateTranslation(random.Next(-9, 9), 7);
            var path = new PathBuilder().AddRoundedRect(roundedRect).Build();
            CheckRoundedRect(path, roundedRect);
            Assert.AreEqual(path.Shape, path.Transform(matrix).Shape);
            CheckSamePoints(path.Transform(matrix));

            path = new PathBuilder().AddEllipse(rect).Build();
            Assert.AreEqual(PathShape.Ellipse, path.Shape);
            Assert.IsTrue(path.TryGetEllipse(out var ellipse));
            Assert.AreEqual(rect, ellipse);
            CheckRoundedRect(path, new(rect, rect.Size * 0.5));
            Assert.AreEqual(PathShape.Ellipse, path.Transform(matrix).Shape);
            CheckSamePoints(path.Transform(matrix));

            path = new PathBuilder().AddRect(rect).Build();
            Assert.AreEqual(PathShape.Rectangle, path.Shape);
            Assert.IsTrue(path.TryGetRect(out var found));
            Assert.AreEqual(rect, found);
            Assert.AreEqual(PathShape.Rectangle, path.Transform(matrix).Shape);
            Assert.IsTrue(path.Transform(matrix).TryGetRect(out found));
            Assert.AreEqual(matrix.TransformBounds(rect), found);

            // Another rotation does not.
            Assert.AreEqual(PathShape.General, path.Transform(Matrix3x2F64.CreateRotation(0.1)).Shape);
            Assert.AreEqual(PathShape.General, new PathBuilder().AddEllipse(rect).Build().Transform(Matrix3x2F64.CreateSkew(0.1, 0)).Shape);
        }

        static void CheckRoundedRect(GeometryPath path, RoundedRectF64 expected)
        {
            Assert.IsTrue(path.TryGetRoundedRect(out var actual), $"{expected}: {string.Join(", ", path.Verbs.ToArray())}; {string.Join(" / ", path.Points.ToArray())}");
            Assert.AreEqual(expected.Rect, actual.Rect);
            var tolerance = 1e-9 * 100 + Math.Abs(expected.Rect.Left) * 1e-14;
            Assert.IsTrue((expected.TopLeftRadius - actual.TopLeftRadius).Length <= tolerance, $"{expected} and {actual}");
            Assert.IsTrue((expected.TopRightRadius - actual.TopRightRadius).Length <= tolerance, $"{expected} and {actual}");
            Assert.IsTrue((expected.BottomRightRadius - actual.BottomRightRadius).Length <= tolerance, $"{expected} and {actual}");
            Assert.IsTrue((expected.BottomLeftRadius - actual.BottomLeftRadius).Length <= tolerance, $"{expected} and {actual}");
        }

        // The rounded rectangle that was found has the same outline: its points are those of the path, from another start and maybe backwards.
        static void CheckSamePoints(GeometryPath path)
        {
            Assert.IsTrue(path.TryGetRoundedRect(out var roundedRect));
            var expected = new PathBuilder().AddRoundedRect(roundedRect).Build().Points;
            foreach (var point in path.Points)
            {
                var nearest = double.PositiveInfinity;
                foreach (var other in expected)
                {
                    nearest = Math.Min(nearest, PointF64.Distance(point, other));
                }
                Assert.IsTrue(nearest <= 1e-6, $"{point} is not in {roundedRect}");
            }
        }
    }

    [TestMethod]
    public void Shapes_MadeInAnotherWay()
    {
        // The outline starts in the middle of an edge, and goes backwards.
        var path = new PathBuilder().AddPolygon(new(5, 0), new(0, 0), new(0, 8), new(10, 8), new(10, 0)).Build();
        Assert.AreEqual(PathShape.Rectangle, path.Shape);

        // The last point is the first one again.
        path = new PathBuilder().AddPolygon(new(0, 0), new(0, 8), new(10, 8), new(10, 0), new(0, 0)).Build();
        Assert.IsTrue(path.TryGetRect(out var rect));
        Assert.AreEqual(new(0, 0, 10, 8), rect);

        // A circle of two arcs, as SVG has it, and one around its center.
        path = new PathBuilder().MoveTo(new(0, 50)).ArcTo(new(50, 50), 0, ArcSize.Large, SweepDirection.Clockwise, new(100, 50)).ArcTo(new(50, 50), 0, ArcSize.Large, SweepDirection.Clockwise, new(0, 50)).Close().Build();
        Assert.IsTrue(path.TryGetEllipse(out rect));
        Assert.AreEqual(100, rect.Width, 1e-9);
        Assert.AreEqual(PathShape.Ellipse, new PathBuilder().ArcAround(new(3, 4), new(5, 6), 0, 0, -7).Close().Build().Shape);
        Assert.AreEqual(PathShape.General, new PathBuilder().ArcAround(new(3, 4), new(5, 6), 0, 0.5, 7).Close().Build().Shape);

        // Half of a circle is a rectangle with two round corners. The last bit of its bottom depends on Math.Tan and Math.Sin of the system.
        Assert.IsTrue(new PathBuilder().ArcAround(new(0, 0), 5, 0, Math.PI).Close().Build().TryGetRoundedRect(out var half));
        Assert.AreEqual(-5, half.Rect.Left, 1e-12);
        Assert.AreEqual(0, half.Rect.Top, 1e-12);
        Assert.AreEqual(5, half.Rect.Right, 1e-12);
        Assert.AreEqual(5, half.Rect.Bottom, 1e-12);
        Assert.AreEqual(default, half.TopLeftRadius);
        Assert.AreEqual(5, half.BottomLeftRadius.Width, 1e-12);

        path = new PathBuilder().MoveTo(new(1, 2)).LineTo(new(3, 4)).Build();
        Assert.IsTrue(path.TryGetLine(out var start, out var end));
        Assert.AreEqual((new PointF64(1, 2), new PointF64(3, 4)), (start, end));
        Assert.IsFalse(path.TryGetRect(out _) || path.TryGetEllipse(out _) || path.TryGetRoundedRect(out _));
    }

    [TestMethod]
    public void Shapes_ThatOnlyLookLikeOne()
    {
        AssertGeneral(new PathBuilder());
        AssertGeneral(new PathBuilder().MoveTo(new(0, 0)).LinesTo(new(10, 0), new(10, 10), new(0, 10)));
        AssertGeneral(new PathBuilder().MoveTo(new(0, 0)).LineTo(new(10, 0)).Close());
        AssertGeneral(new PathBuilder().AddPolygon(new(0, 0), new(10, 0), new(10, 10), new(0, 10.001)));
        AssertGeneral(new PathBuilder().AddPolygon(new(0, 0), new(10, 0), new(10, 10), new(5, 10), new(5, 5), new(0, 5)));

        // An edge that goes back over itself, and a rectangle around which the outline goes twice.
        AssertGeneral(new PathBuilder().AddPolygon(new(0, 0), new(12, 0), new(10, 0), new(10, 10), new(0, 10)));
        AssertGeneral(new PathBuilder().AddPolygon(new(0, 0), new(10, 0), new(10, 10), new(0, 10), new(0, 0), new(10, 0), new(10, 10), new(0, 10)));
        AssertGeneral(new PathBuilder().AddRect(new(0, 0, 1, 1)).AddRect(new(0, 0, 1, 1)));
        AssertGeneral(new PathBuilder().AddRect(new(0, 0, 0, 5)));

        // A corner that bends to the inside, and a loop as a corner.
        AssertGeneral(new PathBuilder().MoveTo(new(0, 0)).LineTo(new(8, 0)).ArcTo(new(2, 2), 0, ArcSize.Small, SweepDirection.Counterclockwise, new(10, 2)).LinesTo(new(10, 10), new(0, 10)).Close());
        AssertGeneral(new PathBuilder().MoveTo(new(0, 0)).LineTo(new(8, 0)).ArcTo(new(2, 2), 0, ArcSize.Large, SweepDirection.Clockwise, new(10, 2)).LinesTo(new(10, 10), new(0, 10)).Close());

        // A change of any point that can be seen.
        var random = new RandomNumbers(3);
        var path = new PathBuilder().AddRoundedRect(new(new(0, 0, 10, 20), 1, 2, 3, 4)).Build();
        for (var i = 0; i < path.Points.Length; i++)
        {
            var points = path.Points.ToArray();
            points[i] += new SizeF64(random.Next(0.001, 0.1), random.Next(-0.1, -0.001));
            Assert.AreEqual(PathShape.General, new GeometryPath(path.Verbs.ToArray(), points).Shape, $"Point {i}");
        }

        static void AssertGeneral(PathBuilder builder) => Assert.AreEqual(PathShape.General, builder.Build().Shape);
    }

    [TestMethod]
    public void Convex_IsOneContourThatTurnsOnce()
    {
        var random = new RandomNumbers(4);
        for (var round = 0; round < 500; round++)
        {
            // Smooth outlines, where rounding errors turn a straight line to both sides.
            var matrix = Matrix3x2F64.CreateRotation(random.Next(-4, 4)) * Matrix3x2F64.CreateScale(random.Next(0.1, 50), -3) * Matrix3x2F64.CreateTranslation(random.Next(-1e3, 1e3), 1);
            Assert.IsTrue(new PathBuilder().AddEllipse(new(-5, -4, 7, 9)).Build().Transform(matrix).IsConvex, $"Round {round}");
            Assert.IsTrue(new PathBuilder().AddRoundedRect(new(new(0, 0, 10, 20), 1, 2, 5, 0)).Build().Transform(matrix).IsConvex, $"Round {round}");
            Assert.IsTrue(new PathBuilder().AddRect(new(0, 0, 10, 20)).Build().Transform(matrix).IsConvex, $"Round {round}");
        }
        Assert.IsTrue(new PathBuilder().MoveTo(new(0, 0)).QuadraticTo(new(5, 5), new(10, 0)).Build().IsConvex);

        PointF64 Corner(int i) => new(Math.Cos(i * 0.8 * Math.PI), Math.Sin(i * 0.8 * Math.PI));
        Assert.IsFalse(new PathBuilder().AddPolygon(Corner(0), Corner(1), Corner(2), Corner(3), Corner(4)).Build().IsConvex, "A pentagram turns twice");
        Assert.IsFalse(new PathBuilder().AddPolygon(new(0, 0), new(10, 0), new(5, 2), new(5, 9)).Build().IsConvex);
        Assert.IsFalse(new PathBuilder().AddPolygon(new(0, 0), new(10, 10), new(10, 0), new(0, 10)).Build().IsConvex, "The shape of an 8");
        Assert.IsFalse(new PathBuilder().AddRect(new(0, 0, 1, 1)).AddRect(new(0, 0, 1, 1)).Build().IsConvex);
        Assert.IsFalse(new PathBuilder().MoveTo(new(0, 0)).LineTo(new(1, 1)).Build().IsConvex);
        Assert.IsFalse(new PathBuilder().AddPolygon(new(1, 1), new(1, 1), new(1, 1)).Build().IsConvex);
        Assert.IsFalse(GeometryPath.Empty.IsConvex);
    }

    [TestMethod]
    public void ContentComparer_FindsAPathThatWasMadeAgain()
    {
        static PathBuilder Make() => new PathBuilder().AddEllipse(new(0, 0, 10, 20)).MoveTo(new(1, 1)).LineTo(new(2, 2));
        GeometryPath first = Make().Build(), second = Make().Build();
        Assert.AreNotEqual(first, second);
        var paths = new Dictionary<GeometryPath, int>(GeometryPath.ContentComparer) { [first] = 1, [GeometryPath.Empty] = 2 };
        Assert.AreEqual(1, paths[second]);
        Assert.AreEqual(2, paths[new PathBuilder().Build()]);
        Assert.IsFalse(paths.ContainsKey(Make().Close().Build()));
        Assert.IsFalse(paths.ContainsKey(first.Transform(Matrix3x2F64.CreateTranslation(1e-9, 0))));
        Assert.IsFalse(GeometryPath.ContentComparer.Equals(first, null));
        Assert.IsTrue(GeometryPath.ContentComparer.Equals(null, null));
    }

    [TestMethod]
    public void Transform_MovesThePoints()
    {
        var matrix = Matrix3x2F64.CreateRotation(1) * Matrix3x2F64.CreateScale(2, 3);
        var path = new PathBuilder().MoveTo(new(1, 2)).CubicTo(new(3, 4), new(5, 6), new(7, 8)).Close().Build();
        var result = path.Transform(matrix);
        CollectionAssert.AreEqual(path.Verbs.ToArray(), result.Verbs.ToArray());
        CollectionAssert.AreEqual(path.Points.ToArray().Select(matrix.Transform).ToArray(), result.Points.ToArray());
        Assert.AreSame(path, path.Transform(Matrix3x2F64.Identity));
        Assert.AreSame(GeometryPath.Empty, GeometryPath.Empty.Transform(matrix));
        Assert.IsFalse(path.Transform(Matrix3x2F64.CreateScale(double.NaN)).IsFinite);
    }
}
