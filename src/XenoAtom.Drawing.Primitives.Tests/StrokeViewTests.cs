using System.Globalization;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests;

/// <summary>Strokes with a view are compared with the same strokes without one.</summary>
[TestClass]
public sealed class StrokeViewTests
{
    private const double Tolerance = PathFlattener.DefaultTolerance;

    [TestMethod]
    public void RandomPaths_AreTheSameInTheView()
    {
        var random = new RandomNumbers(31);
        for (var round = 0; round < 500; round++)
        {
            var size = Math.ScaleB(1, random.NextInt(11));
            PointF64 Next() => round % 3 == 0 ? new(random.NextSmall() * size / 8, random.NextSmall() * size / 8) : new(random.Next(0, size), random.Next(0, size));
            var stroke = NextStroke(random, size);
            var matrix = round % 5 == 0 ? new(random.Next(-3, 3), random.Next(-3, 3), random.Next(-3, 3), random.Next(-3, 3), random.Next(-100, 100), 5) : Matrix3x2F64.Identity;
            CheckViews(NextPath(random, Next), stroke, matrix, Math.ScaleB(Tolerance, -random.NextInt(12)), random, 4, $"Round {round} of size {size}");
        }
    }

    [TestMethod]
    public void Dashes_AreTheSameInTheView()
    {
        var random = new RandomNumbers(32);
        for (var round = 0; round < 400; round++)
        {
            var size = Math.ScaleB(1, random.NextInt(11));
            PointF64 Next() => round % 3 == 0 ? new(random.NextSmall() * size / 8, random.NextSmall() * size / 8) : new(random.Next(0, size), random.Next(0, size));
            var fine = Math.ScaleB(1, -random.NextInt(6));
            var dashes = new double[random.NextInt(4) + 1];
            foreach (ref var dash in dashes.AsSpan())
            {
                dash = random.NextInt(5) == 0 ? 0 : size * fine * random.Next(0.02, 0.5);
            }
            var stroke = NextStroke(random, size * fine) with { Dashes = dashes, DashOffset = random.NextInt(3) == 0 ? 0 : random.Next(-size, size) };
            var matrix = round % 5 == 0 ? Matrix3x2F64.CreateSkew(random.Next(-2, 2), random.Next(-2, 2)) : Matrix3x2F64.Identity;
            CheckViews(NextPath(random, Next), stroke, matrix, Tolerance, random, 4, $"Round {round} of size {size}");
        }
    }

