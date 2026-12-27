using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Tiles;

/// <summary>Compares the tiles of shapes with sharp edges with the pixels whose middle is inside.</summary>
[TestClass]
public sealed class SharpTileTests
{
    private static readonly Rect32 s_view = new(0, 0, 100, 90);

    private readonly PathTiler _tiler = new();
    private readonly TileList _tiles = new();

    [TestMethod]
    public void APixel_IsInsideIfItsMiddleIs()
    {
        var random = new RandomNumbers(1);
        for (var i = 0; i < 300; i++)
        {
            // Contours that cross themselves and each other. A half of them have their corners on the corners, edges and middles of pixels.
            var (path, reference) = (new PathBuilder(), new ReferenceRasterizer());
            for (var j = 1 + random.NextInt(3); j > 0; j--)
            {
                PointF64[] points = [.. Enumerable.Range(0, 3 + random.NextInt(6)).Select(_ => new PointF64(random.Next(-30, 130), random.Next(-30, 120)))];
                points = i % 2 == 0 ? points : Array.ConvertAll(points, RoundToHalves);
                path.AddPolygon(points);
                reference.AddContour(points);
            }
            var fillRule = (FillRule)(i / 2 % 2);
            var actual = Fill(path.Build(), fillRule);
            for (var y = s_view.Top; y < s_view.Bottom; y++)
            {
                for (var x = s_view.Left; x < s_view.Right; x++)
                {
                    Assert.AreEqual(IsInside(reference, fillRule, x, y) ? 1 : 0, actual[x, y], $"{i}, pixel {x}, {y}");
                }
            }
        }
    }

