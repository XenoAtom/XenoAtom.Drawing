using System.Globalization;
using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Helpers;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests;

/// <summary>Strokes are compared with <see cref="StrokeReference"/>, which builds them from their definition.</summary>
[TestClass]
public sealed class PathStrokerTests
{
    private static readonly double Tolerance = PathFlattener.DefaultTolerance;

    [TestMethod]
    public void RandomPaths_CoverWhatTheReferenceCovers()
    {
        var random = new RandomNumbers(11);
        foreach (var size in new[] { 1.0, 10, 100, 1000 })
        {
            for (var round = 0; round < 100; round++)
            {
                PointF64 Next() => new(random.Next(0, size), random.Next(0, size));
                Check(NextPath(random, Next), NextStroke(random, size), Matrix3x2F64.Identity, Tolerance, random, $"Round {round} of size {size}");
            }
        }
    }

    [TestMethod]
    public void DegeneratePaths_CoverWhatTheReferenceCovers()
    {
        // Small whole numbers give equal points, points on a line, curves that turn back, cusps, and corners of 180°.
        var random = new RandomNumbers(12);
        for (var round = 0; round < 600; round++)
        {
            var scale = Math.ScaleB(1, random.NextInt(9) - 1);
            PointF64 Next() => new(random.NextSmall() * scale, random.NextSmall() * scale);
            Check(NextPath(random, Next), NextStroke(random, 8 * scale), Matrix3x2F64.Identity, Tolerance, random, $"Round {round} of scale {scale}");
        }
    }

    [TestMethod]
    public void Dashes_CoverWhatTheReferenceCovers()
    {
        var random = new RandomNumbers(13);
        for (var round = 0; round < 600; round++)
        {
            var size = Math.ScaleB(1, random.NextInt(10));
            PointF64 Next() => round % 2 == 0 ? new(random.Next(0, size), random.Next(0, size)) : new(random.NextSmall() * size / 8, random.NextSmall() * size / 8);
            var dashes = new double[random.NextInt(4) + 1];
            foreach (ref var dash in dashes.AsSpan())
            {
                dash = random.NextInt(5) == 0 ? 0 : size * random.Next(0.02, 0.5);
            }
            var stroke = NextStroke(random, size) with { Dashes = dashes, DashOffset = random.NextInt(3) == 0 ? 0 : random.Next(-size, size) };
            Check(NextPath(random, Next), stroke, Matrix3x2F64.Identity, Tolerance, random, $"Round {round} of size {size}");
        }
    }

    [TestMethod]
    public void AnyMatrixAndTolerance()
    {
        // Matrices that mirror, skew and scale differently in both directions. The line gets wider in one direction than in the other.
        var random = new RandomNumbers(14);
        for (var round = 0; round < 400; round++)
        {
            PointF64 Next() => new(random.Next(0, 10), random.Next(0, 10));
            var matrix = new Matrix3x2F64(random.Next(-9, 9), random.Next(-9, 9), random.Next(-9, 9), random.Next(-9, 9), random.Next(-1e3, 1e3), 7);
            var stroke = NextStroke(random, 10) with { Dashes = random.NextInt(4) == 0 ? [1.5, 0.7, 0.1] : default };
            Check(NextPath(random, Next), stroke, matrix, Math.ScaleB(1, -random.NextInt(8)), random, $"Round {round}");
        }
    }

    [TestMethod]
    public void Cusps_CoverWhatTheReferenceCovers()
    {
        var random = new RandomNumbers(15);
        foreach (var width in new[] { 0.5, 20, 700 })
        {
            for (var exponent = 0; exponent < 50; exponent += 3)
            {
                foreach (var sign in new[] { -1, 0, 1 })
                {
                    // At 0, the curve stops and goes back in the middle. Beside it, it has a very tight bend, or a tiny loop.
                    var distance = 1 + sign * Math.ScaleB(1, -exponent);
                    var stroke = new Stroke(width) { Join = LineJoin.Round };
                    var cubic = new PathBuilder().MoveTo(new(0, 0)).CubicTo(new(50 + 50 * distance, 100), new(50 - 50 * distance, 100), new(100, 0)).Build();
                    Check(cubic, stroke, Matrix3x2F64.Identity, Tolerance, random, $"1 + {sign} / 2^{exponent}");
                    var quadratic = new PathBuilder().MoveTo(new(0, 0)).QuadraticTo(new(100, sign * Math.ScaleB(50, -exponent)), new(30, 0)).Build();
                    Check(quadratic, stroke, Matrix3x2F64.Identity, Tolerance, random, $"Quadratic {sign} / 2^{exponent}");
                }
            }
        }
    }

    [TestMethod]
    public void Reference_AStationaryPointIsNotAlwaysACusp()
    {
        // At the middle both derivatives vanish, but the path keeps going straight.
        var path = new PathBuilder().MoveTo(default).CubicTo(new(10, 0), default, new(10, 0)).Build();
        var reference = new StrokeReference(path, new Stroke(2), Matrix3x2F64.Identity, 0.01);
        Assert.IsTrue(reference.GetPoints().All(point => point.IsFinite));
        Assert.AreEqual(20, reference.ToRasterizer().GetArea(FillRule.NonZero), 1e-9);
    }

    [TestMethod]
    [DataRow(0.05, false)]
    [DataRow(0.001, false)]
    [DataRow(0.05, true)]
    [DataRow(5e-7, true)]
    public void AShortTurn_CanMoveTheEdgeOfAWideStroke(double a, bool reference)
    {
        // The derivative is (a² + t², 2at). It starts almost at rest, turns 45° at a, then turns back.
        var path = new PathBuilder().MoveTo(default).CubicTo(new(a * a / 3, 0), new(2 * a * a / 3, a / 3), new(1.0 / 3 + a * a, a)).Build();
        var stroke = new Stroke(20);
        var point = new PointF64(3, -5);
        var outside = new PointF64(-5, -5);
        if (reference)
        {
            var expected = new StrokeReference(path, stroke, Matrix3x2F64.Identity, 0.006);
            Assert.IsTrue(expected.Contains(point));
            Assert.IsFalse(expected.Contains(outside));
        }
        else
        {
            var actual = GetOutline(path, stroke, Matrix3x2F64.Identity, 3e-4).ToRasterizer();
            Assert.IsTrue(actual.GetWinding(point) > 0);
            Assert.AreEqual(0, actual.GetWinding(outside));
        }
    }