    [TestMethod]
    public void Shapes_AreTheSameInTheView()
    {
        var random = new RandomNumbers(33);
        for (var round = 0; round < 200; round++)
        {
            var size = Math.ScaleB(1, random.NextInt(11));
            var rect = RectF64.FromPoints(new(random.Next(0, size), random.Next(0, size)), new PointF64(random.Next(0, size), random.Next(0, size)));
            var builder = new PathBuilder();
            var path = (random.NextInt(3) switch
            {
                0 => builder.AddRect(rect),
                1 => builder.AddEllipse(rect),
                _ => builder.AddRoundedRect(new RoundedRectF64(rect, random.Next(0, size / 2))),
            }).Build();
            CheckViews(path, NextStroke(random, size), Matrix3x2F64.Identity, Tolerance, random, 4, $"Round {round} of size {size}");
        }
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void EdgesInTheView_HaveTheSameEnds(bool hasCurves, bool hasDashes)
    {
        // A renderer rounds the ends of an edge before it cuts it into tiles. Only the same ends give the same pixels in every view.
        var random = new RandomNumbers(36);
        var (count, joins, caps) = (0, new HashSet<LineJoin>(), new HashSet<LineCap>());
        for (var round = 0; round < 2000; round++)
        {
            var size = Math.ScaleB(1, 3 + random.NextInt(8));
            var path = NextOpenPath(random, size, hasCurves);
            var stroke = new Stroke(size * Math.ScaleB(0.1, -random.NextInt(8)))
            {
                Join = (LineJoin)random.NextInt(3),
                Cap = (LineCap)random.NextInt(3),
                MiterLimit = random.NextInt(3) == 0 ? random.Next(0, 20) : 4,
            };
            if (hasDashes)
            {
                stroke = stroke with { Dashes = [size * random.Next(0.02, 1.5), size * random.Next(0.02, 0.4), random.NextInt(3) * size * 0.1, size * 0.1], DashOffset = random.Next(-size, size) };
            }
            var matrix = random.NextInt(4) == 0 ? new(random.Next(-3, 3), random.Next(-3, 3), random.Next(-3, 3), random.Next(-3, 3), random.Next(-100, 100), 5) : Matrix3x2F64.Identity;
            var all = new LineRecorder();
            PathStroker.Stroke(path, stroke, matrix, Tolerance, ref all);
            var edges = GetEdges(all);
            if (edges.Length == 0)
            {
                continue;
            }
            var bounds = RectF64.FromPoints(edges.Select(edge => edge.From).ToArray());
            for (var i = 0; i < 3; i++)
            {
                var (from, to) = edges[random.NextInt(edges.Length)];
                var half = bounds.Size * Math.ScaleB(random.Next(0.2, 0.5), -random.NextInt(6));
                var center = PointF64.Lerp(from, to, random.Next(0, 1));
                var view = new RectF64(center - half, center + half);
                var part = new LineRecorder();
                PathStroker.Stroke(path, stroke, matrix, Tolerance, view, ref part);
                var (expected, actual) = (GetSeen(edges, view), GetSeen(GetEdges(part), view));
                var description = string.Create(CultureInfo.InvariantCulture, $"Round {round}: {path.ToSvgString()} {stroke.Width:R} {stroke.Join} {stroke.Cap}, view {view.Left:R} {view.Top:R} {view.Right:R} {view.Bottom:R}");
                Assert.AreEqual(expected.Count, actual.Count, description);
                foreach (var edge in expected)
                {
                    // The place of a dash is a sum along the path, and a view adds up other parts of it. So its last bits can differ.
                    Assert.IsTrue(actual.Remove(edge) || (hasDashes && actual.RemoveAll(other => IsNear(other, edge)) == 1), $"{description}: {edge.From} to {edge.To}");
                }
                count += expected.Count;
            }
            joins.Add(stroke.Join);
            caps.Add(stroke.Cap);
        }
        Assert.IsGreaterThan(10_000, count);
        Assert.AreEqual((3, 3), (joins.Count, caps.Count));

        static bool IsNear((PointF64 From, PointF64 To) edge, (PointF64 From, PointF64 To) other)
            => PointF64.Distance(edge.From, other.From) < 1e-9 && PointF64.Distance(edge.To, other.To) < 1e-9;

        static List<(PointF64 From, PointF64 To)> GetSeen((PointF64 From, PointF64 To)[] edges, RectF64 view)
            => [.. edges.Where(edge => edge.From != edge.To && GetEdgesIn([edge], view) is [var seen] && seen.From != seen.To)];
    }

    [TestMethod]
    public void ALineThatGrazesTheView_SkipsDashesEvenWithALargeTolerance()
    {
        // Only a few dashes reach the corner of the enlarged view. The tolerance alone spans a hundred million.
        var path = GeometryPath.Parse("M0 0L4000000000 4000000000");
        var stroke = new Stroke(2) { Dashes = [1, 1], Join = LineJoin.Bevel };
        var point = new PointF64(1.8e9, 2.2e9);
        var sink = new LineRecorder();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        PathStroker.Stroke(path, stroke, Matrix3x2F64.Identity, 2e8, new RectF64(point, point), ref sink);
        Assert.IsLessThan(0.5, watch.Elapsed.TotalSeconds);
    }

    [TestMethod]
    public void WideDashesWithoutCaps_DoNotPayForRoundCaps()
    {
        var path = GeometryPath.Parse("M0 0H10000");
        var stroke = new Stroke(100000) { Dashes = [1, 1] };
        Assert.AreEqual(5000, GetOutline(path, stroke, null).Contours.Count);
        Assert.IsFalse(path.StrokeContains(new(1.5, 0), stroke));
    }

    [TestMethod]
    [DataRow("M0 0L100 0 200 .5 200 100")]
    [DataRow("M0 0L100 0 200 .5Q200 50 210 100")]
    public void AHiddenMiter_DoesNotMoveTheEdgeBeforeIt(string text)
    {
        var path = GeometryPath.Parse(text);
        var view = new RectF64(140, -2, 160, 2);
        var stroke = new Stroke(2);
        var expected = GetEdgesIn(GetEdges(GetOutline(path, stroke, null)), view);
        var actual = GetEdgesIn(GetEdges(GetOutline(path, stroke, view)), view);
        Assert.AreEqual(2, expected.Length);
        AssertNear(expected, actual, 1e-12, "Edge before the miter");
    }

    [TestMethod]
    public void ASmallNegativeOffset_CanStartInALongGap()
    {
        var path = GeometryPath.Parse("M0 0H10");
        var stroke = new Stroke(1) { Dashes = [2, double.MaxValue], DashOffset = -1 };
        Assert.IsTrue(path.StrokeContains(new(2, 0), stroke));
        Assert.IsFalse(path.StrokeContains(new(0.5, 0), stroke));
        Assert.IsFalse(path.StrokeContains(new(4, 0), stroke));
    }

    [TestMethod]
    public void TheEdgesBehindAHiddenPart_AreExactlyTheSame()
    {
        // Lines that nearly go on in the same direction use the rib of the one before, also if that one is hidden.
        var lines = new PathBuilder().MoveTo(new(0, 0));
        for (var i = 1; i <= 50; i++)
        {
            lines.LineTo(new(i * 100, 0.02 * (i % 3)));
        }
        Check(lines.Build(), new(2) { Join = LineJoin.Bevel }, new(2010, -50, 2990, 50));

        // The curve turns around in its middle, and the view starts so near to it that the first edges behind it are seen. In the last size, a
        // rib is exactly there.
        foreach (var size in new[] { 1000, 2000, 2070 })
        {
            var cusp = new PathBuilder().MoveTo(new(0, 0)).CubicTo(new(size, size), new(0, size), new(size, 0)).Build();
            Check(cusp, new(2) { Join = LineJoin.Round }, new(size * 0.5 + 1.25, 0, size, size));
        }

        static void Check(GeometryPath path, in Stroke stroke, RectF64 view)
        {
            var expected = GetEdges(GetOutline(path, stroke, null)).Where(edge => GetEdgesIn([edge], view).Length > 0).ToHashSet();
            var actual = GetEdges(GetOutline(path, stroke, view)).Where(edge => GetEdgesIn([edge], view).Length > 0).ToHashSet();
            Assert.IsTrue(expected.Count > 4);
            Assert.IsTrue(expected.SetEquals(actual), $"{expected.Except(actual).Count()} edges of {expected.Count} are missing, {actual.Except(expected).Count()} are new");
        }
    }

    [TestMethod]
    public void DashesFarOutside_LeaveTheOthersInTheirPlaces()
    {
        // The line has 333 million dashes. One starts at -1,000,000,000, so all of them start 2 behind a multiple of 6.
        var line = new PathBuilder().MoveTo(new(-1e9, 0)).LineTo(new(1e9, 0)).Build();
        var stroke = new Stroke(2) { Dashes = [4, 2], Join = LineJoin.Bevel };
        Assert.AreEqual(1, GetOutline(line, stroke, null).Contours.Count, "Without a view, it is solid");
        var dashes = GetOutline(line, stroke, new(0, -10, 100, 10)).Contours.Select(contour => RectF64.FromPoints(contour.Points)).ToArray();
        Assert.IsTrue(dashes.Length is >= 17 and <= 20, $"{dashes.Length}");
        for (var i = 0; i < dashes.Length; i++)
        {
            var start = dashes[0].Left + i * 6;
            Assert.AreEqual(2, start - 6 * Math.Floor(start / 6), 1e-6);
            Assert.IsTrue(PointF64.Distance(new(start, -1), dashes[i].TopLeft) < 1e-6 && PointF64.Distance(new(start + 4, 1), dashes[i].BottomRight) < 1e-6, $"{dashes[i]}");
        }
        Assert.IsTrue(dashes[0].Left <= 2 && dashes[^1].Right >= 96);
    }

    [TestMethod]
    public void DashesFarOutsideOfACurve_LeaveTheOthersInTheirPlaces()
    {
        // The middle of each dash and of each gap, measured in another way.
        const double radius = 1e6;
        var circle = new PathBuilder().AddEllipse(new(-radius, -radius, radius, radius)).Build();
        var stroke = new Stroke(2) { Dashes = [4, 2] };
        var measure = new PathMeasure(circle);
        foreach (var part in new[] { 0, 0.1, 0.25, 0.49, 0.77, 0.99999 })
        {
            var pattern = Math.Floor(measure.Length * part / 6);
            Assert.IsTrue(measure.TryGetPoint(pattern * 6, out var center, out _));
            var view = new RectF64(center.X - 50, center.Y - 50, center.X + 50, center.Y + 50);
            var outline = GetOutline(circle, stroke, view);
            Assert.IsTrue(outline.Contours.Count is > 10 and < 40, $"{outline.Contours.Count} dashes at {part}");
            var lines = outline.ToRasterizer();
            for (var i = 0; i < 8; i++)
            {
                measure.TryGetPoint((pattern + i) * 6 + 2, out var dash, out _);
                measure.TryGetPoint((pattern + i) * 6 + 5, out var gap, out _);
                if (view.Contains(dash) && view.Contains(gap))
                {
                    Assert.AreEqual(1, lines.GetWinding(dash), $"Dash {i} at {part}");
                    Assert.AreEqual(0, lines.GetWinding(gap), $"Gap {i} at {part}");
                }
            }
        }
    }

    [TestMethod]
    public void AView_LeavesOutWhatIsOutside()
    {
        var random = new RandomNumbers(35);
        var stroke = new Stroke(2) { Join = LineJoin.Round, Cap = LineCap.Round };
        var dashed = stroke with { Dashes = [4, 2] };
        var view = new RectF64(1000, 0, 2000, 1000);

        // 1% of a chart.
        var chart = new PathBuilder().MoveTo(new(0, 500));
        for (var i = 1; i <= 100_000; i++)
        {
            chart.LineTo(new(i, random.Next(400, 600)));
        }
        Assert.IsTrue(CountLines(chart.Build(), stroke, view) is > 2000 and < 12_000);

        // A part of a circle that is much larger than the view.
        var circle = new PathBuilder().AddEllipse(new(1500, -1e6, 1500 + 2e6, 1e6)).Build();
        Assert.IsTrue(CountLines(circle, stroke, view) is > 3 and < 40);
        Assert.IsTrue(CountLines(circle, dashed, view) is > 1000 and < 6000);

        // All of it is outside, also dots.
        foreach (var path in new[] { chart.Build(), circle, new PathBuilder().MoveTo(new(5, 5)).Close().MoveTo(new(5, 5)).LineTo(new(5, 5)).Build() })
        {
            foreach (var other in new[] { stroke, dashed, stroke with { Cap = LineCap.Square, Join = LineJoin.Miter } })
            {
                Assert.AreEqual(0, CountLines(path, other, new(0, 2e6, 1000, 2e6 + 10)));
            }
        }

        // A line around the view without anything in it.
        var rect = new PathBuilder().AddRect(view.Inflate(1000)).Build();
        Assert.AreEqual(0, CountLines(rect, stroke, view));
    }

    [TestMethod]
    public void HostileDashes_CostLittleInAView()
    {
        // A fuzzer found this. It has 39 million lines without a view.
        var path = new PathBuilder().MoveTo(new(1, -1.1771116321841833E+33))
            .CubicTo(new(-6.1269734203397797E+27, 1.0614788724301479E+33), new(3.263441037290968E+32, 9.5256120603517691E+21), new(-8.8445296487851791E+30, -1.3255944984932865E+31)).Close().Build();
        var stroke = new Stroke(1.4757395258967641E+20) { Join = LineJoin.Bevel, Dashes = [4.3456792544445865E+29, 3.6629425339775834E+21] };
        var matrix = new Matrix3x2F64(2.6596649379812427E+27, 4.7005090609051376E+31, 1073741823.5, -3.1797901911430422E+31, -7.2155775076679536E+22, 4.9406564584124654E-324);
        const double tolerance = 1.8889465931478581E+22;
        foreach (var point in path.Points)
        {
            var center = matrix.Transform(point);
            var half = new SizeF64(tolerance * 5000, tolerance * 5000);
            var sink = new LineRecorder();
            PathStroker.Stroke(path, stroke, matrix, tolerance, new RectF64(center - half, center + half), ref sink);
            Assert.IsTrue(sink.LineCount < 100, $"{sink.LineCount}");
        }
    }

    [TestMethod]
    public void AnyView_IsPossible()
    {
        var path = new PathBuilder().AddEllipse(new(0, 0, 100, 60)).MoveTo(new(0, 0)).CubicTo(new(90, 0), new(-10, 70), new(200, 200)).LineTo(new(5, 5)).Build();
        double[] values = [double.NaN, double.NegativeInfinity, double.PositiveInfinity, -1e300, 1e300, -50, 0, 50, 150];
        foreach (var stroke in new[] { new Stroke(4), new Stroke(4) { Dashes = [5, 3], Cap = LineCap.Round } })
        {
            var all = GetOutline(path, stroke, null);
            foreach (var matrix in new[] { Matrix3x2F64.Identity, new(1, 2, 0.5, 1 + 1e-9, 3, 4), new(1, 2, 0.5, 1, 3, 4) })
            {
                foreach (var left in values)
                {
                    foreach (var right in values)
                    {
                        // The recorder complains about what is not finite.
                        PathStroker.Stroke(path, stroke, matrix, Tolerance, new RectF64(left, -10, right, 100), ref Unsafe(new LineRecorder()));
                        PathStroker.Stroke(path, stroke, matrix, Tolerance, new RectF64(-10, left, 100, right), ref Unsafe(new LineRecorder()));
                    }
                }
            }

            // Nothing is hidden by a view without a size that anybody knows, and by one that has everything.
            foreach (var view in new RectF64[] { new(double.NaN, double.NaN, double.NaN, double.NaN), new(-1e300, double.NegativeInfinity, double.PositiveInfinity, 1e300), new(-2.5, -2.5, 203, 203) })
            {
                Assert.AreEqual(GetEdges(all).Length, GetEdges(GetOutline(path, stroke, view)).Length, $"{view}");
            }
        }

        static ref LineRecorder Unsafe(LineRecorder recorder) => ref new[] { recorder }[0];
    }

    [TestMethod]
    public void BuilderAndPath_GiveTheSame()
    {
        var builder = new PathBuilder().AddEllipse(new(0, 0, 100, 60)).MoveTo(new(0, 0)).CubicTo(new(90, 0), new(-10, 70), new(200, 200));
        LineRecorder fromPath = new(), fromBuilder = new();
        PathStroker.Stroke(builder.Build(), new Stroke(3), Matrix3x2F64.Identity, Tolerance, new RectF64(50, 0, 80, 80), ref fromPath);
        PathStroker.Stroke(builder, new Stroke(3), Matrix3x2F64.Identity, Tolerance, new RectF64(50, 0, 80, 80), ref fromBuilder);
        CollectionAssert.AreEqual(GetEdges(fromPath), GetEdges(fromBuilder));
        Assert.IsTrue(fromPath.LineCount > 0);

        Assert.ThrowsExactly<ArgumentNullException>(() => PathStroker.Stroke((GeometryPath)null!, new Stroke(1), Matrix3x2F64.Identity, 1, default, ref fromPath));
        Assert.ThrowsExactly<ArgumentNullException>(() => PathStroker.Stroke((PathBuilder)null!, new Stroke(1), Matrix3x2F64.Identity, 1, default, ref fromPath));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PathStroker.Stroke(builder, new Stroke(1), Matrix3x2F64.Identity, 0, default, ref fromPath));
    }

