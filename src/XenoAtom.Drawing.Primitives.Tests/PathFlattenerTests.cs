using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests;

/// <summary>The tolerance is a promise, so every curve here is proven by <see cref="CurveVerifier"/>.</summary>
[TestClass]
public sealed class PathFlattenerTests
{
    private static readonly double Tolerance = PathFlattener.DefaultTolerance;

    [TestMethod]
    public void RandomCurves_StayWithinTheTolerance()
    {
        var random = new RandomNumbers(1);
        foreach (var size in new[] { 0.01, 0.3, 1, 10, 100, 1000, 10_000, 100_000 })
        {
            for (var round = 0; round < (size > 1000 ? 25 : 150); round++)
            {
                PointF64 Next() => new(random.Next(0, size), random.Next(0, size));
                Check(new PathBuilder().MoveTo(Next()).QuadraticTo(Next(), Next()), Tolerance, $"Quadratic {round} of size {size}");
                Check(new PathBuilder().MoveTo(Next()).CubicTo(Next(), Next(), Next()), Tolerance, $"Cubic {round} of size {size}");
            }
        }
    }

    [TestMethod]
    public void DegenerateCurves_StayWithinTheTolerance()
    {
        // Equal points, points on a line and symmetric curves are common among small whole numbers: cusps, loops, curves that turn back.
        var random = new RandomNumbers(2);
        for (var round = 0; round < 3000; round++)
        {
            var scale = Math.ScaleB(1, random.NextInt(12));
            var noise = random.NextInt(3) == 0 ? Math.ScaleB(scale, -random.NextInt(50)) : 0;
            var isFlat = random.NextInt(3) == 0;
            PointF64 Next()
            {
                double x = random.NextSmall() * scale, y = isFlat ? x * 0.5 : random.NextSmall() * scale;
                return new(x + random.Next(-noise, noise), y + random.Next(-noise, noise));
            }
            Check(new PathBuilder().MoveTo(Next()).QuadraticTo(Next(), Next()), Tolerance, $"Quadratic {round}");
            Check(new PathBuilder().MoveTo(Next()).CubicTo(Next(), Next(), Next()), Tolerance, $"Cubic {round}");
        }
    }

    [TestMethod]
    public void Cusps_StayWithinTheTolerance()
    {
        // The two arms cross in the control points. For 1, the curve stops and turns back in the middle. Beside it, it has a very tight bend.
        for (var exponent = 0; exponent < 50; exponent++)
        {
            foreach (var sign in new[] { -1, 1 })
            {
                var width = 1 + sign * Math.ScaleB(1, -exponent);
                Check(new PathBuilder().MoveTo(new(0, 0)).CubicTo(new(500 + 500 * width, 1000), new(500 - 500 * width, 1000), new(1000, 0)), Tolerance, $"1 + {sign} / 2^{exponent}");

                // A tight bend of a quadratic curve, down to one that goes back over itself.
                Check(new PathBuilder().MoveTo(new(0, 0)).QuadraticTo(new(1000, sign * Math.ScaleB(500, -exponent)), new(300, 0)), Tolerance, $"Quadratic {sign} / 2^{exponent}");
            }
        }
    }

