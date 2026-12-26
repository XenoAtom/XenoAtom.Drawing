using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

namespace Gallery.Pages;

/// <summary>Paths from lines, curves, arcs and the text of SVG, and arrows and a text along a path.</summary>
internal sealed class PathsPage : Page
{
    private static readonly Color[] s_colors = [Colors.MediumSlateBlue, Colors.DodgerBlue, Colors.LightSeaGreen, Colors.Orange, Colors.Tomato];

    private readonly GeometryPath _star = CreatePentagram(radius: 62);
    private readonly GeometryPath[] _slices = CreateSlices([0.32, 0.24, 0.18, 0.15, 0.11], innerRadius: 34, outerRadius: 62);
    private readonly GeometryPath _icon = GeometryPath.Parse("M12 21.4 10.6 20C5.4 15.4 2 12.3 2 8.5 2 5.4 4.4 3 7.5 3c1.7 0 3.4.8 4.5 2.1C13.1 3.8 14.8 3 16.5 3 19.6 3 22 5.4 22 8.5c0 3.8-3.4 6.9-8.6 11.5z");
    private readonly GeometryPath _road = new PathBuilder().MoveTo(new(60, 400)).CubicTo(new(210, 190), new(300, 560), new(430, 370)).CubicTo(new(520, 240), new(640, 270), new(740, 400)).Build();
    private readonly GeometryPath _arrow = new PathBuilder().AddPolygon(new(11, 0), new(-7, -8), new(-3, 0), new(-7, 8)).Build();
    private readonly Matrix3x2F64[] _places;
    private readonly GlyphRun _text;

    private readonly Picture _captions = Captions.Create("Paths",
        ("FillRule.NonZero", 110, 220), ("FillRule.EvenOdd", 280, 220), ("ArcAround", 470, 220), ("GeometryPath.Parse", 670, 220),
        ("PathMeasure gives the places and the directions along a curve", 400, 458));

    public PathsPage()
    {
        // An arrow every 40 units, turned to where the path goes
        var measure = new PathMeasure(_road);
        _places = new Matrix3x2F64[(int)(measure.Length / 40)];
        for (var i = 0; i < _places.Length; i++)
        {
            measure.TryGetPoint(20 + i * 40, out var point, out var direction);
            _places[i] = Matrix3x2F64.CreateRotation(Math.Atan2(direction.Height, direction.Width)) * Matrix3x2F64.CreateTranslation(point.X, point.Y);
        }

        // A run with the same glyphs, which stand 22 units above the top of the hill
        using var builder = new TextLayoutBuilder(Fonts.Fallback);
        var line = builder.Append("Each glyph has its own rotation", new TextStyle(Fonts.GetSans(17, 600))).Build().Runs[0].Glyphs!;
        var (positions, rotations) = (new PointF64[line.Count], new GlyphRotation[line.Count]);
        for (var i = 0; i < line.Count; i++)
        {
            measure.TryGetPoint(515 - line.Bounds.Width / 2 + line.Positions[i].X, out var point, out var direction);
            positions[i] = point + new SizeF64(direction.Height, -direction.Width) * 22;
            rotations[i] = GlyphRotation.FromDirection(direction);
        }
        _text = new GlyphRun(line.Source, line.Size, line.Glyphs, positions, rotations);
    }

    public override void Draw(PictureRecorder recorder, double seconds)
    {
        recorder.Draw(_captions);

        // A path that crosses itself: what is inside depends on the rule
        recorder.Fill(_star, FillRule.NonZero, Colors.MediumSlateBlue, Matrix3x2F64.CreateTranslation(110, 144));
        recorder.Fill(_star, FillRule.EvenOdd, Colors.MediumSlateBlue, Matrix3x2F64.CreateTranslation(280, 144));

        for (var i = 0; i < _slices.Length; i++)
        {
            recorder.Fill(_slices[i], s_colors[i], Matrix3x2F64.CreateTranslation(470, 144));
        }

        // An icon of 24 × 24 units, five times as large
        recorder.Fill(_icon, Colors.Crimson, Matrix3x2F64.CreateScale(5) * Matrix3x2F64.CreateTranslation(610, 84));

        recorder.Stroke(_road, new Stroke(30) { Cap = LineCap.Round }, Color.Parse("#dfe3f0"));
        foreach (ref readonly var place in _places.AsSpan())
        {
            recorder.Fill(_arrow, Colors.DodgerBlue, place);
        }
        recorder.DrawGlyphs(_text, Color.Parse("#1f2937"));
    }

    private static GeometryPath CreatePentagram(double radius)
    {
        Span<PointF64> points = stackalloc PointF64[5];
        for (var i = 0; i < points.Length; i++)
        {
            var (sin, cos) = Math.SinCos(i * 2 * Math.Tau / 5); // To the corner after the next one
            points[i] = new(sin * radius, -cos * radius);
        }
        return new PathBuilder().AddPolygon(points).Build();
    }

    private static GeometryPath[] CreateSlices(ReadOnlySpan<double> shares, double innerRadius, double outerRadius)
    {
        const double Gap = 0.05;
        var slices = new GeometryPath[shares.Length];
        var angle = -Math.PI / 2;
        for (var i = 0; i < shares.Length; i++)
        {
            var sweep = shares[i] * Math.Tau;
            slices[i] = new PathBuilder()
                .ArcAround(PointF64.Zero, outerRadius, angle + Gap / 2, sweep - Gap)
                .ArcAround(PointF64.Zero, innerRadius, angle + sweep - Gap, Gap * 1.5 - sweep)
                .Close()
                .Build();
            angle += sweep;
        }
        return slices;
    }
}