    private static Stroke NextStroke(RandomNumbers random, double size) => new(size * Math.ScaleB(1, 1 - random.NextInt(9)) * random.Next(0.5, 1))
    {
        Join = (LineJoin)random.NextInt(3),
        Cap = (LineCap)random.NextInt(3),
        MiterLimit = random.NextInt(3) == 0 ? random.Next(0, 20) : 4,
    };

    private static GeometryPath NextPath(RandomNumbers random, Func<PointF64> next)
    {
        var builder = new PathBuilder();
        for (var contour = random.NextInt(2); contour >= 0; contour--)
        {
            builder.MoveTo(next());
            for (var i = random.NextInt(5); i >= 0; i--)
            {
                switch (random.NextInt(3))
                {
                    case 0:
                        builder.LineTo(next());
                        break;
                    case 1:
                        builder.QuadraticTo(next(), next());
                        break;
                    default:
                        builder.CubicTo(next(), next(), next());
                        break;
                }
            }
            if (random.NextInt(2) == 0)
            {
                builder.Close();
            }
        }
        return builder.Build();
    }

    // Lines that turn at any angle or nearly go on, and curves whose bends are wider than the stroke. A closed path can have a single curve.
    private static GeometryPath NextOpenPath(RandomNumbers random, double size, bool hasCurves)
    {
        PointF64 Next() => new(random.Next(0, size), random.Next(0, size));
        var builder = new PathBuilder();
        var last = Next();
        builder.MoveTo(last);
        var isNearlyStraight = random.NextInt(3) == 0;
        var direction = random.Next(0, 6);
        for (var i = random.NextInt(9); i >= 0; i--)
        {
            var end = Next();
            if (isNearlyStraight)
            {
                direction += random.Next(-1, 1) * Math.ScaleB(0.1, -random.NextInt(12));
                end = last + new SizeF64(Math.Cos(direction), Math.Sin(direction)) * random.Next(0, size / 3);
            }
            if (hasCurves && random.NextInt(3) != 0)
            {
                var way = end - last;
                var across = new SizeF64(-way.Height, way.Width) * random.Next(-0.3, 0.3);
                builder.CubicTo(last + way * 0.3 + across, last + way * 0.7 + across, end);
            }
            else
            {
                builder.LineTo(end);
            }
            last = end;
        }
        if (random.NextInt(2) == 0)
        {
            builder.Close();
        }
        return builder.Build();
    }

