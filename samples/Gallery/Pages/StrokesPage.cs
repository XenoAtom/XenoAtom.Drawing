using XenoAtom.Drawing;

namespace Gallery.Pages;

/// <summary>The ends, the corners, the widths and the dashes of lines.</summary>
internal sealed class StrokesPage : Page
{
    private static readonly LineCap[] s_caps = [LineCap.Butt, LineCap.Round, LineCap.Square];
    private static readonly LineJoin[] s_joins = [LineJoin.Miter, LineJoin.Round, LineJoin.Bevel];

    // A dash, a gap, a dash, a gap... A dash without a length is a dot with round caps
    private readonly Stroke[] _dashes =
    [
        new(3) { Dashes = [12, 7] },
        new(6) { Dashes = [0, 12], Cap = LineCap.Round },
        new(3) { Dashes = [22, 6, 3, 6] },
        new(7) { Dashes = [16, 13], Cap = LineCap.Round },
        new(14) { Dashes = [2, 4] },
    ];

    private readonly GeometryPath _corner = new PathBuilder().MoveTo(new(-46, 15)).LinesTo(new(0, -15), new(46, 15)).Build();
    private readonly GeometryPath _star = CreateStar(points: 7, innerRadius: 17, outerRadius: 34);
    private readonly GeometryPath _spiral = CreateSpiral();
    private readonly SweepGradient _rainbow = new(PointF64.Zero, Palette.Hues);
    private readonly GeometryPath _patch = GeometryPath.Parse("M0 52C-76 6-58-52-27-52C-11-52-4-42 0-32C4-42 11-52 27-52C58-52 76 6 0 52Z");
    private readonly Stroke _stitches;
    private readonly GeometryPath _gauge = new PathBuilder().ArcAround(PointF64.Zero, 52, 0.8 * Math.PI, 1.4 * Math.PI).Build();
    private readonly Stroke _ticks = new(14) { Dashes = [1.2, 3.3] };
    private readonly LinearGradient _gaugePaint = new(new(-50, 0), new(50, 0), [new(0, Palette.Teal), new(0.6, Palette.Amber), new(1, Palette.Coral)]);

    private readonly Picture _captions = Captions.Create("Strokes and dashes", "How a line begins and ends, turns and stops, in any width and with any paint",
        ("`Butt`, `Round`, `Square`", 118, 246), ("`Miter`, `Round`, `Bevel`", 306, 246), ("`MiterLimit` 10 and 2", 494, 246), ("`Width` from 0.25 to 5", 682, 246),
        ("`Dashes`", 118, 446), ("`Dashes` along a curve", 306, 446), ("short dashes, wide lines", 494, 446), ("a gradient as its paint", 682, 446));

    public StrokesPage()
    {
        // The stitches close without a gap, because their distance is a part of the length
        var seam = new PathMeasure(_patch).Length / 40;
        _stitches = new Stroke(2.6) { Dashes = [seam * 0.55, seam * 0.45], Cap = LineCap.Round };
    }

    public override void Draw(PictureRecorder recorder, double seconds)
    {
        for (var i = 0; i < 8; i++)
        {
            DrawCard(recorder, RectF64.FromSize(32 + i % 4 * 188, 84 + i / 4 * 200, 172, 186));
        }
        recorder.Draw(_captions);

        for (var i = 0; i < 3; i++)
        {
            // The white line is what the thick one was made from
            PointF64 from = new(70, 118 + i * 45), to = new(166, 118 + i * 45);
            recorder.StrokeLine(from, to, new Stroke(26) { Cap = s_caps[i] }, Palette.Indigo);
            recorder.StrokeLine(from, to, new Stroke(1.5), Colors.White);
            recorder.FillEllipse(GetCircle(from, 3.5), Palette.Amber);
            recorder.FillEllipse(GetCircle(to, 3.5), Palette.Amber);

            var place = Matrix3x2F64.CreateTranslation(306, 122 + i * 43);
            recorder.Stroke(_corner, new Stroke(20) { Join = s_joins[i] }, Palette.Sky, place);
            recorder.Stroke(_corner, new Stroke(1.5), Colors.White, place);
        }

        // A sharp corner gets a tip, if it is not longer than the limit
        recorder.Stroke(_star, new Stroke(8) { MiterLimit = 10 }, Palette.Coral, Matrix3x2F64.CreateScale(0.88) * Matrix3x2F64.CreateTranslation(464, 146));
        recorder.Stroke(_star, new Stroke(8) { MiterLimit = 2 }, Palette.Coral, Matrix3x2F64.CreateScale(0.88) * Matrix3x2F64.CreateTranslation(530, 200));

        for (var i = 0; i < 20; i++)
        {
            var angle = -Math.PI + i * Math.PI / 19;
            var (sin, cos) = Math.SinCos(angle);
            PointF64 center = new(682, 214);
            recorder.StrokeLine(new(center.X + cos * 22, center.Y + sin * 22), new(center.X + cos * 76, center.Y + sin * 76 * 1.35), new Stroke(0.25 + i * 0.25), Palette.Ink);
        }

        for (var i = 0; i < _dashes.Length; i++)
        {
            recorder.StrokeLine(new(54, 310 + i * 28), new(182, 310 + i * 28), _dashes[i], Palette.Teal);
        }

        // A patch of leather with a seam
        var patch = Matrix3x2F64.CreateScale(1.22) * Matrix3x2F64.CreateTranslation(306, 366);
        recorder.Fill(_patch, Color.Parse("#c9573f"), patch);
        recorder.Stroke(_patch, _stitches, Color.Parse("#ffe2bd"), Matrix3x2F64.CreateScale(1.02) * Matrix3x2F64.CreateTranslation(306, 367));

        // The scale of an instrument is one line with a width of 14, and dashes of 1.2
        var gauge = Matrix3x2F64.CreateScale(1.12) * Matrix3x2F64.CreateTranslation(494, 380);
        recorder.Stroke(_gauge, _ticks, _gaugePaint, gauge);
        recorder.Stroke(_gauge, new Stroke(2), _gaugePaint, Matrix3x2F64.CreateScale(1.32) * Matrix3x2F64.CreateTranslation(494, 380));
        recorder.StrokeLine(new(0, 0), new(27, -25), new Stroke(4) { Cap = LineCap.Round }, Palette.Ink, gauge);
        recorder.FillEllipse(GetCircle(PointF64.Zero, 6), Palette.Ink, gauge);

        recorder.Stroke(_spiral, new Stroke(7) { Cap = LineCap.Round }, _rainbow, Matrix3x2F64.CreateScale(1.25) * Matrix3x2F64.CreateTranslation(686, 364));
    }

    private static GeometryPath CreateStar(int points, double innerRadius, double outerRadius)
    {
        var corners = new PointF64[points * 2];
        for (var i = 0; i < corners.Length; i++)
        {
            var (sin, cos) = Math.SinCos(i * Math.PI / points);
            var radius = i % 2 == 0 ? outerRadius : innerRadius;
            corners[i] = new(sin * radius, -cos * radius);
        }
        return new PathBuilder().AddPolygon(corners).Build();
    }

    private static GeometryPath CreateSpiral()
    {
        // Half circles, each one a bit larger than the one before it
        var path = new PathBuilder().MoveTo(PointF64.Zero);
        double x = 0;
        for (var i = 0; i < 9; i++)
        {
            var radius = 5 + i * 5.0;
            x += i % 2 == 0 ? -2 * radius : 2 * radius;
            path.ArcTo(new SizeF64(radius, radius), 0, isLargeArc: false, SweepDirection.Clockwise, new(x, 0));
        }
        return path.Build();
    }
}