    [TestMethod]
    public void TheCrossingBend_CanBeLargestBetweenTheRibs()
    {
        // For -1 <= t <= 1, p(t) = (t - t³/5, c t²/2). The ribs at both ends cross at (0, c/2 + 0.32/c).
        // The second derivative of (crossing - p) · p' is 2.4 (t - t³): zero at both ends, 0.9 at t = 0.5.
        var c = Math.Sqrt(0.8);
        var left = StrokeOutline.GetCrossingBendBound(new(0.8, 0.32 / c), new(0.4, -c), new(1.2, c), new(-1.2, 0), 2);
        var right = StrokeOutline.GetCrossingBendBound(new(-0.8, 0.32 / c), new(0.4, c), new(-1.2, c), new(-1.2, 0), -2);
        Assert.IsTrue(Math.Max(left, right) >= 0.9);
    }

    [TestMethod]
    public void ASharpTurn_CanBeMuchLongerThanItsChord()
    {
        // Both tangents still point along the chord by more than the required cosine of 0.1.
        var angle = 2 * Math.Acos(0.11);
        var chord = new SizeF64(2 * Math.Sin(angle / 2), 0);
        Assert.IsTrue(StrokeOutline.GetTurnLengthBound(chord) >= angle);
    }

    [TestMethod]
    public void CloseInflections_CanTurnInBothDirections()
    {
        // With s = t - 0.5 the derivative is (a² + s², 2as). The two turns are only 2a apart.
        const double a = 1e-7;
        var path = new PathBuilder().MoveTo(default).CubicTo(new((0.25 + a * a) / 3, -a / 3), new(2 * a * a / 3, -a / 3), new(1.0 / 12 + a * a, 0)).Build();
        var stroke = new Stroke(20);
        var actual = GetOutline(path, stroke, Matrix3x2F64.Identity, 0.6).ToRasterizer();
        Assert.IsTrue(actual.GetWinding(new(3, -5)) > 0);
        Assert.IsTrue(actual.GetWinding(new(-3, -5)) > 0);
        Assert.AreEqual(0, actual.GetWinding(new(6, -3)));
    }

    [TestMethod]
    public void AControlPointAtAnEnd_CoversWhatTheReferenceCovers()
    {
        // The curve stops at that end. With numbers that are not whole, a rounding error can look like a turn back just before.
        var random = new RandomNumbers(21);
        for (var round = 0; round < 300; round++)
        {
            var size = Math.ScaleB(1, random.NextInt(10));
            PointF64 Next() => new(random.Next(0, size), random.Next(0, size));
            PointF64 start = Next(), control = Next(), end = Next();
            var path = new PathBuilder().MoveTo(start).CubicTo(round % 3 == 0 ? start : control, round % 3 == 1 ? control : end, end).CubicTo(control, start, start).Build();
            var stroke = NextStroke(random, size);
            Check(path, round % 2 == 0 ? stroke : stroke with { Dashes = [size * random.Next(0.1, 0.5)] }, Matrix3x2F64.Identity, Tolerance, random, $"Round {round} of size {size}");
        }

        // A fuzzer found this. The error put the turn back at 1 - 1e-8, and the outline had a half circle too much.
        var found = new PathBuilder().MoveTo(new(22.151964987698925, 28.818184702106837))
            .CubicTo(new(0.51489131176606351, 15.283799580896179), new(0.54117645348477017, 31.351397797163294), new(0.54117645348477017, 31.351397797163294)).Build();
        foreach (var tolerance in new[] { Tolerance, Tolerance / 4 })
        {
            Check(found, new Stroke(120.08523550261056), Matrix3x2F64.Identity, tolerance, random, "Found");
        }
    }

    [TestMethod]
    public void ABendThatNeedsManyPieces_KeepsAFineTolerance()
    {
        // With a tolerance of 0.0001, the inner side needs many times the pieces that the density of the curve asks for. When there were not
        // enough, edges were 5 units away.
        var path = new PathBuilder().MoveTo(new(71.8, 91)).CubicTo(new(72.2, 94.4), new(69.5, 19.7), new(71.4, 77.5)).Build();
        var stroke = new Stroke(34.5);
        var coarse = GetOutline(path, stroke, Matrix3x2F64.Identity, 0.02).ToRasterizer();
        var fine = GetOutline(path, stroke, Matrix3x2F64.Identity, 0.0001).ToRasterizer();
        for (var y = 0; y < 120; y++)
        {
            for (var x = 40; x < 105; x++)
            {
                var point = new PointF64(x + 0.4567, y + 0.1234);
                Assert.AreEqual(coarse.GetWinding(point) != 0, fine.GetWinding(point) != 0, $"{point}");
            }
        }
    }

    [TestMethod]
    public void ADashThatEndsInATightBend_HasACapInTheRightDirection()
    {
        // The ellipse is a quarter of a pixel wide, and turns with a radius of 1/140 of the tolerance. Its contour starts at the top, in the bend.
        var points = new PathBuilder().AddEllipse(new(1.8558564511387872, 0.96903413765553115, 1.9031455507050945, 1.7729870927394307)).Build().Points;
        var builder = new PathBuilder().MoveTo(points[18]);
        for (var i = 0; i < 8; i++)
        {
            var curve = points.Slice((i + 6) % 8 * 3 + 1, 3);
            builder.CubicTo(curve[0], curve[1], curve[2]);
        }
        var path = builder.Close().Build();
        var stroke = new Stroke(7.1320568076949833) { Cap = LineCap.Square, Dashes = [0.0790381065285942, 0.284489397343476], DashOffset = 0.4419529244499061 };
        var winding = GetOutline(path, stroke).ToRasterizer().GetWinding(new(5.5296, 0.7762));
        Assert.IsTrue(winding > 0);
    }

    [TestMethod]
    [DataRow(1e-3, true)]
    [DataRow(1e-6, false)]
    [DataRow(1e-200, false)]
    public void AShortControlVector_SetsTheDirectionIfItIsNoRoundingError(double length, bool counts)
    {
        // The start rib goes from (-10, 0) to (10, 0) and turns almost at once. The definition has no shortest length, the stroker has one.
        var path = new PathBuilder().MoveTo(default).QuadraticTo(new(0, length), new(100, 0)).Build();
        var stroke = new Stroke(20);
        var point = new PointF64(-5, 5);
        Assert.IsTrue(new StrokeReference(path, stroke, Matrix3x2F64.Identity, 0.002).Contains(point));
        Assert.AreEqual(counts, GetOutline(path, stroke).ToRasterizer().GetWinding(point) > 0);
    }

    [TestMethod]
    [DataRow(1e-200)]
    [DataRow(1e200)]
    public void AScaleThatCancelsTheUnits_KeepsTheDashes(double unit)
    {
        var path = new PathBuilder().MoveTo(default).LineTo(new(10 * unit, 0)).Build();
        var stroke = new Stroke(2 * unit) { Dashes = [4 * unit, 2 * unit] };
        var outline = GetOutline(path, stroke, Matrix3x2F64.CreateScale(1 / unit));
        Assert.AreEqual(2, outline.Contours.Count);
        Assert.AreEqual(16, outline.ToRasterizer().GetArea(FillRule.NonZero), 1e-9);
    }

