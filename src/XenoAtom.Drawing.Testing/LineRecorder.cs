namespace XenoAtom.Drawing.Testing;

/// <summary>Keeps the lines of a path for a test, and complains when a call breaks the rules of a sink.</summary>
public sealed class LineRecorder : ILineSink
{
    private List<PointF64>? _contour;

    /// <summary>Gets the points of each contour, with its start, and whether it is closed.</summary>
    public List<(PointF64[] Points, bool IsClosed)> Contours { get; } = [];

    /// <summary>Gets the number of lines of all contours, without the ones that close them.</summary>
    public int LineCount => Contours.Sum(contour => contour.Points.Length - 1);

    /// <summary>Gets the points of the only contour.</summary>
    public PointF64[] Single => Contours.Single().Points;

    /// <inheritdoc />
    public void BeginContour(PointF64 start)
    {
        Check(_contour is null, "A contour begins in another one.");
        Check(start.IsFinite, "A point is not finite.");
        _contour = [start];
    }

    /// <inheritdoc />
    public void AddLines(scoped ReadOnlySpan<PointF64> points)
    {
        Check(_contour is not null, "A line is outside of a contour.");
        Check(!points.IsEmpty, "There are no lines.");
        foreach (var point in points)
        {
            Check(point.IsFinite, "A point is not finite.");
            _contour!.Add(point);
        }
    }

    /// <inheritdoc />
    public void EndContour(bool isClosed)
    {
        Check(_contour is { Count: > 1 }, "A contour has no lines.");
        Contours.Add(([.. _contour!], isClosed));
        _contour = null;
    }

    /// <summary>Gives the lines to the reference. All contours are closed, as for a fill.</summary>
    public ReferenceRasterizer ToRasterizer()
    {
        Check(_contour is null, "The last contour did not end.");
        var rasterizer = new ReferenceRasterizer();
        foreach (var (points, _) in Contours)
        {
            rasterizer.AddContour(points);
        }
        return rasterizer;
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
