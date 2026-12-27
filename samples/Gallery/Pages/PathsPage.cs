using XenoAtom.Drawing;

namespace Gallery.Pages;

/// <summary>Paths from lines, curves, arcs and the text of SVG.</summary>
internal sealed class PathsPage : Page
{
    private static readonly PointF64[] s_crown = [new(-54, 34), new(-62, -26), new(-30, 0), new(0, -50), new(30, 0), new(62, -26), new(54, 34)];
    private static readonly Color[] s_colors = [Palette.Indigo, Palette.Sky, Palette.Teal, Palette.Amber, Palette.Coral];

    private readonly GeometryPath _crown = new PathBuilder()
        .MoveTo(s_crown[0]).LineTo(s_crown[1]).LineTo(s_crown[2]).LineTo(s_crown[3]).LineTo(s_crown[4]).LineTo(s_crown[5]).LineTo(s_crown[6]).Close()
        .Build();
    private readonly GeometryPath _quadratic = new PathBuilder().MoveTo(new(-60, 38)).QuadraticTo(new(0, -76), new(60, 38)).Build();
    private readonly GeometryPath _cubic = new PathBuilder().MoveTo(new(-62, 34)).CubicTo(new(-24, -62), new(30, 66), new(62, -34)).Build();
    private readonly GeometryPath[] _arcs = new GeometryPath[4];
    private readonly GeometryPath[] _slices = CreateSlices([0.32, 0.24, 0.18, 0.15, 0.11], innerRadius: 34, outerRadius: 62);
    private readonly GeometryPath _star = CreatePentagram(radius: 64);

    // In a square of 24 units, as icons are drawn for the web
    private readonly GeometryPath[] _icons =
    [
        GeometryPath.Parse("M12 21C5 15.5 2 12 2 8.2A5.2 5.2 0 0 1 12 6A5.2 5.2 0 0 1 22 8.2C22 12 19 15.5 12 21Z"),
        GeometryPath.Parse("M12 2l3 6.6 7.2.8-5.4 4.8 1.6 7.1L12 17.6l-6.4 3.7 1.6-7.1L1.8 9.4 9 8.6z"),
        GeometryPath.Parse("M3 11.5 12 4l9 7.5V20a1 1 0 0 1-1 1h-5.5v-6h-5v6H4a1 1 0 0 1-1-1z"),
        GeometryPath.Parse("M7 19a5 5 0 0 1-.6-10A6.5 6.5 0 0 1 18.8 10 4.5 4.5 0 0 1 18.5 19z"),
        GeometryPath.Parse("M13.5 1.5 4 14h6.5L9 22.5 20 9.5h-7z"),
        GeometryPath.Parse("M12 2a7 7 0 0 0-7 7c0 5 7 13 7 13s7-8 7-13a7 7 0 0 0-7-7zM12 6.2a2.8 2.8 0 1 1 0 5.6 2.8 2.8 0 1 1 0-5.6z"),
        GeometryPath.Parse("M8 5.5v11a3.2 3.2 0 1 0 2 3V9l9-2v7.5a3.2 3.2 0 1 0 2 3V3z"),
        GeometryPath.Parse("M20.5 14.2A9 9 0 1 1 9.8 3.5a7 7 0 0 0 10.7 10.7z"),
        GeometryPath.Parse("M12 2.5a6 6 0 0 0-6 6V14l-2 3.5h16L18 14V8.5a6 6 0 0 0-6-6zM9.5 19a2.5 2.5 0 0 0 5 0z"),
    ];

    private readonly Picture _captions = Captions.Create("Paths", "Lines, curves and arcs, one after the other, or from the text of SVG",
        ("`LineTo`", 118, 246), ("`QuadraticTo`: one control", 306, 246), ("`CubicTo`: two of them", 494, 246), ("`ArcTo`: one of four arcs", 682, 246),
        ("`ArcAround`", 118, 446), ("`FillRule.NonZero`", 306, 446), ("`FillRule.EvenOdd`", 494, 446), ("`GeometryPath.Parse`", 682, 446));