    [TestMethod]
    public void Pictures_AreTheSameAsThoseOfTheReference()
    {
        // The coverage of each pixel, with a small tolerance. Edges that move by the tolerance change a pixel by not much more.
        var random = new RandomNumbers(16);
        for (var round = 0; round < 12; round++)
        {
            PointF64 Next() => new(random.Next(5, 35), random.Next(5, 35));
            var path = NextPath(random, Next);
            var stroke = NextStroke(random, 40) with { MiterLimit = 2, Dashes = round % 3 == 0 ? [9, 5] : default };
            var pixels = new Rect32(0, 0, 40, 40);
            var actual = GetOutline(path, stroke, Matrix3x2F64.Identity, 0.005).ToRasterizer().Rasterize(pixels, FillRule.NonZero);
            var expected = new StrokeReference(path, stroke, Matrix3x2F64.Identity, 0.005).ToRasterizer().Rasterize(pixels, FillRule.NonZero);
            var (difference, pixel) = actual.FindLargestDifference(expected);
            Assert.IsTrue(difference < 0.05, $"Round {round}: pixel {pixel} differs by {difference}: {Describe(path, stroke, Matrix3x2F64.Identity, 0.005)}");
        }
    }

    [TestMethod]
    public void SimpleShapes_HaveTheFewestLines()
    {
        // A line, with and without a cap.
        var line = new PathBuilder().MoveTo(new(10, 5)).LineTo(new(20, 5)).Build();
        AssertContours(GetOutline(line, new Stroke(2)), [[new(10, 4), new(20, 4), new(20, 6), new(10, 6)]]);
        AssertContours(GetOutline(line, new Stroke(2) { Cap = LineCap.Square }), [[new(9, 4), new(21, 4), new(21, 6), new(9, 6)]]);

        // A rectangle has an outer and an inner contour, and all of its corners.
        var rect = new PathBuilder().AddRect(new(10, 10, 30, 20)).Build();
        AssertContours(GetOutline(rect, new Stroke(2)), [[new(9, 9), new(31, 9), new(31, 21), new(9, 21)], [new(11, 19), new(29, 19), new(29, 11), new(11, 11)]]);

        // The same, mirrored: the direction does not change.
        var mirrored = GetOutline(rect, new Stroke(2), Matrix3x2F64.CreateScale(-1, 1));
        AssertContours(mirrored, [[new(-29, 19), new(-11, 19), new(-11, 11), new(-29, 11)], [new(-31, 9), new(-9, 9), new(-9, 21), new(-31, 21)]]);

        // Nothing is covered twice where lines are longer than the width, also at the inner side of the corners.
        var zigzag = new PathBuilder().MoveTo(new(0, 0)).LinesTo(new(30, 10), new(0, 20), new(30, 25), new(3, 50)).Build();
        foreach (var join in Enum.GetValues<LineJoin>())
        {
            var outline = GetOutline(zigzag, new Stroke(3) { Join = join }).ToRasterizer();
            var random = new RandomNumbers(17);
            for (var i = 0; i < 2000; i++)
            {
                Assert.IsTrue(outline.GetWinding(new(random.Next(-5, 35), random.Next(-5, 55))) is 0 or 1);
            }
        }
    }

    [TestMethod]
    public void ThinStrokes_KeepTheirArea()
    {
        // Curves are up to the tolerance away from their place, and much farther than the width, but the area of a pixel gets its part.
        var circle = new PathBuilder().AddEllipse(new(0, 0, 100, 100)).Build();
        foreach (var width in new[] { 1e-6, 0.001, 0.05, 1 })
        {
            var area = GetOutline(circle, new Stroke(width)).ToRasterizer().GetArea(FillRule.NonZero);
            Assert.AreEqual(1, area / (width * Math.PI * 100), 0.01, $"Width {width}");
        }
    }

    [TestMethod]
    public void PathsWithoutLength_HaveOnlyCaps()
    {
        var nothing = new PathBuilder().MoveTo(new(5, 5)).Build();
        var line = new PathBuilder().MoveTo(new(5, 5)).LineTo(new(5, 5)).Build();
        var curve = new PathBuilder().MoveTo(new(5, 5)).CubicTo(new(5, 5), new(5, 5), new(5, 5)).Build();
        var closed = new PathBuilder().MoveTo(new(5, 5)).Close().Build();
        Assert.AreEqual(0, GetOutline(nothing, new Stroke(2) { Cap = LineCap.Round }).Contours.Count);
        foreach (var path in new[] { line, curve, closed })
        {
            Assert.AreEqual(0, GetOutline(path, new Stroke(2)).Contours.Count);
            AssertContours(GetOutline(path, new Stroke(2) { Cap = LineCap.Square }), [[new(4, 4), new(6, 4), new(6, 6), new(4, 6)]]);
            var circle = GetOutline(path, new Stroke(20) { Cap = LineCap.Round }).Single;
            foreach (var point in circle)
            {
                Assert.AreEqual(10, PointF64.Distance(point, new(5, 5)), 1e-9);
            }

            // The square has the direction of the path, not that of the pixels.
            var turned = GetOutline(path, new Stroke(2) { Cap = LineCap.Square }, Matrix3x2F64.CreateRotation(1)).Single;
            Assert.AreEqual(0, PointF64.Distance(turned[0], Matrix3x2F64.CreateRotation(1).Transform(new PointF64(4, 4))), 1e-12);
        }
    }