    [TestMethod]
    public void AnyMatrixAndTolerance()
    {
        var random = new RandomNumbers(3);
        for (var round = 0; round < 1000; round++)
        {
            PointF64 Next() => new(random.Next(-10, 10), random.Next(-10, 10));
            var matrix = new Matrix3x2F64(random.Next(-20, 20), random.Next(-20, 20), random.Next(-20, 20), random.Next(-20, 20), random.Next(-1e4, 1e4), 0);
            var tolerance = Math.ScaleB(1, random.NextInt(16) - 12);
            var path = new PathBuilder().MoveTo(Next()).CubicTo(Next(), Next(), Next()).Build();
            var recorder = new LineRecorder();
            PathFlattener.Flatten(path, matrix, tolerance, ref recorder);
            Assert.IsTrue(CurveVerifier.IsWithin(path.Transform(matrix), recorder.Single, tolerance), $"Round {round}: {path.Points.ToArray()} by {matrix} within {tolerance}");
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ACurveAndItsReverse_HaveTheSamePoints(bool hasView)
    {
        // Two shapes with a common edge would have a gap otherwise.
        var random = new RandomNumbers(4);
        foreach (var size in new double[] { 8, 40, 400, 4000 })
        {
            for (var round = 0; round < 500; round++)
            {
                // Among small whole numbers, equal points are common: a curve that ends at its start, for example.
                PointF64 Next() => round % 3 == 0 ? new(random.NextInt(5) * size / 4, random.NextInt(5) * size / 4) : new(random.Next(0, size), random.Next(0, size));
                PointF64 p0 = Next(), p1 = Next(), p2 = Next(), p3 = Next();
                var (center, half) = (Next(), random.Next(0.05, 0.5) * size);
                var view = hasView ? new RectF64(center.X - half, center.Y - half, center.X + half, center.Y + half) : PathFlattener.Everything;
                Check(new PathBuilder().MoveTo(p0).CubicTo(p1, p2, p3), new PathBuilder().MoveTo(p3).CubicTo(p2, p1, p0), $"Cubic {round} of size {size}");
                Check(new PathBuilder().MoveTo(p0).QuadraticTo(p1, p2), new PathBuilder().MoveTo(p2).QuadraticTo(p1, p0), $"Quadratic {round} of size {size}");
                var (radius, turn, arcSize) = (new SizeF64(random.Next(0.5, 1) * size, random.Next(0.5, 1) * size), random.Next(0, 180), round % 2 == 0 ? ArcSize.Large : ArcSize.Small);
                Check(new PathBuilder().MoveTo(p0).ArcTo(radius, turn, arcSize, SweepDirection.Clockwise, p3), new PathBuilder().MoveTo(p3).ArcTo(radius, turn, arcSize, SweepDirection.Counterclockwise, p0), $"Arc {round} of size {size}");

                void Check(PathBuilder path, PathBuilder reverse, string message)
                {
                    foreach (var tolerance in new[] { 0.2, 0.1, 0.05 })
                    {
                        LineRecorder lines = new(), others = new();
                        PathFlattener.Flatten(path, Matrix3x2F64.Identity, tolerance, view, ref lines);
                        PathFlattener.Flatten(reverse, Matrix3x2F64.Identity, tolerance, view, ref others);
                        PointF64[] expected = lines.Contours.Count == 0 ? [] : lines.Single, actual = others.Contours.Count == 0 ? [] : others.Single;
                        Array.Reverse(actual);
                        Assert.IsTrue(expected.AsSpan().SequenceEqual(actual), $"{message}, tolerance {tolerance}: {string.Join(' ', expected)} and {string.Join(' ', actual)}");
                    }
                }
            }
        }
    }

    [TestMethod]
    public void Lines_AreNearlyAsFewAsPossible()
    {
        // The fewest lines, found by trying: each one goes as far as the verifier allows.
        var random = new RandomNumbers(4);
        foreach (var (size, limit) in new[] { (20, 1.25), (300, 1.15) })
        {
            int count = 0, fewest = 0;
            for (var round = 0; round < 100; round++)
            {
                PointF64 Next() => new(random.Next(0, size), random.Next(0, size));
                var path = (round % 2 == 0 ? new PathBuilder().MoveTo(Next()).QuadraticTo(Next(), Next()) : new PathBuilder().MoveTo(Next()).CubicTo(Next(), Next(), Next())).Build();
                count += Flatten(path, Tolerance).LineCount;
                fewest += GetFewestLines(path, Tolerance);
            }
            Assert.IsTrue(count <= fewest * limit, $"{count} lines for curves of size {size}, where {fewest} are enough");
        }

        // An arc of a circle bends the same everywhere, so equal steps are the best ones.
        var circle = new PathBuilder().AddEllipse(new(0, 0, 200, 200)).Build();
        var best = Math.Ceiling(Math.PI / 4 / (2 * Math.Acos(1 - Tolerance / 100)));
        Assert.AreEqual(8 * best, Flatten(circle, Tolerance).LineCount);

        // What is straight is one line, also if the speed along it is not even. Many programs write lines as curves with such control points.
        Assert.AreEqual(1, Flatten(new PathBuilder().MoveTo(new(0, 0)).CubicTo(new(10, 10), new(20, 20), new(1000, 1000)).Build(), Tolerance).LineCount);
        Assert.AreEqual(1, Flatten(new PathBuilder().MoveTo(new(3, 7)).CubicTo(new(3, 7), new(900, 400), new(900, 400)).Build(), Tolerance).LineCount);
        Assert.AreEqual(1, Flatten(new PathBuilder().MoveTo(new(3, 7)).QuadraticTo(new(3, 7), new(900, 400)).Build(), Tolerance).LineCount);
    }

    [TestMethod]
    public void Contours_AreGivenOneByOne()
    {
        var path = new PathBuilder().MoveTo(new(1, 1)).LineTo(new(2, 1)).CubicTo(new(3, 1), new(3, 1), new(3, 5)).LineTo(new(0, 5)).Close()
            .LineTo(new(7, 7)).MoveTo(new(8, 8)).Close().MoveTo(new(9, 9)).LinesTo(new(10, 10), new(11, 9)).Build();
        var recorder = Flatten(path, Tolerance);
        Assert.AreEqual(3, recorder.Contours.Count, "The contour with nothing but its end has no lines");
        Assert.IsTrue(recorder.Contours[0].IsClosed);
        Assert.AreEqual(new PointF64(1, 1), recorder.Contours[0].Points[0]);
        Assert.AreEqual(new PointF64(2, 1), recorder.Contours[0].Points[1]);
        CollectionAssert.Contains(recorder.Contours[0].Points, new PointF64(3, 5));
        Assert.AreEqual(new PointF64(0, 5), recorder.Contours[0].Points[^1]);
        Assert.IsFalse(recorder.Contours[1].IsClosed);
        CollectionAssert.AreEqual(new PointF64[] { new(1, 1), new(7, 7) }, recorder.Contours[1].Points);
        Assert.IsFalse(recorder.Contours[2].IsClosed);
        CollectionAssert.AreEqual(new PointF64[] { new(9, 9), new(10, 10), new(11, 9) }, recorder.Contours[2].Points);
        Assert.AreEqual(0, Flatten(GeometryPath.Empty, Tolerance).Contours.Count);
    }

    [TestMethod]
    public void LongPaths_ComeInSeveralCalls()
    {
        // More points than the buffer has, with curves in between, at every distance from its end.
        var random = new RandomNumbers(5);
        for (var round = 0; round < 100; round++)
        {
            var builder = new PathBuilder().MoveTo(new(0, 0));
            for (var i = 0; i < 10; i++)
            {
                var points = Enumerable.Range(0, random.NextInt(300)).Select(_ => new PointF64(random.Next(0, 100), random.Next(0, 100))).ToArray();
                builder.LinesTo(points).CubicTo(new(random.Next(0, 9999), 0), new(5, 5), new(9, random.Next(0, 999)));
            }
            var path = builder.Build();
            Check(path, Flatten(path, Tolerance), 1, $"Round {round}");
        }
    }

    [TestMethod]
    public void ABuilder_GivesTheSameLinesAsItsPath()
    {
        var builder = new PathBuilder().AddEllipse(new(0, 0, 50, 70)).AddRoundedRect(new(new(0, 0, 10, 20), 5)).MoveTo(new(1, 1)).QuadraticTo(new(70, 3), new(4, 50)).MoveTo(new(3, 3));
        var matrix = Matrix3x2F64.CreateRotation(1);
        LineRecorder expected = new(), actual = new();
        PathFlattener.Flatten(builder.Build(), matrix, Tolerance, ref expected);
        PathFlattener.Flatten(builder, matrix, Tolerance, ref actual);
        AssertEqual(expected, actual);

        // A builder is a sink too: the lines of these lines are the same.
        var result = new PathBuilder();
        PathFlattener.Flatten(builder, matrix, Tolerance, ref result);
        AssertEqual(expected, Flatten(result.Build(), Tolerance));
    }

    [TestMethod]
    public void ALastMove_DoesNotChangeTheDrawing()
    {
        var builder = new PathBuilder().MoveTo(default).LineTo(new(10, 0)).MoveTo(new(double.NaN, 0));
        LineRecorder lines = new(), stroke = new();
        PathFlattener.Flatten(builder, Matrix3x2F64.Identity, Tolerance, ref lines);
        PathStroker.Stroke(builder, new Stroke(2), Matrix3x2F64.Identity, Tolerance, ref stroke);
        AssertEqual(Flatten(builder.Build(), Tolerance), lines);
        Assert.AreEqual(1, stroke.Contours.Count);
    }

    [TestMethod]
    [DataRow(1e-200)]
    [DataRow(1e-100)]
    [DataRow(1e100)]
    [DataRow(1e200)]
    [DataRow(1e307)]
    public void Tolerance_ScalesWithTheCurve(double scale)
    {
        var path = new PathBuilder().MoveTo(default).QuadraticTo(new(5, 10), new(10, 0)).CubicTo(new(10, -5), new(15, -5), new(15, 0)).Build();
        var scaled = path.Transform(Matrix3x2F64.CreateScale(scale));
        var lines = Flatten(scaled, Tolerance * scale).Single;
        Matrix3x2F64.CreateScale(1 / scale).Transform(lines, lines);
        Assert.IsTrue(CurveVerifier.IsWithin(path, lines, Tolerance));
    }

    [TestMethod]
    public void AView_ShowsTheSame()
    {
        var random = new RandomNumbers(6);
        int count = 0, countInView = 0;
        for (var round = 0; round < 60; round++)
        {
            PointF64 Next() => new(random.Next(-3000, 3000), random.Next(-3000, 3000));
            var builder = new PathBuilder().MoveTo(Next());
            for (var i = 0; i < 4; i++)
            {
                _ = i % 2 == 0 ? builder.QuadraticTo(Next(), Next()) : builder.CubicTo(Next(), Next(), Next());
            }
            var path = builder.Close().Build();
            var view = new RectF64(0, 0, 40, 30);
            LineRecorder all = Flatten(path, Tolerance), some = new();
            PathFlattener.Flatten(path, Matrix3x2F64.Identity, Tolerance, view, ref some);
            count += all.LineCount;
            countInView += some.LineCount;

            // What is one line in the view is outside of it. The rest are the same lines.
            foreach (var fillRule in Enum.GetValues<FillRule>())
            {
                var (difference, pixel) = all.ToRasterizer().Rasterize(new(0, 0, 40, 30), fillRule).FindLargestDifference(some.ToRasterizer().Rasterize(new(0, 0, 40, 30), fillRule));
                Assert.IsTrue(difference <= 1e-9, $"Round {round}, {fillRule}: {difference} at {pixel}");
            }
        }

        // The view is small, but a piece with up to 128 steps has all of its lines, wherever it is seen.
        Assert.IsTrue(countInView < count / 2, $"{countInView} of {count} lines");
    }

    [TestMethod]
    public void AView_MovesNoPoint()
    {
        // The edge of a shape that scrolls would move otherwise.
        var random = new RandomNumbers(8);
        foreach (var (size, rounds) in new[] { (40.0, 500), (400, 500), (4000, 500), (40_000, 100), (1e7, 10) })
        {
            for (var round = 0; round < rounds; round++)
            {
                PointF64 Next() => new(random.Next(0, size), random.Next(0, size));
                PointF64 p0 = Next(), p1 = Next(), p2 = Next(), p3 = Next();
                var (corner, width, height) = (Next(), random.Next(0.001, 1) * size, random.Next(0.001, 1) * size);
                var view = new RectF64(corner.X - width / 2, corner.Y - height / 2, corner.X + width / 2, corner.Y + height / 2);
                var radius = new SizeF64(random.Next(0.5, 1) * size, random.Next(0.5, 1) * size);
                Check(new PathBuilder().MoveTo(p0).CubicTo(p1, p2, p3), $"Cubic {round} of size {size}");
                Check(new PathBuilder().MoveTo(p0).QuadraticTo(p1, p2), $"Quadratic {round} of size {size}");
                Check(new PathBuilder().MoveTo(p0).ArcTo(radius, random.Next(0, 180), round % 2 == 0 ? ArcSize.Large : ArcSize.Small, SweepDirection.Clockwise, p3), $"Arc {round} of size {size}");

                void Check(PathBuilder path, string message)
                {
                    LineRecorder all = new(), some = new();
                    PathFlattener.Flatten(path, Matrix3x2F64.Identity, Tolerance, ref all);
                    PathFlattener.Flatten(path, Matrix3x2F64.Identity, Tolerance, view, ref some);

                    // The view leaves out points that are outside of it, and adds none.
                    var (points, next) = (some.Single, 0);
                    foreach (var point in all.Single)
                    {
                        if (next < points.Length && points[next] == point)
                        {
                            next++;
                        }
                        else
                        {
                            Assert.IsFalse(point.X > view.Left && point.X < view.Right && point.Y > view.Top && point.Y < view.Bottom, $"{message}: {point} is missing in {view}");
                        }
                    }
                    Assert.AreEqual(points.Length, next, $"{message}: a point is only there in {view}");
                }
            }
        }
    }

    [TestMethod]
    public void MovedByWholePixels_HasTheSameLines()
    {
        // Quadratic curves up to 2000 pixels need at most 128 steps. A longer one is divided as a cubic one, which rounds its points. If they have
        // few bits, as here, its lines can end a little earlier or later: up to 0.01 pixels along the curve, and a millionth across it.
        var random = new RandomNumbers(9);
        foreach (var largest in new[] { 40, 400, 4000 })
        {
            for (var round = 0; round < 500; round++)
            {
                var size = round % 2 == 0 ? Math.Min(largest, 2000) : largest;
                PointF64 Next() => new(random.NextInt(size * 1024) / 1024.0, random.NextInt(size * 1024) / 1024.0);
                var path = (round % 2 == 0 ? new PathBuilder().MoveTo(Next()).QuadraticTo(Next(), Next()) : new PathBuilder().MoveTo(Next()).CubicTo(Next(), Next(), Next())).Build();
                var move = new SizeF64(random.NextInt(10_000) - 5000, random.NextInt(10_000) - 5000);
                var view = new RectF64(0, 0, size * 0.4, size * 0.3);
                LineRecorder lines = new(), moved = new();
                PathFlattener.Flatten(path, Matrix3x2F64.Identity, Tolerance, view, ref lines);
                PathFlattener.Flatten(path, Matrix3x2F64.CreateTranslation(move.Width, move.Height), Tolerance, view.Offset(move), ref moved);
                Assert.HasCount(lines.Single.Length, moved.Single);
                for (var i = 0; i < lines.Single.Length; i++)
                {
                    Assert.IsLessThanOrEqualTo(1e-9, PointF64.Distance(lines.Single[i] + move, moved.Single[i]), $"Point {i} of round {round}, size {size}");
                }
            }
        }
    }

    [TestMethod]
    public void AViewOfAHugeCurve_IsExactAndCheap()
    {
        // A circle with a radius of a billion pixels: its top looks like a line. Without the view, it would have 36,000 lines.
        const double radius = 1e9;
        var path = new PathBuilder().AddEllipse(new(500 - radius, 100, 500 + radius, 100 + 2 * radius)).Build();
        var recorder = new LineRecorder();
        PathFlattener.Flatten(path, Matrix3x2F64.Identity, Tolerance, new(0, 0, 1000, 1000), ref recorder);
        Assert.IsTrue(recorder.LineCount < 300, $"{recorder.LineCount} lines");
        var map = recorder.ToRasterizer().Rasterize(new(0, 90, 1000, 110), FillRule.NonZero);
        for (var x = 0; x < 1000; x += 100)
        {
            var covered = 0.0;
            for (var y = 90; y < 110; y++)
            {
                covered += map[x, y];
            }
            Assert.AreEqual(10, covered, Tolerance, $"Column {x}");
        }
    }

    [TestMethod]
    public void Rounding_CannotKeepDividingTheSameCurve()
    {
        // Each midpoint between these two coordinates rounds to the first one.
        const double x = 1L << 50;
        var end = new PointF64(Math.BitIncrement(x), 0);
        var path = new PathBuilder().MoveTo(new(x, 0)).CubicTo(end, end, end).Build();
        var lines = Flatten(path, 1e-8);
        Assert.AreEqual(end, lines.Single[^1]);
        Assert.IsTrue(lines.LineCount <= PathFlattener.MaxLinesPerCurve);
    }

    [TestMethod]
    public void TheView_SharesOneLineBudgetAcrossAllParts()
    {
        const double size = 1e12;
        var path = new PathBuilder().MoveTo(default).CubicTo(new(size / 6, size), new(size / 3, size), new(size / 2, 0)).Build();
        var recorder = new LineRecorder();
        PathFlattener.Flatten(path, Matrix3x2F64.Identity, Tolerance, new(0.01 * size, 0.27 * size, 0.49 * size, 0.76 * size), ref recorder);
        Assert.IsTrue(recorder.LineCount <= PathFlattener.MaxLinesPerCurve, $"{recorder.LineCount} lines");
        Assert.AreEqual(path.Points[^1], recorder.Single[^1]);
    }

    [TestMethod]
    public void HugeCurves_HaveALimit()
    {
        // The largest size that has enough lines, and one that has not.
        foreach (var (size, isExact) in new[] { (2.5e9 * Tolerance, true), (5e10 * Tolerance, false) })
        {
            var path = new PathBuilder().MoveTo(new(0, 0)).CubicTo(new(0, size), new(size, size), new(size, 0)).Build();
            var recorder = Flatten(path, Tolerance);
            Assert.IsTrue(recorder.LineCount is > 10_000 and <= PathFlattener.MaxLinesPerCurve + 512, $"{recorder.LineCount} lines for {size}");
            Assert.AreEqual(isExact, CurveVerifier.IsWithin(path, recorder.Single, Tolerance));
        }

        foreach (var size in new[] { 1e30, 1e140 })
        {
            Assert.IsTrue(Flatten(new PathBuilder().MoveTo(new(0, 0)).CubicTo(new(0, size), new(size, size), new(size, 0)).Build(), Tolerance).LineCount <= PathFlattener.MaxLinesPerCurve + 512);
        }

        // Beyond that, a curve is a line.
        foreach (var size in new[] { 1e160, 1e300, double.MaxValue })
        {
            var path = new PathBuilder().MoveTo(new(-size, 0)).CubicTo(new(-size, size), new(size, size), new(size, 0)).QuadraticTo(new(0, -size), new(-size, 0)).Close().Build();
            CollectionAssert.AreEqual(new PointF64[] { new(-size, 0), new(size, 0), new(-size, 0) }, Flatten(path, Tolerance).Single);
        }
    }

    [TestMethod]
    public void NumbersThatAreNone_GiveNoLines()
    {
        var random = new RandomNumbers(7);
        var empty = 0;
        for (var round = 0; round < 5000; round++)
        {
            PointF64 Next() => new(random.NextAny(), random.NextAny());
            var path = new PathBuilder().MoveTo(Next()).LineTo(Next()).QuadraticTo(Next(), Next()).CubicTo(Next(), Next(), Next()).Build();
            var matrix = random.NextInt(2) == 0 ? Matrix3x2F64.Identity : new(random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny());
            var view = random.NextInt(2) == 0 ? new(new(0, 0), new PointF64(1000, 1000)) : new RectF64(Next(), Next());

            // The recorder refuses points that are not finite. Tiny tolerances make many lines, but not without a limit.
            var recorder = new LineRecorder();
            PathFlattener.Flatten(path, matrix, random.NextInt(8) == 0 ? 1e-9 : 1000, view, ref recorder);
            if (!path.IsFinite || !matrix.TransformBounds(RectF64.FromPoints(path.Points)).IsFinite)
            {
                Assert.AreEqual(0, recorder.Contours.Count);
                empty++;
            }
            else
            {
                Assert.AreEqual(matrix.Transform(path.Points[^1]), recorder.Single[^1]);
            }
        }
        Assert.IsTrue(empty is > 1000 and < 4900);
    }

    [TestMethod]
    public void WrongArguments_AreRefused()
    {
        var recorder = new LineRecorder();
        Assert.ThrowsExactly<ArgumentNullException>(() => PathFlattener.Flatten((GeometryPath)null!, Matrix3x2F64.Identity, 1, ref recorder));
        Assert.ThrowsExactly<ArgumentNullException>(() => PathFlattener.Flatten((PathBuilder)null!, Matrix3x2F64.Identity, 1, ref recorder));
        foreach (var tolerance in new[] { 0, -1, double.NaN, double.PositiveInfinity })
        {
            Assert.AreEqual("tolerance", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PathFlattener.Flatten(GeometryPath.Empty, Matrix3x2F64.Identity, tolerance, ref recorder)).ParamName);
        }
    }

    private struct Counter : ILineSink
    {
        public int Count;

        public readonly void BeginContour(PointF64 start)
        {
        }

        public void AddLines(scoped ReadOnlySpan<PointF64> points) => Count += points.Length;

        public readonly void EndContour(bool isClosed)
        {
        }
    }

    [TestMethod]
    public void Flattening_AllocatesNothing()
    {
        var builder = new PathBuilder().AddEllipse(new(0, 0, 500, 700)).MoveTo(new(0, 0)).CubicTo(new(1e6, 0), new(-1e6, 1e6), new(1e6, 1e6)).QuadraticTo(new(5, 7), new(9, 1));
        var path = builder.Build();
        var before = 0L;
        var counter = new Counter();
        for (var i = 0; i < 2; i++)
        {
            before = GC.GetAllocatedBytesForCurrentThread();
            PathFlattener.Flatten(path, Matrix3x2F64.Identity, Tolerance, ref counter);
            PathFlattener.Flatten(builder, Matrix3x2F64.Identity, Tolerance, new(0, 0, 100, 100), ref counter);
        }
        Assert.AreEqual(before, GC.GetAllocatedBytesForCurrentThread());
        Assert.IsTrue(counter.Count > 1000);
    }

    internal static LineRecorder Flatten(GeometryPath path, double tolerance)
    {
        var recorder = new LineRecorder();
        PathFlattener.Flatten(path, Matrix3x2F64.Identity, tolerance, ref recorder);
        return recorder;
    }

    private static void Check(PathBuilder builder, double tolerance, string message)
    {
        var path = builder.Build();
        var recorder = Flatten(path, tolerance);

        // As many as equal steps need are always enough.
        Check(path, recorder, tolerance, message);
    }

    private static void Check(GeometryPath path, LineRecorder recorder, double tolerance, string message)
    {
        if (!CurveVerifier.IsWithin(path, recorder.Single, tolerance))
        {
            Assert.Fail($"{message}: {CurveVerifier.GetDistance(path, recorder.Single)} for {string.Join(" / ", path.Points.ToArray().Take(8))}");
        }
    }

    private static void AssertEqual(LineRecorder expected, LineRecorder actual)
    {
        Assert.AreEqual(expected.Contours.Count, actual.Contours.Count);
        for (var i = 0; i < expected.Contours.Count; i++)
        {
            CollectionAssert.AreEqual(expected.Contours[i].Points, actual.Contours[i].Points);
            Assert.AreEqual(expected.Contours[i].IsClosed, actual.Contours[i].IsClosed);
        }
    }

    // Each line goes as far as it can.
    private static int GetFewestLines(GeometryPath path, double tolerance)
    {
        var points = path.Points.ToArray();
        var count = 0;
        for (var start = 0.0; start < 1; count++)
        {
            double low = start, high = 1;
            if (!IsLine(start, 1))
            {
                for (var i = 0; i < 20; i++)
                {
                    var middle = (low + high) * 0.5;
                    (low, high) = IsLine(start, middle) ? (middle, high) : (low, middle);
                }
                start = low;
            }
            else
            {
                start = 1;
            }
        }
        return count;

        bool IsLine(double from, double to)
        {
            var part = GetPart(points, from, to);
            var builder = new PathBuilder().MoveTo(part[0]);
            _ = part.Length == 3 ? builder.QuadraticTo(part[1], part[2]) : builder.CubicTo(part[1], part[2], part[3]);
            return CurveVerifier.IsWithin(builder.Build(), [part[0], part[^1]], tolerance);
        }
    }

    // The control points of a part of a curve: the values of its blossom.
    private static PointF64[] GetPart(PointF64[] points, double from, double to)
    {
        var degree = points.Length - 1;
        return [.. Enumerable.Range(0, degree + 1).Select(i =>
        {
            var values = points.ToArray();
            for (var level = 0; level < degree; level++)
            {
                for (var j = 0; j < degree - level; j++)
                {
                    values[j] = PointF64.Lerp(values[j], values[j + 1], level < i ? to : from);
                }
            }
            return values[0];
        })];
    }
}