    [TestMethod]
    public void AShallowEdge_CrossesTheMiddleOfTheRow()
    {
        // The edge goes through the middle of pixel (41, 47). A small move up would move the crossing 80 times as far to the left.
        var path = new PathBuilder().AddPolygon(new(1.5, 47), new(81.5, 48), new(81.5, 68), new(1.5, 68)).Build();
        var pixels = Fill(path, FillRule.NonZero);
        Assert.AreEqual(1, pixels[41, 47]);
        Assert.AreEqual(0, pixels[42, 47]);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CommonEdges_ShareNoPixel(bool hasCurves)
    {
        // Triangles around a point that go around in any direction. Together they are the polygon of all corners, and a pixel is in one of them.
        var random = new RandomNumbers(2);
        for (var i = 0; i < 300; i++)
        {
            var (center, count) = (new PointF64(random.Next(30, 70), random.Next(30, 60)), 5 + random.NextInt(9));
            center = i % 2 == 0 ? center : RoundToHalves(center);
            var corners = Enumerable.Range(0, count).Select(j => center + GetVector((j + random.Next(-0.2, 0.2)) / count, random.Next(10, 60))).ToArray();
            corners = i % 2 == 0 ? corners : Array.ConvertAll(corners, RoundToHalves);
            var sides = corners.Select(corner => PointF64.Lerp(center, corner, 0.5) + new SizeF64(random.Next(-2, 2), random.Next(-2, 2))).ToArray();
            var counts = new int[s_view.Width * s_view.Height];
            for (var j = 0; j < count; j++)
            {
                var (first, second) = (j, (j + 1) % count);
                (first, second) = random.NextInt(2) == 0 ? (first, second) : (second, first);
                var path = new PathBuilder().MoveTo(center);
                _ = hasCurves ? path.QuadraticTo(sides[first], corners[first]).LineTo(corners[second]).QuadraticTo(sides[second], center) : path.LineTo(corners[first]).LineTo(corners[second]);
                Count(Fill(path.Close().Build(), FillRule.NonZero), 1);
            }
            Count(Fill(new PathBuilder().AddPolygon(corners).Build(), FillRule.NonZero), -1);
            Assert.AreEqual(-1, counts.AsSpan().IndexOfAnyExcept(0), $"{i}, {center}");

            void Count(CoverageMap map, int step)
            {
                for (var j = 0; j < counts.Length; j++)
                {
                    counts[j] += map[j % s_view.Width, j / s_view.Width] > 0 ? step : 0;
                }
            }
        }
    }

    [TestMethod]
    public void AStroke_CoversTheMiddlesInIt()
    {
        var random = new RandomNumbers(3);
        for (var i = 0; i < 60; i++)
        {
            var path = new PathBuilder().MoveTo(Next()).LineTo(Next()).CubicTo(Next(), Next(), Next());
            path = i % 3 == 0 ? path.Close() : path;
            var stroke = new Stroke(random.Next(1.5, 9)) { Cap = (LineCap)random.NextInt(3), Join = (LineJoin)random.NextInt(3), Dashes = i % 4 == 0 ? [9, 7] : [] };
            var matrix = Matrix3x2F64.CreateRotation(random.Next(0, 6), new(50, 45));
            matrix = i % 2 == 0 ? matrix : Matrix3x2F64.CreateScale(1.7, 0.8, new(50, 45)) * matrix;
            var (actual, reference) = (Draw(path.Build(), FillRule.NonZero, stroke, matrix, s_view), new StrokeReference(path.Build(), stroke, matrix, 0.01));
            var count = 0;
            for (var y = s_view.Top; y < s_view.Bottom; y++)
            {
                for (var x = s_view.Left; x < s_view.Right; x++)
                {
                    Assert.IsTrue(actual[x, y] is 0 or 1);
                    Assert.IsTrue(reference.Allows(new(x + 0.5, y + 0.5), (int)actual[x, y], 0.03), $"{i}, pixel {x}, {y}: {actual[x, y]}");
                    count += (int)actual[x, y];
                }
            }
            Assert.IsGreaterThan(20, count);
        }

        PointF64 Next() => new(random.Next(5, 95), random.Next(5, 85));
    }

    [TestMethod]
    public void AThinLine_HasNoGap()
    {
        // In each column or row that it goes through, a line has one pixel or two, also if the matrix makes the pen much thinner in one direction.
        var random = new RandomNumbers(4);
        for (var i = 0; i < 2000; i++)
        {
            var (center, along) = (new PointF64(random.Next(40, 60), random.Next(40, 50)), GetVector(random.Next(0, 1), 35));
            var matrix = Matrix3x2F64.CreateScale(Math.Pow(10, random.Next(-1, 1))) * Matrix3x2F64.CreateRotation(random.Next(0, 6));
            matrix = i % 2 == 0 ? matrix : Matrix3x2F64.CreateScale(1, Math.Pow(10, random.Next(-3, 0))) * matrix;
            Assert.IsTrue(matrix.TryInvert(out var inverse));
            var path = new PathBuilder().MoveTo(inverse.Transform(center - along)).LineTo(inverse.Transform(center + along)).Build();
            var actual = Draw(path, FillRule.NonZero, new Stroke(Math.Pow(10, random.Next(-3, 0)) / 10), matrix, s_view);
            var hasColumns = Math.Abs(along.Width) > Math.Abs(along.Height);
            var (middle, reach) = hasColumns ? (center.X, Math.Abs(along.Width)) : (center.Y, Math.Abs(along.Height));
            for (var place = (int)Math.Ceiling(middle - reach + 2); place < middle + reach - 2; place++)
            {
                var pixels = Enumerable.Range(0, hasColumns ? s_view.Height : s_view.Width).Where(j => (hasColumns ? actual[place, j] : actual[j, place]) > 0).ToArray();
                Assert.IsTrue(pixels.Length is 1 or 2, $"{i}, {place}: {pixels.Length} pixels");
                Assert.AreEqual(pixels.Length - 1, pixels[^1] - pixels[0]);
            }
        }
    }

    [TestMethod]
    public void APen_IsAtLeastAPixelWide()
    {
        var random = new RandomNumbers(5);
        for (var i = 0; i < 5000; i++)
        {
            var matrix = new Matrix3x2F64(random.Next(-2, 2), random.Next(-2, 2), random.Next(-2, 2), random.Next(-2, 2), random.Next(-99, 99), random.Next(-99, 99));
            var (stroke, moved) = (new Stroke(Math.Pow(10, random.Next(-3, 1))) { Cap = LineCap.Round }, matrix);
            var pen = SharpEdges.WidenPen(stroke, ref moved, out var toPen);
            var (before, after) = (GetPen(matrix, stroke.Width), GetPen(moved, pen.Width));
            Assert.AreEqual(Math.Max(before.Short, 1), after.Short, 1e-6 * Math.Max(before.Short, 1));
            Assert.AreEqual(Math.Max(before.Long, 1), after.Long, 1e-6 * Math.Max(before.Long, 1));
            Assert.AreEqual(before.Short >= 1, pen == stroke && toPen.IsIdentity && moved == matrix);
            Assert.AreEqual(LineCap.Round, pen.Cap);

            // The path stays where it is.
            PointF64 point = new(random.Next(-9, 9), random.Next(-9, 9));
            var (expected, actual) = (matrix.Transform(point), moved.Transform(toPen.Transform(point)));
            Assert.IsLessThan(1e-6, (expected - actual).Length, $"{i}: {expected} and not {actual}");
        }

        // The pen is an ellipse: these are its two widths.
        static (double Long, double Short) GetPen(Matrix3x2F64 matrix, double width)
        {
            var widths = Enumerable.Range(0, 3600).Select(i => matrix.Transform(GetVector(i / 7200.0, width)).Length).ToArray();
            var longest = widths.Max();
            return (longest, Math.Abs(matrix.Determinant) * width * width / longest);
        }
    }

    [TestMethod]
    public void AView_ChangesNoPixel()
    {
        var random = new RandomNumbers(6);
        for (var i = 0; i < 200; i++)
        {
            var path = new PathBuilder().MoveTo(Next()).CubicTo(Next(), Next(), Next()).LineTo(Next()).QuadraticTo(Next(), Next()).Close().Build();
            Stroke? stroke = i % 2 == 0 ? null : new Stroke(random.Next(0.1, 8));
            var all = Draw(path, FillRule.EvenOdd, stroke, Matrix3x2F64.Identity, s_view);
            var view = Rect32.FromSize(random.NextInt(80), random.NextInt(70), 1 + random.NextInt(20), 1 + random.NextInt(20));
            var part = Draw(path, FillRule.EvenOdd, stroke, Matrix3x2F64.Identity, view);
            for (var y = view.Top; y < view.Bottom; y++)
            {
                for (var x = view.Left; x < view.Right; x++)
                {
                    Assert.AreEqual(all[x, y], part[x, y], $"{i}, pixel {x}, {y}");
                }
            }
        }

        PointF64 Next() => new(random.Next(-50, 150), random.Next(-50, 140));
    }

    [TestMethod]
    public void ALineLongerThanADouble_CrossesAtItsMiddle()
    {
        var path = new PathBuilder().AddPolygon(new(0, -1e308), new(100, 1e308), new(100, -1e308)).Build();
        var pixels = Fill(path, FillRule.NonZero);
        Assert.AreEqual(0, pixels[49, 5]);
        Assert.AreEqual(1, pixels[50, 5]);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WideningAPen_KeepsATinyScale(bool vertical)
    {
        var path = new PathBuilder().MoveTo(default).LineTo(vertical ? new(100, 1e22) : new(1e22, 100)).Build();
        var matrix = vertical ? Matrix3x2F64.CreateScale(1, 1e-20) : Matrix3x2F64.CreateScale(1e-20, 1);
        var pixels = Draw(path, FillRule.NonZero, new Stroke(1), matrix, s_view);
        Assert.AreEqual(1, pixels[50, 50]);
        Assert.AreEqual(0, pixels[50, 1]);
    }

    [TestMethod]
    public void AnyNumbers_EndInTheView()
    {
        var random = new RandomNumbers(7);
        for (var i = 0; i < 3000; i++)
        {
            var path = new PathBuilder().MoveTo(Next()).LineTo(Next()).QuadraticTo(Next(), Next()).CubicTo(Next(), Next(), Next()).Close().Build();
            var matrix = i % 3 == 0 ? new Matrix3x2F64(random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny()) : Matrix3x2F64.Identity;
            _tiles.Clear();
            if (_tiler.TryAddSharp(path.Verbs, path.Points, (FillRule)(i % 2), i % 4 < 2 ? null : new Stroke(random.NextAny()), matrix, s_view, _tiles, out var origin))
            {
                Assert.IsTrue(_tiles.Tiles.AsSpan().ToArray().All(static tile => tile is { Column: >= 0 and < 7, Row: >= 0 and < 6 }));
                Assert.IsTrue(_tiles.Spans.AsSpan().ToArray().All(static span => span is { Column: >= 0, Row: >= 0 and < 6 } && span.Column + span.Width <= 7));
            }
        }

        PointF64 Next() => new(random.NextAny(), random.NextAny());
    }

    [TestMethod]
    public void TooManyRows_AreRefused()
    {
        var builder = new PathBuilder().MoveTo(new(0, 0));
        for (var i = 0; i < SharpTileBuilder.MaxCrossings / s_view.Height + 1; i++)
        {
            builder.LineTo(new(i % 90, i % 2 == 0 ? 90 : 0));
        }
        var path = builder.Build();
        Assert.IsFalse(_tiler.TryAddSharp(path.Verbs, path.Points, FillRule.NonZero, null, Matrix3x2F64.Identity, s_view, _tiles, out _));
        Assert.AreEqual((0, 0), (_tiles.Tiles.Count, _tiles.Spans.Count));

        // The next one is drawn again.
        Assert.AreEqual(100, Fill(new PathBuilder().AddRect(new(10, 10, 20, 20)).Build(), FillRule.NonZero).Area);
    }

    private CoverageMap Fill(GeometryPath path, FillRule fillRule) => Draw(path, fillRule, null, Matrix3x2F64.Identity, s_view);

    private CoverageMap Draw(GeometryPath path, FillRule fillRule, Stroke? stroke, Matrix3x2F64 matrix, Rect32 view)
    {
        _tiles.Clear();
        Assert.IsTrue(_tiler.TryAddSharp(path.Verbs, path.Points, fillRule, stroke, matrix, view, _tiles, out var origin));
        return TileShader.Draw(_tiles, fillRule, origin, view);
    }

    // A middle on an edge belongs to the shape at its left or above it. So look a little to the left of it, and even less above it.
    private static bool IsInside(ReferenceRasterizer reference, FillRule fillRule, int x, int y)
    {
        var winding = reference.GetWinding(new(x + 0.5 - 1e-9, y + 0.5 - 1e-12));
        return fillRule == FillRule.EvenOdd ? winding % 2 != 0 : winding != 0;
    }

    private static PointF64 RoundToHalves(PointF64 point) => new(Math.Round(point.X * 2) / 2, Math.Round(point.Y * 2) / 2);

    private static SizeF64 GetVector(double turns, double length) => new(Math.Cos(turns * Math.Tau) * length, Math.Sin(turns * Math.Tau) * length);
}