    [TestMethod]
    public void DashBound_CoversTheControlPolygonAndCaps()
    {
        var random = new RandomNumbers(93);
        var lists = StrokeLists.Rent();
        try
        {
            for (var i = 0; i < 2000; i++)
            {
                var point = Next();
                var path = i % 8 == 0 ? new PathBuilder().MoveTo(point).LineTo(point).Build() : NextPath(random, Next);
                var pathTransform = Matrix3x2F64.CreateScale(random.Next(0.01, 100), random.Next(0.1, 2));
                path = path.Transform(pathTransform);
                var matrix = Matrix3x2F64.CreateRotation(random.Next(0, 6)) * Matrix3x2F64.CreateScale(random.Next(0.1, 10), 1);
                var length = 0.0;
                for (var j = 1; j < path.Points.Length; j++)
                {
                    length += PointF64.Distance(path.Points[j - 1], path.Points[j]);
                }
                if (path.Verbs[^1] == PathVerb.Close)
                {
                    length += PointF64.Distance(path.Points[^1], path.Points[0]);
                }
                Assert.IsLessThanOrEqualTo(path.MaxContourLength, length);
                var step = Math.Pow(10, random.Next(-4, 2));
                var stroke = new Stroke(Math.Pow(10, random.Next(-2, 6))) { Cap = i % 2 == 0 ? LineCap.Round : LineCap.Square, Dashes = i % 3 == 0 ? [0, step, step] : [step, step] };
                Assert.IsTrue(StrokeSpace.TryCreate(path.Points, stroke, matrix, Tolerance, out var space, out _));
                var outline = new StrokeOutline(space, stroke, lists);
                var count = stroke.Dashes.Length == 3 ? 6 : 2;
                var patterns = Math.Ceiling(length / (step * (count == 6 ? 4 : 2)));
                if (length == 0)
                {
                    Assert.IsFalse(DashWalker.MayReachLimit(stroke, path.MaxContourLength, matrix), $"Point {i}");
                }
                else if (patterns * count * Math.Max(1, outline.CapLineCount / 32) > 262144)
                {
                    Assert.IsTrue(DashWalker.MayReachLimit(stroke, path.MaxContourLength, matrix), $"Path {i}");
                }
            }
        }
        finally
        {
            lists.Return();
        }

        PointF64 Next() => new(random.Next(-100, 100), random.Next(-100, 100));
    }

    [TestMethod]
    public void DashBound_RejectsTinyPatternsAndNonFiniteResults()
    {
        var stroke = new Stroke(2) { Dashes = [10, 5], Cap = LineCap.Round };
        var matrix = Matrix3x2F64.Identity;
        Assert.IsFalse(DashWalker.MayReachLimit(stroke, 0, matrix));
        Assert.IsTrue(DashWalker.MayReachLimit(stroke, double.PositiveInfinity, matrix));
        Assert.IsTrue(DashWalker.MayReachLimit(stroke, double.NegativeInfinity, matrix));
        Assert.IsTrue(DashWalker.MayReachLimit(stroke, double.NaN, matrix));
        Assert.IsTrue(DashWalker.MayReachLimit(stroke with { Dashes = [double.PositiveInfinity, 1] }, 1, matrix));
        Assert.IsTrue(DashWalker.MayReachLimit(stroke with { Dashes = [double.NaN, 1] }, 1, matrix));
        Assert.IsTrue(DashWalker.MayReachLimit(stroke with { Dashes = [double.Epsilon, double.Epsilon] }, 1, matrix));
        Assert.IsTrue(DashWalker.MayReachLimit(stroke, 1, Matrix3x2F64.CreateScale(double.PositiveInfinity)));
        Assert.IsTrue(DashWalker.MayReachLimit(stroke, 1, Matrix3x2F64.CreateScale(double.MaxValue)));
    }

    [TestMethod]
    public void ManyZeroDashes_StillCountTowardsTheLimit()
    {
        var dashes = new double[262146];
        dashes[^1] = 1000;
        var line = new PathBuilder().MoveTo(default).LineTo(new(10, 0)).Build();
        var stroke = new Stroke(2) { Dashes = dashes, Cap = LineCap.Square };
        var sink = new CountingSink();
        PathStroker.Stroke(line, stroke, Matrix3x2F64.Identity, Tolerance, ref sink);
        Assert.AreEqual(3, sink.LineCount);
    }

    [TestMethod]
    public void Reference_RejectsAnUnusablePrecisionAndAnExcessivePattern()
    {
        var path = new PathBuilder().MoveTo(default).LineTo(new(1, 0)).Build();
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new StrokeReference(path, new Stroke(2), Matrix3x2F64.Identity, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new StrokeReference(path, new Stroke(2), Matrix3x2F64.Identity, 1e-100));
        Assert.ThrowsExactly<InvalidOperationException>(() => new StrokeReference(path, new Stroke(1) { Dashes = [double.Epsilon] }, Matrix3x2F64.Identity, 0.1));
    }

    [TestMethod]
    public void Reference_UsesTheDefinedFallbackForInvalidStrokes()
    {
        var path = new PathBuilder().MoveTo(default).LineTo(new(10, 0)).Build();
        var invalid = new Stroke(-2);
        Assert.AreEqual(0, new StrokeReference(path, invalid, Matrix3x2F64.Identity, 0.002).PieceCount);
        var solid = new Stroke(2) { Dashes = [1, 2], DashOffset = double.NaN };
        Assert.IsTrue(new StrokeReference(path, solid, Matrix3x2F64.Identity, 0.002).Contains(new(2, 0)));
    }

    [TestMethod]
    public void Reference_AHugeDashOffsetDoesNotLoseItsRemainder()
    {
        var path = new PathBuilder().MoveTo(default).LineTo(new(10, 0)).Build();
        var stroke = new Stroke(2) { Dashes = [4, 2], DashOffset = 1e20 };
        // 10 to the power 20 leaves 4 when divided by 6. The line begins with a gap.
        var reference = new StrokeReference(path, stroke, Matrix3x2F64.Identity, 0.002);
        Assert.IsFalse(reference.Contains(new(1, 0)));
        Assert.IsTrue(reference.Contains(new(5, 0)));
    }

    [TestMethod]
    public void Dashes_FollowTheirLengths()
    {
        var line = new PathBuilder().MoveTo(new(0, 0)).LineTo(new(10, 0)).Build();
        AssertContours(GetOutline(line, new Stroke(2) { Dashes = [4, 2] }), [Dash(0, 4), Dash(6, 10)]);
        AssertContours(GetOutline(line, new Stroke(2) { Dashes = [4, 2], DashOffset = 5 }), [Dash(1, 5), Dash(7, 10)]);
        AssertContours(GetOutline(line, new Stroke(2) { Dashes = [4, 2], DashOffset = -1 }), [Dash(1, 5), Dash(7, 10)]);

        // An odd number of lengths: 3 dash, 1 gap, 2 dash, 3 gap, 1 dash, 2 gap.
        AssertContours(GetOutline(line, new Stroke(2) { Dashes = [3, 1, 2] }), [Dash(0, 3), Dash(4, 6), Dash(9, 10)]);

        // A dash that ends at a corner does not turn around it, and one that starts there does not start before.
        var corner = new PathBuilder().MoveTo(new(0, 0)).LineTo(new(10, 0)).LineTo(new(10, 10)).Build();
        AssertContours(GetOutline(corner, new Stroke(2) { Dashes = [10.0 / 3] }), [Dash(0, 10 / 3.0), Dash(20 / 3.0, 10), [new(11, 10 / 3.0), new(11, 20 / 3.0), new(9, 20 / 3.0), new(9, 10 / 3.0)]]);

        // Dots at every 5.
        var dots = GetOutline(line, new Stroke(2) { Cap = LineCap.Square, Dashes = [0, 5] });
        AssertContours(dots, [Dash(-1, 1), Dash(4, 6)]);

        // In a closed contour, the last dash goes on into the first one. A dash that is longer than the contour closes it.
        var square = new PathBuilder().AddRect(new(0, 0, 10, 10)).Build();
        AssertContours(GetOutline(square, new Stroke(2) { Dashes = [5, 25, 10, 90] }), [[new(-1, 10), new(-1, -1), new(5, -1), new(5, 1), new(1, 1), new(1, 10)]]);
        Assert.AreEqual(2, GetOutline(square, new Stroke(2) { Dashes = [100, 1] }).Contours.Count);

        // These lengths make no sense, so the line is solid.
        foreach (var dashes in new double[][] { [], [0], [0, 0], [-1, 5], [double.NaN], [1, double.PositiveInfinity] })
        {
            AssertContours(GetOutline(line, new Stroke(2) { Dashes = dashes }), [Dash(0, 10)]);
        }
        AssertContours(GetOutline(line, new Stroke(2) { Dashes = [1, 1], DashOffset = double.NaN }), [Dash(0, 10)]);

        static PointF64[] Dash(double from, double to) => [new(from, -1), new(to, -1), new(to, 1), new(from, 1)];
    }

