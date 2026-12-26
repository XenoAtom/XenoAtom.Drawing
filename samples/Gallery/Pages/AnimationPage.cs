using XenoAtom.Drawing;

namespace Gallery.Pages;

/// <summary>
/// Planets that go around a sun, with tails on their orbits. Only numbers change from frame to frame: the paths and the paints are made once,
/// so recording a frame allocates nothing.
/// </summary>
internal sealed class AnimationPage : Page
{
    private const double Flatness = 0.36;
    private const double Tilt = -0.2;

    private static readonly PointF64 s_center = new(400, 250);

    // The size of an orbit and of its planet, turns in a second, where it begins, and its colors
    private static readonly Planet[] s_planets =
    [
        new(92, 7, 0.21, 0.55, "#ffe2b8", "#b9764a"),
        new(136, 11, 0.14, 0.12, "#fff1c9", "#d98b3a"),
        new(188, 13, 0.095, 0.4, "#9fe3ff", "#2356c9"),
        new(238, 9, 0.066, 0.86, "#ffb199", "#b5372f"),
        new(322, 25, 0.036, 0.21, "#ffe7c4", "#c07a4c"),
        new(410, 20, 0.022, 0.62, "#e7dcff", "#7a5fd0"),
    ];

    // Everything around the sun is a unit circle, which a matrix makes larger, flatter and turned
    private readonly SweepGradient[] _tails = Array.ConvertAll(s_planets, planet => new SweepGradient(PointF64.Zero, [new(0, planet.Bright.WithAlpha(0)), new(0.45, planet.Bright.WithAlpha(0)), new(1, planet.Bright.WithAlpha(0.95))]));
    private readonly RadialGradient[] _balls = Array.ConvertAll(s_planets, planet => new RadialGradient(new(-0.55, 0), 1.6, [new(0, planet.Bright), new(0.45, planet.Dark), new(0.85, Color.Parse("#0a0820")), new(1, Color.Parse("#0a0820"))]));
    private readonly RadialGradient _space = new(s_center, 520, [new(0, Color.Parse("#4a2166")), new(0.35, Color.Parse("#271552")), new(1, Color.Parse("#080a24"))]);
    private readonly RadialGradient _glow = Scenery.CreateGlow(s_center, 220, Color.Parse("#ff9a3d").WithAlpha(0.95));
    private readonly RadialGradient _sun = new(s_center, 42, [new(0, Color.Parse("#fffdf0")), new(0.55, Color.Parse("#ffe07a")), new(1, Color.Parse("#ff9130"))]);
    private readonly LinearGradient _ray = new(new(0, 0), new(1, 0), Color.Parse("#ffd27a").WithAlpha(0.5), Color.Parse("#ffd27a").WithAlpha(0));
    private readonly GeometryPath _rayShape = new PathBuilder().AddPolygon(new(0, -0.05), new(1, 0), new(0, 0.05)).Build();

    // It fades ever more slowly, and is gone before the shape ends
    private readonly LinearGradient _cometTail = new(new(0, 0), new(150, 0), [.. from i in Enumerable.Range(0, 11) select new GradientStop(i / 10.0, Color.Lerp(Colors.White, Color.Parse("#7fb4ff"), Math.Min(i / 4.0, 1)).WithAlpha(Math.Pow(1 - i / 10.0, 3)))]);
    private readonly GeometryPath _comet = GeometryPath.Parse("M0-4.5C60-3 110-8 170-16V14C110 8 60 4 0 4.5A4.5 4.5 0 0 1 0-4.5Z");
    private readonly (PointF64 Place, double Size, double Phase)[] _stars = CreateStars();
    private readonly (double Angle, double Radius, double Size)[] _rocks = CreateRocks();

    public override bool IsAnimated => true;

    public override Color Background { get; } = Color.Parse("#080a24");

    public override void Draw(PictureRecorder recorder, double seconds)
    {
        recorder.FillRect(new RectF64(0, 0, Width, Height), _space);
        foreach (var (place, size, phase) in _stars)
        {
            recorder.FillEllipse(GetCircle(place, size), Colors.White.WithAlpha(0.55 + 0.4 * Math.Sin(seconds * 1.7 + phase)));
        }

        // What is behind the sun comes first
        for (var i = s_planets.Length - 1; i >= 0; i--)
        {
            DrawOrbit(recorder, i, seconds);
        }
        DrawRocks(recorder, seconds, isInFront: false);
        for (var i = 0; i < s_planets.Length; i++)
        {
            DrawPlanet(recorder, i, seconds, isInFront: false);
        }

        recorder.FillEllipse(GetCircle(s_center, 220), _glow);
        for (var i = 0; i < 18; i++)
        {
            var length = 74 + 22 * Math.Sin(i * 2.6 + seconds * 1.3);
            recorder.Fill(_rayShape, _ray, Matrix3x2F64.CreateScale(length, 110) * Matrix3x2F64.CreateRotation(i * Math.Tau / 18 + seconds * 0.12) * Matrix3x2F64.CreateTranslation(s_center.X, s_center.Y));
        }
        recorder.FillEllipse(GetCircle(s_center, 34), _sun);

        DrawRocks(recorder, seconds, isInFront: true);
        for (var i = s_planets.Length - 1; i >= 0; i--)
        {
            DrawPlanet(recorder, i, seconds, isInFront: true);
        }

        // The tail of a comet points away from the sun
        recorder.Fill(_comet, _cometTail, Matrix3x2F64.CreateRotation(-0.62) * Matrix3x2F64.CreateTranslation(566 + 14 * Math.Cos(seconds * 0.4), 92 + 10 * Math.Sin(seconds * 0.4)));
    }