    public PathsPage()
    {
        // Four arcs of the same ellipse go from one point to another: a long or a short one, clockwise or not
        for (var i = 0; i < _arcs.Length; i++)
        {
            _arcs[i] = new PathBuilder().MoveTo(new(-26, 14)).ArcTo(new SizeF64(46, 30), -0.35, i / 2 == 0 ? ArcSize.Large : ArcSize.Small, i % 2 == 0 ? SweepDirection.Clockwise : SweepDirection.Counterclockwise, new(26, -14)).Build();
        }
    }

    public override void Draw(PictureRecorder recorder, double seconds)
    {
        for (var i = 0; i < 8; i++)
        {
            DrawCard(recorder, RectF64.FromSize(32 + i % 4 * 188, 84 + i / 4 * 200, 172, 186));
        }
        recorder.Draw(_captions);

        var place = Matrix3x2F64.CreateTranslation(118, 168);
        recorder.Fill(_crown, Palette.Amber, place);
        recorder.Stroke(_crown, new Stroke(3) { Join = LineJoin.Round }, Color.Parse("#d9861a"), place);
        foreach (var point in s_crown)
        {
            DrawPoint(recorder, point, Color.Parse("#d9861a"), place);
        }

        // The controls pull the curve to them
        place = Matrix3x2F64.CreateTranslation(306, 174);
        recorder.StrokeLine(new(-60, 38), new(0, -76), new Stroke(1), Palette.Muted, place);
        recorder.StrokeLine(new(60, 38), new(0, -76), new Stroke(1), Palette.Muted, place);
        recorder.Stroke(_quadratic, new Stroke(6) { Cap = LineCap.Round }, Palette.Coral, place);
        DrawPoint(recorder, new(0, -76), Palette.Muted, place);
        DrawPoint(recorder, new(-60, 38), Palette.Coral, place);
        DrawPoint(recorder, new(60, 38), Palette.Coral, place);

        place = Matrix3x2F64.CreateTranslation(494, 160);
        recorder.StrokeLine(new(-62, 34), new(-24, -62), new Stroke(1), Palette.Muted, place);
        recorder.StrokeLine(new(62, -34), new(30, 66), new Stroke(1), Palette.Muted, place);
        recorder.Stroke(_cubic, new Stroke(6) { Cap = LineCap.Round }, Palette.Indigo, place);
        DrawPoint(recorder, new(-24, -62), Palette.Muted, place);
        DrawPoint(recorder, new(30, 66), Palette.Muted, place);
        DrawPoint(recorder, new(-62, 34), Palette.Indigo, place);
        DrawPoint(recorder, new(62, -34), Palette.Indigo, place);

        place = Matrix3x2F64.CreateTranslation(682, 160);
        for (var i = 0; i < _arcs.Length; i++)
        {
            recorder.Stroke(_arcs[i], new Stroke(4) { Cap = LineCap.Round }, s_colors[i], place);
        }
        DrawPoint(recorder, new(-26, 14), Palette.Ink, place);
        DrawPoint(recorder, new(26, -14), Palette.Ink, place);

        for (var i = 0; i < _slices.Length; i++)
        {
            recorder.Fill(_slices[i], s_colors[i], Matrix3x2F64.CreateTranslation(118, 362));
        }

        // A path that crosses itself: what is inside depends on the rule
        recorder.Fill(_star, FillRule.NonZero, Palette.Pink, Matrix3x2F64.CreateTranslation(306, 366));
        recorder.Fill(_star, FillRule.EvenOdd, Palette.Pink, Matrix3x2F64.CreateTranslation(494, 366));

        for (var i = 0; i < _icons.Length; i++)
        {
            recorder.Fill(_icons[i], s_colors[i % 5], Matrix3x2F64.CreateScale(1.25) * Matrix3x2F64.CreateTranslation(620 + i % 3 * 47, 300 + i / 3 * 46));
        }
    }

    private static void DrawPoint(PictureRecorder recorder, PointF64 point, Color color, in Matrix3x2F64 place)
    {
        recorder.FillEllipse(GetCircle(point, 4), Colors.White, place);
        recorder.StrokeEllipse(GetCircle(point, 4), new Stroke(2), color, place);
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