    [TestMethod]
    public void MiterLimit_IsTheOneOfSvg()
    {
        // At an angle of 60°, a miter is twice as long as the width.
        var corner = new PathBuilder().MoveTo(new(10, 0)).LineTo(new(0, 0)).LineTo(new(5, 5 * Math.Sqrt(3))).Build();
        Assert.AreEqual(6, GetOutline(corner, new Stroke(1) { MiterLimit = 2.001 }).Single.Length);
        foreach (var limit in new[] { 1.999, 1, 0.5, 0, -1, double.NaN })
        {
            Assert.AreEqual(7, GetOutline(corner, new Stroke(1) { MiterLimit = limit }).Single.Length, $"Limit {limit}");
        }
        Assert.AreEqual(6, GetOutline(corner, new Stroke(1) { MiterLimit = double.PositiveInfinity }).Single.Length);
    }

    [TestMethod]
    public void MiterLimit_HasTheSameDefaultInEachStroke()
    {
        Assert.AreEqual(4, default(Stroke).MiterLimit);
        Assert.AreEqual(4, new Stroke(1).MiterLimit);
        Assert.AreEqual(new Stroke(1), new Stroke { Width = 1 });
        Assert.AreEqual(new Stroke(1).GetHashCode(), new Stroke(1) { MiterLimit = 4 }.GetHashCode());
        Assert.AreNotEqual(new Stroke(1), new Stroke(1) { MiterLimit = 0 });
    }

    [TestMethod]
    public void HugeAndTinyInputs_StayWithinTheLimits()
    {
        // Every combination of extreme numbers ends, and gives finite points. The recorder checks that.
        var random = new RandomNumbers(18);
        for (var round = 0; round < 300; round++)
        {
            var exponent = random.NextInt(600) - 300;
            double NextNumber() => random.NextInt(8) == 0 ? random.NextAny() : random.NextInt(4) == 0 ? 0 : Math.ScaleB(random.Next(-1, 1), exponent + random.NextInt(40));
            PointF64 Next() => new(NextNumber(), NextNumber());
            var stroke = NextStroke(random, Math.ScaleB(1, exponent + random.NextInt(60) - 30)) with { Dashes = random.NextInt(3) == 0 ? [Math.Abs(NextNumber()), Math.Abs(NextNumber())] : default, DashOffset = random.NextInt(3) == 0 ? NextNumber() : 0 };
            var matrix = random.NextInt(2) == 0 ? Matrix3x2F64.Identity : new Matrix3x2F64(NextNumber(), NextNumber(), NextNumber(), NextNumber(), NextNumber(), NextNumber());
            var sink = new CountingSink();
            PathStroker.Stroke(NextPath(random, Next), stroke, matrix, Math.ScaleB(1, exponent + random.NextInt(40) - 10), ref sink);
            Assert.IsTrue(sink.IsFinite, $"Round {round}");
        }

        // A curve that needs more lines than the limit, and more dashes than the limit.
        var curve = new PathBuilder().MoveTo(new(0, 0)).CubicTo(new(1e12, 0), new(0, 1e12), new(1e12, 1e12)).Build();
        var recorder = GetOutline(curve, new Stroke(1e10));
        Assert.IsTrue(recorder.LineCount is > 1000 and < 300_000, $"{recorder.LineCount} lines");
        Assert.AreEqual(1, GetOutline(curve, new Stroke(1e10) { Dashes = [1, 1] }).Contours.Count);
    }

    [TestMethod]
    public void SquareDots_StayFiniteWithASubnormalScale()
    {
        var path = new PathBuilder().MoveTo(default).LineTo(default).Build();
        var stroke = new Stroke(1e308) { Cap = LineCap.Square };
        var matrix = Matrix3x2F64.CreateScale(1e-310);
        var outline = GetOutline(path, stroke, matrix);
        Assert.AreEqual(1e-4, outline.ToRasterizer().GetArea(FillRule.NonZero), 1e-15);
    }

    [TestMethod]
    public void PathsWithoutAnOutline()
    {
        var line = new PathBuilder().MoveTo(new(0, 0)).LineTo(new(10, 0)).Build();
        foreach (var width in new[] { 0, -1, double.NaN, double.PositiveInfinity })
        {
            Assert.AreEqual(0, GetOutline(line, new Stroke(width)).Contours.Count, $"Width {width}");
        }
        Assert.AreEqual(0, GetOutline(line, default).Contours.Count);
        Assert.AreEqual(0, GetOutline(GeometryPath.Empty, new Stroke(1)).Contours.Count);
        Assert.AreEqual(0, GetOutline(new PathBuilder().MoveTo(new(0, 0)).LineTo(new(double.NaN, 0)).Build(), new Stroke(1)).Contours.Count);
        Assert.AreEqual(0, GetOutline(line, new Stroke(1), Matrix3x2F64.CreateScale(double.PositiveInfinity)).Contours.Count);
        Assert.AreEqual(0, GetOutline(line, new Stroke(1), Matrix3x2F64.CreateScale(0)).Contours.Count);
        Assert.AreEqual(0, GetOutline(line, new Stroke(1), Matrix3x2F64.CreateScale(1, 0)).ToRasterizer().GetArea(FillRule.NonZero), "Everything is on one line");
    }