    private static double GetAngle(in Planet planet, double seconds) => (planet.Start + seconds * planet.Speed) * Math.Tau;

    // From the flat circle of an orbit to its place on the page
    private static Matrix3x2F64 GetPlace(double radius) => Matrix3x2F64.CreateScale(radius, radius * Flatness) * Matrix3x2F64.CreateRotation(Tilt) * Matrix3x2F64.CreateTranslation(s_center.X, s_center.Y);

    private void DrawOrbit(PictureRecorder recorder, int index, double seconds)
    {
        ref readonly var planet = ref s_planets[index];
        var circle = new RectF64(-1, -1, 1, 1);
        recorder.StrokeEllipse(circle, new Stroke(1 / planet.Radius), Colors.White.WithAlpha(0.16), GetPlace(planet.Radius));

        // The gradient ends where the planet is, so it turns with it
        recorder.StrokeEllipse(circle, new Stroke(3.2 / planet.Radius), _tails[index], Matrix3x2F64.CreateRotation(GetAngle(planet, seconds)) * GetPlace(planet.Radius));
    }

    private void DrawPlanet(PictureRecorder recorder, int index, double seconds, bool isInFront)
    {
        ref readonly var planet = ref s_planets[index];
        var (sin, cos) = Math.SinCos(GetAngle(planet, seconds));
        if (sin > 0 != isInFront)
        {
            return;
        }

        // The nearer, the larger. The bright side looks to the sun
        var center = GetPlace(planet.Radius).Transform(new PointF64(cos, sin));
        var size = planet.Size * (1 + 0.18 * sin);
        var toSun = Math.Atan2(s_center.Y - center.Y, s_center.X - center.X);
        if (index != 5)
        {
            var ball = Matrix3x2F64.CreateScale(size) * Matrix3x2F64.CreateRotation(toSun + Math.PI) * Matrix3x2F64.CreateTranslation(center.X, center.Y);
            recorder.FillEllipse(new RectF64(-1, -1, 1, 1), _balls[index], ball);
            return;
        }

        // The last one has a ring: half of it is behind the planet, and half before it. In the layer, the ring lies straight around the origin
        const double Slope = -0.35;
        var stroke = new Stroke(4.5);
        var bounds = new RectF64(-size * 1.75, -size * 0.52, size * 1.75, size * 0.52);
        using (recorder.Layer(default, Matrix3x2F64.CreateRotation(Slope) * Matrix3x2F64.CreateTranslation(center.X, center.Y)))
        {
            using (recorder.Clip(new RectF64(-60, -60, 60, 0)))
            {
                recorder.StrokeEllipse(bounds, stroke, planet.Bright.WithAlpha(0.75));
            }
            recorder.FillEllipse(new RectF64(-1, -1, 1, 1), _balls[index], Matrix3x2F64.CreateScale(size) * Matrix3x2F64.CreateRotation(toSun + Math.PI - Slope));
            using (recorder.Clip(new RectF64(-60, 0, 60, 60)))
            {
                recorder.StrokeEllipse(bounds, stroke, planet.Bright.WithAlpha(0.9));
            }
        }
    }

    private void DrawRocks(PictureRecorder recorder, double seconds, bool isInFront)
    {
        foreach (var (start, radius, size) in _rocks)
        {
            var (sin, cos) = Math.SinCos(start + seconds * 0.28);
            if (sin > 0 == isInFront)
            {
                recorder.FillEllipse(GetCircle(GetPlace(radius).Transform(new PointF64(cos, sin)), size * (1 + 0.3 * sin)), Color.Parse("#d9b89a").WithAlpha(0.5 + 0.3 * sin));
            }
        }
    }

    private static (PointF64, double, double)[] CreateStars()
    {
        var random = new Random(77);
        return [.. from i in Enumerable.Range(0, 240) select (new PointF64(Width * random.NextDouble(), Height * random.NextDouble()), 0.35 + 0.85 * Math.Pow(random.NextDouble(), 4), Math.Tau * random.NextDouble())];
    }

    private static (double, double, double)[] CreateRocks()
    {
        var random = new Random(5);
        return [.. from i in Enumerable.Range(0, 260) select (Math.Tau * random.NextDouble(), 268 + 22 * random.NextDouble(), 0.45 + 1.1 * Math.Pow(random.NextDouble(), 3))];
    }

    private readonly record struct Planet(double Radius, double Size, double Speed, double Start, Color Bright, Color Dark)
    {
        public Planet(double radius, double size, double speed, double start, string bright, string dark)
            : this(radius, size, speed, start, Color.Parse(bright), Color.Parse(dark))
        {
        }
    }
}
