using XenoAtom.Drawing;

namespace Gallery.Pages;

/// <summary>The ends, the corners and the dashes of lines.</summary>
internal sealed class StrokesPage : Page
{
    private static readonly LineCap[] s_caps = [LineCap.Butt, LineCap.Round, LineCap.Square];
    private static readonly LineJoin[] s_joins = [LineJoin.Miter, LineJoin.Round, LineJoin.Bevel];

    // A dash, a gap, a dash, a gap... A dash without a length is a dot with round caps
    private readonly Stroke[] _dashes =
    [
        new(4) { Dashes = [16, 10] },
        new(8) { Dashes = [0, 16], Cap = LineCap.Round },
        new(4) { Dashes = [28, 8, 4, 8] },
        new(8) { Dashes = [22, 16], Cap = LineCap.Round },
        new(14) { Dashes = [3, 5] },
    ];

    private readonly GeometryPath _corner = new PathBuilder().MoveTo(new(0, 80)).LineTo(new(40, 0)).LineTo(new(80, 80)).Build();
    private readonly GeometryPath _heart = GeometryPath.Parse("M0 52C-64 8-54-46-24-46C-12-46-4-38 0-28C4-38 12-46 24-46C54-46 64 8 0 52Z");
    private readonly Stroke _heartStroke;

    private readonly Picture _captions = Captions.Create("Strokes and dashes",
        ("LineCap.Butt", 84, 100), ("LineCap.Round", 84, 146), ("LineCap.Square", 84, 192),
        ("LineJoin.Miter", 452, 210), ("LineJoin.Round", 580, 210), ("LineJoin.Bevel", 708, 210),
        ("[16, 10]", 84, 278), ("[0, 16], round", 84, 316), ("[28, 8, 4, 8]", 84, 354), ("[22, 16], round", 84, 392), ("[3, 5]", 84, 430),
        ("Dashes follow each curve", 644, 446));

    public StrokesPage()
    {
        // The dots close the heart without a gap, because their distance is a part of its length
        var length = new PathMeasure(_heart).Length;
        _heartStroke = new Stroke(7) { Dashes = [0, length / 24], Cap = LineCap.Round };
    }

    public override void Draw(PictureRecorder recorder, double seconds)
    {
        recorder.Draw(_captions);

        for (var i = 0; i < s_caps.Length; i++)
        {
            PointF64 from = new(160, 109 + i * 46), to = new(340, 109 + i * 46);
            recorder.StrokeLine(from, to, new Stroke(24) { Cap = s_caps[i] }, Colors.MediumSlateBlue);
            recorder.StrokeLine(from, to, new Stroke(2), Colors.White); // Where the line really ends
        }

        for (var i = 0; i < s_joins.Length; i++)
        {
            var place = Matrix3x2F64.CreateTranslation(412 + i * 128, 106);
            recorder.Stroke(_corner, new Stroke(24) { Join = s_joins[i] }, Colors.DodgerBlue, place);
            recorder.Stroke(_corner, new Stroke(2), Colors.White, place);
        }

        for (var i = 0; i < _dashes.Length; i++)
        {
            recorder.StrokeLine(new(160, 287 + i * 38), new(500, 287 + i * 38), _dashes[i], Colors.LightSeaGreen);
        }

        recorder.Stroke(_heart, _heartStroke, Colors.Tomato, Matrix3x2F64.CreateScale(1.5) * Matrix3x2F64.CreateTranslation(644, 354));
        recorder.Stroke(_heart, new Stroke(3), Colors.Tomato, Matrix3x2F64.CreateScale(0.9) * Matrix3x2F64.CreateTranslation(644, 357));
    }
}