    [TestMethod]
    public void BuilderAndPath_GiveTheSame()
    {
        var random = new RandomNumbers(19);
        for (var round = 0; round < 50; round++)
        {
            var builder = new PathBuilder();
            for (var i = random.NextInt(4); i >= 0; i--)
            {
                builder.AddPath(NextPath(random, () => new(random.Next(0, 50), random.Next(0, 50))));
            }
            LineRecorder expected = GetOutline(builder.Build(), new Stroke(3)), actual = new();
            PathStroker.Stroke(builder, new Stroke(3), Matrix3x2F64.Identity, Tolerance, ref actual);
            AssertContours(actual, [.. expected.Contours.Select(contour => contour.Points)]);
        }
    }

    [TestMethod]
    public void WrongArguments_Throw()
    {
        var sink = new LineRecorder();
        Assert.ThrowsExactly<ArgumentNullException>(() => PathStroker.Stroke((GeometryPath)null!, new Stroke(1), Matrix3x2F64.Identity, 1, ref sink));
        Assert.ThrowsExactly<ArgumentNullException>(() => PathStroker.Stroke((PathBuilder)null!, new Stroke(1), Matrix3x2F64.Identity, 1, ref sink));
        foreach (var tolerance in new[] { 0, -1, double.NaN, double.PositiveInfinity })
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PathStroker.Stroke(GeometryPath.Empty, new Stroke(1), Matrix3x2F64.Identity, tolerance, ref sink));
        }
    }

    [TestMethod]
    public void Strokes_AreNotAllocated() => NewThread.Run(() =>
    {
        var path = new PathBuilder().AddEllipse(new(0, 0, 500, 300)).AddRect(new(0, 0, 40, 40)).MoveTo(new(0, 0)).CubicTo(new(90, 0), new(-10, 70), new(200, 200)).Build();
        var stroke = new Stroke(60) { Join = LineJoin.Round, Cap = LineCap.Round };
        var dashed = stroke with { Dashes = [30, 10, 0, 5] };
        var skew = Matrix3x2F64.CreateSkew(1, 0.2);
        var sink = new CountingSink();
        for (var i = 0; i < 50; i++)
        {
            Draw();
        }
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 50; i++)
        {
            Draw();
        }
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.IsTrue(sink.LineCount > 0);

        void Draw()
        {
            PathStroker.Stroke(path, stroke, Matrix3x2F64.Identity, Tolerance, ref sink);
            PathStroker.Stroke(path, dashed, skew, Tolerance, ref sink);
            PathStroker.Stroke(path, stroke, skew, Tolerance, new RectF64(0, 0, 100, 100), ref sink);
            PathStroker.Stroke(path, dashed, Matrix3x2F64.Identity, Tolerance, new RectF64(0, 0, 100, 100), ref sink);
        }
    });

    [TestMethod]
    [DataRow(1e-2)]
    [DataRow(1e-3)]
    [DataRow(1e-4)]
    [DataRow(1e-5)]
    public void LongMiters_ReachTheirCorner(double halfAngle)
    {
        // Two lines that come to the origin from the left, one above and one below. The corner is on the axis.
        var way = new PointF64(-1000 * Math.Cos(halfAngle), 1000 * Math.Sin(halfAngle));
        var path = new PathBuilder().MoveTo(way).LineTo(new(0, 0)).LineTo(new(way.X, -way.Y)).Build();
        var outline = GetOutline(path, new Stroke(20) { MiterLimit = 1e6 }).Single;
        var tip = outline.MaxBy(p => p.X);
        Assert.AreEqual(10 / Math.Sin(halfAngle), tip.X, Tolerance / 100);
        Assert.AreEqual(0, tip.Y, Tolerance / 100);
    }

    [TestMethod]
    public void Outline_CanBeAPath()
    {
        var path = new PathBuilder().MoveTo(new(0, 0)).LineTo(new(10, 0)).Build();
        var outline = PathStroker.Stroke(path, new Stroke(2), Matrix3x2F64.CreateScale(2, 3), Tolerance);
        Assert.IsTrue(outline.TryGetRect(out var rect));
        Assert.AreEqual(new RectF64(0, -3, 20, 3), rect);
        Assert.AreSame(GeometryPath.Empty, PathStroker.Stroke(path, new Stroke(0), Matrix3x2F64.Identity, Tolerance));
        Assert.ThrowsExactly<ArgumentNullException>(() => PathStroker.Stroke(null!, new Stroke(2), Matrix3x2F64.Identity, Tolerance));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PathStroker.Stroke(path, new Stroke(2), Matrix3x2F64.Identity, 0));
    }

    [TestMethod]
    public void Sinks_CanStrokeOrThrow()
    {
        var path = new PathBuilder().AddEllipse(new(0, 0, 500, 300)).AddRect(new(0, 0, 40, 40)).Build();
        var stroke = new Stroke(5);
        var expected = GetOutline(path, stroke);

        var nested = new NestedSink(path, stroke);
        PathStroker.Stroke(path, stroke, Matrix3x2F64.Identity, Tolerance, ref nested);
        AssertSame(expected, nested.Outer);
        AssertSame(expected, nested.Inner);

        for (var count = 0; count < 4; count++)
        {
            var throwing = new ThrowingSink(count);
            Assert.ThrowsExactly<InvalidOperationException>(() => PathStroker.Stroke(path, stroke, Matrix3x2F64.Identity, Tolerance, ref throwing));
            AssertSame(expected, GetOutline(path, stroke));
        }

        static void AssertSame(LineRecorder expected, LineRecorder actual)
        {
            Assert.AreEqual(expected.Contours.Count, actual.Contours.Count);
            for (var i = 0; i < expected.Contours.Count; i++)
            {
                CollectionAssert.AreEqual(expected.Contours[i].Points, actual.Contours[i].Points);
            }
        }
    }

    [TestMethod]
    public void FiniteDashes_CanHaveASumThatOverflows()
    {
        var path = GeometryPath.Parse("M0 0H10");
        var stroke = new Stroke(1) { Dashes = [2, double.MaxValue, double.MaxValue, 2] };
        var outline = PathStroker.Stroke(path, stroke, Matrix3x2F64.Identity, Tolerance);
        Assert.AreEqual(2, outline.Bounds.Width);
    }

    [TestMethod]
    public void TheSmallestWidth_IsALimitOnTheWidthNotTheRadius()
    {
        var path = GeometryPath.Parse("M0 0H1");
        const double width = 1.5e-60;
        var outline = PathStroker.Stroke(path, new Stroke(width), Matrix3x2F64.Identity, Tolerance);
        Assert.AreEqual(width, outline.Bounds.Height);
    }

    [TestMethod]
    [DataRow(double.Epsilon, 1e308)]
    [DataRow(1e308, double.Epsilon)]
    public void ASubnormalWidthOrScale_CanGiveAVisibleStroke(double width, double scale)
    {
        var path = new PathBuilder().MoveTo(default).LineTo(new(width, 0)).Build();
        var outline = PathStroker.Stroke(path, new Stroke(width), Matrix3x2F64.CreateScale(scale), 1e-20);
        Assert.AreEqual(width * scale, outline.Bounds.Height);
    }

    [TestMethod]
    public void AShortLine_KeepsUnitTangentsForItsRoundCaps()
    {
        var path = new PathBuilder().MoveTo(default).LineTo(new(1.6e-162, 0)).Build();
        var outline = GetOutline(path, new Stroke(20) { Cap = LineCap.Round });
        Assert.IsTrue(outline.LineCount < 32, $"{outline.LineCount} lines");
        foreach (var point in outline.Single)
        {
            Assert.AreEqual(10, PointF64.Distance(default, point), 1e-9);
        }
    }

    [TestMethod]
    [DataRow(1e-3, true)]
    [DataRow(1e-6, false)]
    [DataRow(double.Epsilon, false)]
    public void ShortLines_MakeAMiterIfTheyAreNoRoundingError(double length, bool counts)
    {
        var path = new PathBuilder().MoveTo(default).LineTo(new(length, 0)).LineTo(new(length, 100)).Build();
        var stroke = new Stroke(20);
        Assert.AreEqual(counts ? 1 : 0, GetOutline(path, stroke).ToRasterizer().GetWinding(new(5, -5)));
    }

    [TestMethod]
    public void AnEndBesideTheStart_MakesNoSpike()
    {
        // Points that are computed, or come from float, miss the start by a rounding error. Its direction would make a corner with a long miter.
        var random = new RandomNumbers(12);
        for (var round = 0; round < 500; round++)
        {
            var size = Math.ScaleB(1, -random.NextInt(35) - 13);
            var end = new PointF64(random.Next(-size, size), random.Next(-size, size));
            var path = new PathBuilder().MoveTo(default).LinesTo([new(100, 0), new(100, 100), new(0, 100), end]).Close().Build();
            var bounds = RectF64.FromPoints(GetOutline(path, new Stroke(20)).Contours.SelectMany(contour => contour.Points).ToArray());
            Assert.IsTrue(new RectF64(-10, -10, 110, 110).Inflate(Tolerance).Contains(bounds), $"{bounds} with an end at {end}");
        }
    }

    [TestMethod]
    public void NestedStrokes_ReuseTheirLists() => NewThread.Run(() =>
    {
        var outer = StrokeLists.Rent();
        var inner = StrokeLists.Rent();
        inner.Return();
        outer.Return();
        Assert.AreSame(outer, StrokeLists.Rent());
        Assert.AreSame(inner, StrokeLists.Rent());
        inner.Return();
        outer.Return();
    });

    [TestMethod]
    public void AThrowingSink_ReturnsTheLists() => NewThread.Run(() =>
    {
        var path = new PathBuilder().MoveTo(default).LineTo(new(10, 0)).Build();
        var throwing = new ThrowingSink(1);
        var lists = StrokeLists.Rent();
        lists.Return();
        Assert.ThrowsExactly<InvalidOperationException>(() => PathStroker.Stroke(path, new Stroke(1), Matrix3x2F64.Identity, Tolerance, ref throwing));
        Assert.AreSame(lists, StrokeLists.Rent());
        lists.Return();
    });

    [TestMethod]
    public void Lists_GiveUpMemoryThatNobodyNeeds()
    {
        var lists = StrokeLists.Rent();
        lists.Left.UnsafeSetCount(100_000);
        lists.Return();
        Assert.AreSame(lists, StrokeLists.Rent());

        // Not because of many small strokes
        Assert.IsTrue(IsKept(5000, 10));

        // Not while something needs it from time to time
        for (var i = 0; i < 3; i++)
        {
            lists.UnusedSince -= StrokeLists.MaxUnusedTime * 9 / 10;
            Assert.IsTrue(IsKept(StrokeLists.StrokesPerLook, 10));
            Assert.IsTrue(IsKept(1, 50_000));
            Assert.IsTrue(IsKept(StrokeLists.StrokesPerLook, 10));
        }

        lists.UnusedSince -= StrokeLists.MaxUnusedTime + 1;
        Assert.IsFalse(IsKept(StrokeLists.StrokesPerLook, 10));

        bool IsKept(int strokes, int count)
        {
            for (var i = 0; i < strokes; i++)
            {
                lists.Right.UnsafeSetCount(count);
                lists.Return();
                if (StrokeLists.Rent() != lists)
                {
                    return false;
                }
            }
            return true;
        }
    }

    [TestMethod]
    public void Lists_OfAHugeStroke_StayUntilAGarbageCollection()
    {
        // The thread may never make another stroke, so that nothing looks at the time.
        const int Largest = 1 << 20;
        var kept = MakeStroke(Largest);
        GC.Collect();
        Assert.IsTrue(IsAlive(kept));

        var huge = MakeStroke(Largest + 1);
        GC.Collect();
        Assert.IsFalse(IsAlive(huge));

        [MethodImpl(MethodImplOptions.NoInlining)]
        static WeakReference<StrokeLists> MakeStroke(int count)
        {
            var lists = StrokeLists.Rent();
            lists.Left.UnsafeSetCount(count);
            lists.Return();
            Assert.AreSame(lists, StrokeLists.Rent());
            Assert.AreNotSame(lists, StrokeLists.Rent(), "A stroke in a stroke has its own.");
            lists.Return();
            return new(lists);
        }

        // Not in the test itself, whose code could keep the lists alive.
        [MethodImpl(MethodImplOptions.NoInlining)]
        static bool IsAlive(WeakReference<StrokeLists> lists) => lists.TryGetTarget(out _);
    }

    [TestMethod]
    public void FramesWithAHugeStroke_AreNotAllocated() => NewThread.Run(() =>
    {
        var path = new PathBuilder().MoveTo(default).LinesTo([.. Enumerable.Range(1, 2_000_000).Select(static i => new PointF64(i, i % 2 * 10))]).Build();
        var stroke = new Stroke(1);
        var sink = new CountingSink();
        var first = Draw(1);
        Assert.IsGreaterThan(1 << 25, first);
        Assert.IsLessThan(2 * first, Draw(20)); // A garbage collection can take the lists once

        long Draw(int count)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < count; i++)
            {
                PathStroker.Stroke(path, stroke, Matrix3x2F64.Identity, Tolerance, ref sink);
            }
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
    });

    [TestMethod]
    public void FramesWithOneLargeStroke_AreNotAllocated() => NewThread.Run(() =>
    {
        // As a map: a line with very many points, and then a lot of small ones
        var large = new PathBuilder().MoveTo(default).LinesTo([.. Enumerable.Range(1, 20_000).Select(static i => new PointF64(i, i % 2 * 10))]).Build();
        var small = new PathBuilder().MoveTo(default).LineTo(new(10, 5)).Build();
        var stroke = new Stroke(1);
        var sink = new CountingSink();
        Draw();
        Draw();
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 3; i++)
        {
            Draw();
        }
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);

        void Draw()
        {
            PathStroker.Stroke(large, stroke, Matrix3x2F64.Identity, Tolerance, ref sink);
            for (var i = 0; i < 1200; i++)
            {
                PathStroker.Stroke(small, stroke, Matrix3x2F64.Identity, Tolerance, ref sink);
            }
        }
    });

    private static Stroke NextStroke(RandomNumbers random, double size) => new(size * Math.ScaleB(1, 1 - random.NextInt(9)) * random.Next(0.5, 1))
    {
        Join = (LineJoin)random.NextInt(3),
        Cap = (LineCap)random.NextInt(3),
        MiterLimit = random.NextInt(3) == 0 ? random.Next(0, 20) : 4,
    };

    private static GeometryPath NextPath(RandomNumbers random, Func<PointF64> next)
    {
        var builder = new PathBuilder().MoveTo(next());
        for (var i = random.NextInt(4); i >= 0; i--)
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
        return random.NextInt(2) == 0 ? builder.Close().Build() : builder.Build();
    }

    private static LineRecorder GetOutline(GeometryPath path, in Stroke stroke) => GetOutline(path, stroke, Matrix3x2F64.Identity);

    private static LineRecorder GetOutline(GeometryPath path, in Stroke stroke, in Matrix3x2F64 matrix) => GetOutline(path, stroke, matrix, Tolerance);

    private static LineRecorder GetOutline(GeometryPath path, in Stroke stroke, in Matrix3x2F64 matrix, double tolerance)
    {
        var recorder = new LineRecorder();
        PathStroker.Stroke(path, stroke, matrix, tolerance, ref recorder);
        return recorder;
    }

    // Looks at points beside the outline and beside the edge of the reference. What is deeper inside than the tolerance has to be covered,
    // what is farther outside must not be, and nowhere is the winding negative.
    private static void Check(GeometryPath path, in Stroke stroke, in Matrix3x2F64 matrix, double tolerance, RandomNumbers random, string name)
    {
        var outline = GetOutline(path, stroke, matrix, tolerance);
        var reference = new StrokeReference(path, stroke, matrix, tolerance / 100);
        var lines = outline.ToRasterizer();
        var description = $"{name}: {Describe(path, stroke, matrix, tolerance)}";
        var limit = tolerance * 1.03;
        var edges = outline.Contours.SelectMany(contour => contour.Points.Select((point, i) => (From: point, To: contour.Points[(i + 1) % contour.Points.Length]))).ToArray();
        var others = reference.GetPoints();
        Assert.AreEqual(others.Length > 0, edges.Length > 0, description);
        if (edges.Length == 0)
        {
            return;
        }
        for (var i = 0; i < 60; i++)
        {
            PointF64 point;
            if (i % 2 == 0)
            {
                var (from, to) = edges[random.NextInt(edges.Length)];
                point = PointF64.Lerp(from, to, random.Next(0, 1));
            }
            else
            {
                point = others[random.NextInt(others.Length)];
            }
            var distance = i % 3 == 0 ? stroke.Width : limit * 1.2;
            point += new SizeF64(random.Next(-distance, distance), random.Next(-distance, distance));

            var winding = lines.GetWinding(point);
            Assert.IsTrue(reference.Allows(point, winding, limit), $"{description}, at {point}: the winding is {winding}");
        }
    }

    private static string Describe(GeometryPath path, in Stroke stroke, in Matrix3x2F64 matrix, double tolerance)
        => string.Create(CultureInfo.InvariantCulture, $"{string.Join(' ', path.Verbs.ToArray())} {string.Join(' ', path.Points.ToArray())}, {stroke.Width}, {stroke.Join} {stroke.MiterLimit}, {stroke.Cap}, [{string.Join(' ', stroke.Dashes.ToArray())}] {stroke.DashOffset}, by {matrix} within {tolerance}");

    // The same contours, whatever their first point is.
    private static void AssertContours(LineRecorder recorder, PointF64[][] expected)
    {
        var actual = string.Join(" | ", recorder.Contours.Select(contour => string.Join(' ', contour.Points)));
        Assert.AreEqual(expected.Length, recorder.Contours.Count, actual);
        for (var i = 0; i < expected.Length; i++)
        {
            var points = recorder.Contours[i].Points;
            Assert.IsTrue(recorder.Contours[i].IsClosed);
            Assert.AreEqual(expected[i].Length, points.Length, actual);
            Assert.IsTrue(Enumerable.Range(0, points.Length).Any(start => expected[i].Select((point, j) => PointF64.Distance(point, points[(start + j) % points.Length])).All(distance => distance < 1e-9)), actual);
        }
    }

    /// <summary>Makes a second outline while it gets the first one.</summary>
    private sealed class NestedSink(GeometryPath path, Stroke stroke) : ILineSink
    {
        public LineRecorder Outer { get; } = new();

        public LineRecorder Inner { get; private set; } = new();

        public void BeginContour(PointF64 start)
        {
            Inner = GetOutline(path, stroke);
            Outer.BeginContour(start);
        }

        public void AddLines(scoped ReadOnlySpan<PointF64> points) => Outer.AddLines(points);

        public void EndContour(bool isClosed) => Outer.EndContour(isClosed);
    }

    private sealed class ThrowingSink(int count) : ILineSink
    {
        private int _count = count;

        public void BeginContour(PointF64 start) => Count();

        public void AddLines(scoped ReadOnlySpan<PointF64> points) => Count();

        public void EndContour(bool isClosed) => Count();

        private void Count()
        {
            if (_count-- == 0)
            {
                throw new InvalidOperationException();
            }
        }
    }

    private struct CountingSink() : ILineSink
    {
        public int LineCount { get; private set; }

        public bool IsFinite { get; private set; } = true;

        public void BeginContour(PointF64 start) => IsFinite &= start.IsFinite;

        public void AddLines(scoped ReadOnlySpan<PointF64> points)
        {
            LineCount += points.Length;
            foreach (var point in points)
            {
                IsFinite &= point.IsFinite;
            }
        }

        public void EndContour(bool isClosed)
        {
        }
    }
}