    // Views of all sizes around points of the outline.
    private static void CheckViews(GeometryPath path, in Stroke stroke, in Matrix3x2F64 matrix, double tolerance, RandomNumbers random, int count, string name)
    {
        var all = new LineRecorder();
        PathStroker.Stroke(path, stroke, matrix, tolerance, ref all);
        var edges = GetEdges(all);
        if (edges.Length == 0)
        {
            return;
        }
        var size = RectF64.FromPoints(edges.Select(edge => edge.From).ToArray()).Size;
        for (var i = 0; i < count; i++)
        {
            var (from, to) = edges[random.NextInt(edges.Length)];
            var half = size * Math.ScaleB(random.Next(0.2, 0.5), -random.NextInt(10));
            var center = PointF64.Lerp(from, to, random.Next(0, 1)) + new SizeF64(half.Width * random.Next(-1, 1), half.Height * random.Next(-1, 1));
            CheckView(path, stroke, matrix, tolerance, new RectF64(center - half, center + half), random, name);
        }
    }

    // In the view, the edges are on the same lines, and all windings are the same.
    private static void CheckView(GeometryPath path, in Stroke stroke, in Matrix3x2F64 matrix, double tolerance, RectF64 view, RandomNumbers random, string name)
    {
        LineRecorder all = new(), part = new();
        PathStroker.Stroke(path, stroke, matrix, tolerance, ref all);
        PathStroker.Stroke(path, stroke, matrix, tolerance, view, ref part);
        var description = string.Create(CultureInfo.InvariantCulture, $"{name}, view {view.Left:R} {view.Top:R} {view.Right:R} {view.Bottom:R}, tolerance {tolerance}");
        (PointF64 From, PointF64 To)[] expected = GetEdges(all), actual = GetEdges(part);

        // The place of a dash is a sum along the path, and the view decides where it begins. All other edges are exactly the same.
        var size = expected.Max(edge => Math.Max(Math.Abs(edge.From.X), Math.Abs(edge.From.Y)));
        var error = stroke.Dashes.IsEmpty ? 0 : size * 1e-12;
        expected = GetEdgesIn(expected, view);
        actual = GetEdgesIn(actual, view);
        AssertNear(expected, actual, error, $"{description}: an edge is missing");
        AssertNear(actual, expected, error, $"{description}: an edge is new");

        ReferenceRasterizer allLines = all.ToRasterizer(), partLines = part.ToRasterizer();
        for (var i = 0; i < 20; i++)
        {
            var point = new PointF64(random.Next(view.Left, view.Right), random.Next(view.Top, view.Bottom));
            if (expected.All(edge => GetDistance(point, edge) > error))
            {
                Assert.AreEqual(allLines.GetWinding(point), partLines.GetWinding(point), $"{description}, at {point}");
            }
        }
    }

