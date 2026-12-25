namespace XenoAtom.Drawing.MachineCode;

/// <summary>
/// Does everything that the library can do with paths, so that the JIT compiles the methods that are not inlined. The numbers do not matter.
/// </summary>
internal static class PathWork
{
    public static void Run()
    {
        // Lines, both kinds of curves, a long curve, corners, a cusp, a tight bend, and an open and a closed contour.
        var path = new PathBuilder()
            .MoveTo(new(0, 0)).LineTo(new(50, 0)).LineTo(new(50, 30)).QuadraticTo(new(80, 30), new(80, 60)).CubicTo(new(80, 90), new(20, 90), new(20, 60)).Close()
            .MoveTo(new(0, 0)).CubicTo(new(100, 100), new(0, 100), new(100, 0)).CubicTo(new(3000, 0), new(3000, 9000), new(0, 9000)).QuadraticTo(new(1, 9000), new(0, 9001))
            .Build();
        var view = new RectF64(10, 10, 60, 70);
        Matrix3x2F64[] matrices = [Matrix3x2F64.Identity, Matrix3x2F64.CreateScale(2, 1), Matrix3x2F64.CreateRotation(1)];
        Stroke[] strokes =
        [
            new(4), new(40) { Join = LineJoin.Round, Cap = LineCap.Round }, new(4) { Join = LineJoin.Bevel, Cap = LineCap.Square },
            new(4) { Dashes = [12, 6] }, new(4) { Dashes = [5], DashOffset = -2, Cap = LineCap.Round },
        ];
        var sink = new Sink();
        foreach (var matrix in matrices)
        {
            PathFlattener.Flatten(path, matrix, PathFlattener.DefaultTolerance, ref sink);
            PathFlattener.Flatten(path, matrix, PathFlattener.DefaultTolerance, view, ref sink);
            foreach (var stroke in strokes)
            {
                PathStroker.Stroke(path, stroke, matrix, PathFlattener.DefaultTolerance, ref sink);
                PathStroker.Stroke(path, stroke, matrix, PathFlattener.DefaultTolerance, view, ref sink);
            }
        }

        var measure = new PathMeasure(path);
        for (var i = 0; i < 100; i++)
        {
            var point = new PointF64(i, i * 0.7);
            sink.Sum += path.Contains(point, FillRule.NonZero) ? 1 : 0;
            sink.Sum += path.StrokeContains(point, strokes[0]) ? 1 : 0;
            sink.Sum += measure.TryGetPoint(measure.Length * i / 100, out point, out _) ? point.X : 0;
        }
        sink.Sum += GeometryPath.Parse(path.ToSvgString()).Points.Length;
        sink.Sum += GeometryPath.Parse("m1 2h3v4s1 2 3 4t5 6a10 5 30 0 1 7 8zl1-2").Points.Length;
        if (double.IsNaN(sink.Sum))
        {
            throw new InvalidOperationException("The paths are finite.");
        }
    }

    private struct Sink : ILineSink
    {
        public double Sum;

        public void BeginContour(PointF64 start) => Sum += start.X;

        public void AddLines(scoped ReadOnlySpan<PointF64> points) => Sum += points[^1].X;

        public void EndContour(bool isClosed) => Sum += isClosed ? 1 : 0;
    }
}
