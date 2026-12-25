namespace XenoAtom.Drawing.Benchmarks;

/// <summary>Shapes that become tiles.</summary>
internal static class TileShapes
{
    /// <summary>The shapes of the mix. With a single kind of path, the profile of the JIT hides the cost of the code for the other kinds.</summary>
    public static readonly string[] Mix = ["Star48", "Circle", "DashesInPart", "Text32", "Star768", "PolylineInPart"];

    /// <summary>Creates a shape, and the pixels that somebody sees.</summary>
    /// <param name="name">A star with its size, a name of <see cref="PathData"/>, or <c>Dashes</c>. At the end, <c>InPart</c> gives a small view.</param>
    public static (GeometryPath Path, Stroke? Stroke, Rect32 View) Create(string name) => (
        name.StartsWith("Star", StringComparison.Ordinal) ? CreateStar(name) : PathData.Create(name.Replace("InPart", "").Replace("Dashes", "Polyline")),
        name.StartsWith("Dashes", StringComparison.Ordinal) ? new Stroke(3) { Dashes = [12, 6] } : null,
        name.EndsWith("InPart", StringComparison.Ordinal) ? new(9000, 0, 11000, 1000) : new(0, -2000, 30000, 3000));

    // 48 lines around a center.
    private static GeometryPath CreateStar(string name)
    {
        var radius = int.Parse(name.AsSpan(4), System.Globalization.CultureInfo.InvariantCulture) / 2.0 - 1;
        var points = new PointF64[48];
        for (var i = 0; i < points.Length; i++)
        {
            var (sin, cos) = Math.SinCos(i * Math.Tau / points.Length);
            var distance = i % 2 == 0 ? radius : radius * 0.6;
            points[i] = new(radius + 1.3 + cos * distance, radius + 1.7 + sin * distance);
        }
        return new PathBuilder().AddPolygon(points).Build();
    }
}