    private static void AssertNear((PointF64 From, PointF64 To)[] edges, (PointF64 From, PointF64 To)[] others, double error, string message)
    {
        // Most edges are exactly the same.
        var same = others.ToHashSet();
        foreach (var edge in edges)
        {
            if (!same.Contains(edge))
            {
                foreach (var point in new[] { edge.From, PointF64.Lerp(edge.From, edge.To, 0.5), edge.To })
                {
                    Assert.IsTrue(others.Any(other => GetDistance(point, other) <= error), $"{message} at {point}");
                }
            }
        }
    }

    private static (PointF64 From, PointF64 To)[] GetEdges(LineRecorder recorder)
        => [.. recorder.Contours.SelectMany(contour => contour.Points.Select((point, i) => (From: point, To: contour.Points[(i + 1) % contour.Points.Length])))];

    // The parts of the edges that are in the view.
    private static (PointF64 From, PointF64 To)[] GetEdgesIn((PointF64 From, PointF64 To)[] edges, RectF64 view)
    {
        var result = new List<(PointF64, PointF64)>();
        foreach (var (from, to) in edges)
        {
            double first = 0, last = 1;
            Clip(from.X, to.X, view.Left, view.Right);
            Clip(from.Y, to.Y, view.Top, view.Bottom);
            if (first <= last)
            {
                result.Add((first == 0 ? from : PointF64.Lerp(from, to, first), last == 1 ? to : PointF64.Lerp(from, to, last)));
            }

            void Clip(double start, double end, double least, double largest)
            {
                if (start == end)
                {
                    last = start >= least && start <= largest ? last : -1;
                    return;
                }
                double toLeast = (least - start) / (end - start), toLargest = (largest - start) / (end - start);
                first = Math.Max(first, Math.Min(toLeast, toLargest));
                last = Math.Min(last, Math.Max(toLeast, toLargest));
            }
        }
        return [.. result];
    }

    private static double GetDistance(PointF64 point, (PointF64 From, PointF64 To) edge)
    {
        var way = edge.To - edge.From;
        var length2 = way.LengthSquared;
        var t = length2 > 0 ? Math.Clamp(SizeF64.Dot(point - edge.From, way) / length2, 0, 1) : 0;
        return PointF64.Distance(point, edge.From + way * t);
    }

    private static LineRecorder GetOutline(GeometryPath path, in Stroke stroke, RectF64? view)
    {
        var recorder = new LineRecorder();
        if (view is { } limited)
        {
            PathStroker.Stroke(path, stroke, Matrix3x2F64.Identity, Tolerance, limited, ref recorder);
        }
        else
        {
            PathStroker.Stroke(path, stroke, Matrix3x2F64.Identity, Tolerance, ref recorder);
        }
        return recorder;
    }

    private static int CountLines(GeometryPath path, in Stroke stroke, RectF64 view) => GetOutline(path, stroke, view).LineCount;
}
