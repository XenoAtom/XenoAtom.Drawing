using XenoAtom.Drawing;

namespace Gallery.Pages;

/// <summary>What one can ask a path: places along it, a part of it, what is inside, and its outline.</summary>
internal sealed class PathToolsPage : Page
{
    private const double Ground = 254;

    private static readonly Stroke s_thick = new(30) { Cap = LineCap.Round };

    private readonly GeometryPath _track = new PathBuilder()
        .MoveTo(new(48, 236)).CubicTo(new(120, 236), new(130, 104), new(190, 104)).CubicTo(new(256, 104), new(250, 240), new(350, 240))
        .ArcAround(new(350, 186), 54, Math.PI / 2, -Math.Tau)
        .CubicTo(new(440, 240), new(440, 128), new(506, 128)).CubicTo(new(566, 128), new(560, 214), new(620, 214)).CubicTo(new(676, 214), new(690, 170), new(752, 170))
        .Build();
    private readonly List<(PointF64 From, PointF64 To)> _supports = [];
    private readonly List<(PointF64 From, PointF64 To)> _sleepers = [];
    private readonly List<Matrix3x2F64> _cars = [];

    private readonly GeometryPath _heart = GeometryPath.Parse("M0 46C-68 4-52-46-24-46C-10-46-3-37 0-28C3-37 10-46 24-46C52-46 68 4 0 46Z");
    private readonly GeometryPath _partOfHeart;
    private readonly GeometryPath _cloud = GeometryPath.Parse("M-34 30a22 22 0 0 1-2-44A30 30 0 0 1 20-20 25 25 0 0 1 28 30z");
    private readonly GeometryPath _wave = new PathBuilder().MoveTo(new(-38, 20)).CubicTo(new(-24, -30), new(24, 30), new(38, -20)).Build();
    private readonly Stroke _middle = new(1) { Dashes = [4, 3] };
    private readonly GeometryPath _outline;
    private readonly GeometryPath _polygon;
    private readonly Picture _points;

    private readonly Picture _captions = Captions.Create("Tools for paths", "Places along a path, a part of it, what is inside, and its outline as another path",
        ("`PathMeasure.TryGetPoint` gives the place and the direction of each car, sleeper and support", 400, 266),
        ("`GetPart`", 100, 446), ("`Contains`", 250, 446), ("`StrokeContains`", 400, 446), ("`PathStroker`", 550, 446), ("`PathFlattener`", 700, 446));

    public PathToolsPage()
    {
        var measure = new PathMeasure(_track);
        for (double at = 5; measure.TryGetPoint(at, out var point, out var direction) && at < measure.Length; at += 7)
        {
            // Across the track. The loop stands on its own
            var across = new SizeF64(-direction.Height, direction.Width);
            _sleepers.Add((point + across * 1.5, point + across * 7));
            if (_sleepers.Count % 4 == 0 && point.X is < 285 or > 415)
            {
                _supports.Add((point, new(point.X, Ground)));
            }
        }
        for (var i = 0; i < 5; i++)
        {
            measure.TryGetPoint(566 + i * 25, out var point, out var direction);
            _cars.Add(Matrix3x2F64.CreateRotation(Math.Atan2(direction.Height, direction.Width)) * Matrix3x2F64.CreateTranslation(point.X, point.Y));
        }

        var heart = new PathMeasure(_heart);
        _partOfHeart = heart.GetPart(0, heart.Length * 0.7);

        // The outline of a thick line, and a curve as lines that are up to 5 units away from it
        _outline = PathStroker.Stroke(_wave, s_thick, Matrix3x2F64.Identity, 0.05);
        var polygon = new PathBuilder();
        PathFlattener.Flatten(_heart, Matrix3x2F64.Identity, 5, ref polygon);
        _polygon = polygon.Build();

        // Each point asks whether it is inside
        var recorder = new PictureRecorder();
        DrawPoints(recorder, new PointF64(250, 374), point => _cloud.Contains(point), Palette.Sky);
        DrawPoints(recorder, new PointF64(400, 374), point => _wave.StrokeContains(point, s_thick), Palette.Teal);
        _points = recorder.Finish();
    }

    public override void Draw(PictureRecorder recorder, double seconds)
    {
        DrawCard(recorder, new RectF64(32, 84, 768, 290));
        for (var i = 0; i < 5; i++)
        {
            DrawCard(recorder, RectF64.FromSize(32 + i * 150, 304, 136, 166));
        }
        recorder.Draw(_captions);

        // The roller coaster
        recorder.FillRoundedRect(new RoundedRectF64(new RectF64(44, Ground, 756, Ground + 4), 2), Color.Parse("#cfe6d6"));
        foreach (var (from, to) in _supports)
        {
            recorder.StrokeLine(from, to, new Stroke(2), Color.Parse("#c3c9de"));
        }
        foreach (var (from, to) in _sleepers)
        {
            recorder.StrokeLine(from, to, new Stroke(1.5), Palette.Muted);
        }
        recorder.Stroke(_track, new Stroke(3), Palette.Indigo);
        foreach (ref readonly var car in System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_cars))
        {
            recorder.FillEllipse(GetCircle(new(-3, -15), 3.6), Palette.Ink, car);
            recorder.FillRoundedRect(new RoundedRectF64(new RectF64(-11, -13, 11, -3), topLeft: 2, topRight: 6, bottomRight: 3, bottomLeft: 3), Palette.Coral, car);
            recorder.FillEllipse(GetCircle(new(-6, -3), 2.4), Palette.Ink, car);
            recorder.FillEllipse(GetCircle(new(6, -3), 2.4), Palette.Ink, car);
        }

        var place = Matrix3x2F64.CreateTranslation(100, 374);
        recorder.Stroke(_heart, new Stroke(9), Palette.Line, place);
        recorder.Stroke(_partOfHeart, new Stroke(9) { Cap = LineCap.Round }, Palette.Pink, place);

        recorder.Draw(_points);

        place = Matrix3x2F64.CreateTranslation(550, 374);
        recorder.Fill(_outline, Palette.Amber.WithAlpha(0.3), place);
        recorder.Stroke(_outline, new Stroke(1.5), Color.Parse("#d9861a"), place);
        recorder.Stroke(_wave, _middle, Color.Parse("#d9861a"), place);

        place = Matrix3x2F64.CreateTranslation(700, 374);
        recorder.Fill(_polygon, Palette.Coral.WithAlpha(0.2), place);
        recorder.Stroke(_polygon, new Stroke(1.5), Palette.Coral, place);
        foreach (var point in _polygon.Points)
        {
            recorder.FillEllipse(GetCircle(point, 2.8), Palette.Coral, place);
        }
    }

    private static void DrawPoints(PictureRecorder recorder, PointF64 center, Func<PointF64, bool> isInside, Color color)
    {
        for (double y = -48; y <= 48; y += 8)
        {
            for (double x = -56; x <= 56; x += 8)
            {
                var isHit = isInside(new(x, y));
                recorder.FillEllipse(GetCircle(new(center.X + x, center.Y + y), isHit ? 3 : 1.2), isHit ? color : Color.Parse("#b9bfd6"));
            }
        }
    }
}
