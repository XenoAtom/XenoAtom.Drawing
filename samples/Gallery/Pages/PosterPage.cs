using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

namespace Gallery.Pages;

/// <summary>A lake in the mountains at night, with the name of the library: gradients, glows, blurred light and a reflection.</summary>
internal sealed class PosterPage : Page
{
    private const double Shore = 352;

    private static readonly Color s_night = Color.Parse("#070b26");
    private static readonly Color s_moonlight = Color.Parse("#fff1d0");
    private static readonly PointF64 s_moon = new(566, 262);

    // Nothing moves here, so all of it is recorded once
    private readonly Picture _picture;

    public PosterPage()
    {
        var landscape = CreateLandscape();
        var recorder = new PictureRecorder();
        recorder.Draw(landscape);
        DrawLake(recorder, landscape);
        DrawCamp(recorder);
        DrawTitle(recorder);
        _picture = recorder.Finish();
    }

    public override Color Background => s_night;

    public override void Draw(PictureRecorder recorder, double seconds) => recorder.Draw(_picture);

    /// <summary>Records everything above the water. It is wider than the page, because the waves move its reflection to the sides.</summary>
    private static Picture CreateLandscape()
    {
        var recorder = new PictureRecorder();
        var sky = new LinearGradient(new(0, 0), new(0, Shore),
        [
            new(0, s_night), new(0.34, Color.Parse("#141d5c")), new(0.6, Color.Parse("#3c3391")), new(0.78, Color.Parse("#94489f")),
            new(0.9, Color.Parse("#ec7a8d")), new(1, Color.Parse("#ffbd84")),
        ]);
        recorder.FillRect(new RectF64(-20, 0, Width + 20, Shore), sky);

        DrawStars(recorder);
        DrawAurora(recorder);

        // The light around the moon, and the moon with its seas
        DrawGlow(recorder, s_moon, 250, s_moonlight.WithAlpha(0.6));
        recorder.FillEllipse(GetCircle(s_moon, 46), new RadialGradient(new(552, 246), 70, Color.Parse("#fffdf4"), Color.Parse("#ffe0a6")));
        using (recorder.Layer(new LayerOptions { Blur = 5, Opacity = 0.35 }))
        {
            foreach (var (x, y, radius) in ((double, double, double)[])[(550, 250, 11), (573, 243, 7), (580, 262, 10), (558, 272, 6), (543, 266, 4)])
            {
                recorder.FillEllipse(GetCircle(new(x, y), radius), Color.Parse("#e8a96b"));
            }
        }

        // The nearer a range is, the darker. Each one stands in the mist of the valley before it
        DrawRange(recorder, "#8d5bb0", "#f08f9a", 0.42, 11, [new(-20, 268), new(70, 232), new(150, 262), new(236, 214), new(330, 270), new(430, 236), new(520, 288), new(640, 246), new(730, 210), new(820, 250)]);
        DrawRange(recorder, "#4d3a97", "#b765a5", 0.4, 23, [new(-20, 246), new(60, 206), new(150, 282), new(270, 256), new(380, 306), new(480, 282), new(590, 318), new(690, 268), new(770, 238), new(820, 262)]);
        DrawRange(recorder, "#262663", "#5b4595", 0.36, 37, [new(-20, 286), new(90, 266), new(210, 314), new(330, 300), new(450, 330), new(610, 326), new(720, 294), new(820, 304)]);

        // A forest on the other side of the lake
        recorder.Fill(Scenery.CreateRidge([new(-20, 330), new(180, 340), new(400, 345), new(600, 344), new(820, 330)], Shore, 0.03, 41), Color.Parse("#11143f"));
        GeometryPath[] pines = [Scenery.CreatePine(1), Scenery.CreatePine(2), Scenery.CreatePine(3)];
        var random = new Random(5);
        for (var i = 0; i < 150; i++)
        {
            var x = -20 + i * 5.6 + random.NextDouble() * 5;
            var fromMiddle = Math.Abs(x - 470) / 470;
            var height = 9 + 17 * fromMiddle * fromMiddle + 9 * random.NextDouble();
            recorder.Fill(pines[i % 3], Color.Parse("#0e1138"), Matrix3x2F64.CreateScale(height) * Matrix3x2F64.CreateTranslation(x, Shore - 8 * fromMiddle));
        }
        return recorder.Finish();
    }

    private static void DrawStars(PictureRecorder recorder)
    {
        var random = new Random(12);
        for (var i = 0; i < 260; i++)
        {
            PointF64 place = new(-20 + 840 * random.NextDouble(), 250 * Math.Pow(random.NextDouble(), 1.5));
            var size = 0.35 + 0.95 * Math.Pow(random.NextDouble(), 5);
            var color = Color.Lerp(Color.Parse("#bcd0ff"), Color.Parse("#ffe9cf"), random.NextDouble());
            recorder.FillEllipse(GetCircle(place, size), color.WithAlpha((0.35 + 0.65 * random.NextDouble()) * (1 - place.Y / 270)));
        }

        // Some bright ones with four rays
        var star = GeometryPath.Parse("M0-1Q.08-.08 1 0Q.08.08 0 1Q-.08.08-1 0Q-.08-.08 0-1Z");
        foreach (var (x, y, size) in ((double, double, double)[])[(58, 46, 9), (246, 30, 6), (468, 38, 8), (742, 60, 10), (694, 192, 6), (118, 172, 5)])
        {
            PointF64 place = new(x, y);
            DrawGlow(recorder, place, size * 2.2, Color.Parse("#a9c4ff").WithAlpha(0.5));
            recorder.Fill(star, Colors.White, Matrix3x2F64.CreateScale(size) * Matrix3x2F64.CreateTranslation(x, y));
        }
    }

    /// <summary>Draws curtains of light: many thin rays that a blur makes one. The mode adds them to the light of the sky.</summary>
    private static void DrawAurora(PictureRecorder recorder)
    {
        // One ray of 1 × 1 unit. The matrix of a call moves and stretches it together with its gradient
        var ray = new RectF64(0, -1, 1, 0);
        var paint = new LinearGradient(new(0, 0), new(0, -1),
        [
            new(0, Color.Parse("#3dffc0").WithAlpha(0)), new(0.1, Color.Parse("#3dffc0").WithAlpha(0.85)), new(0.4, Color.Parse("#22c3d6").WithAlpha(0.35)), new(1, Color.Parse("#7a5cff").WithAlpha(0)),
        ]);
        using (recorder.Layer(new LayerOptions { Blur = 9, BlendMode = BlendMode.Plus, Opacity = 0.5 }))
        {
            DrawCurtain(-20, 470, 226, 34, 150, 0);
            DrawCurtain(120, 640, 188, 22, 110, 2.2);
        }

        void DrawCurtain(double left, double right, double bottom, double wave, double height, double phase)
        {
            const double Step = 5;
            for (var x = left; x < right; x += Step)
            {
                var share = (x - left) / (right - left);
                var foot = bottom + wave * Math.Sin(share * 7 + phase) - 40 * share;
                var length = height * (0.62 + 0.24 * Math.Sin(x * 0.11 + phase) + 0.14 * Math.Sin(x * 0.37));
                var strength = Math.Sin(share * Math.PI) * (0.6 + 0.4 * Math.Sin(x * 0.23 + phase));
                recorder.FillRect(ray, new Paint(paint).MultiplyOpacity(strength), Matrix3x2F64.CreateScale(Step + 1, length) * Matrix3x2F64.CreateTranslation(x, foot));
            }
        }
    }

    private static void DrawRange(PictureRecorder recorder, string top, string mist, double roughness, int seed, ReadOnlySpan<PointF64> peaks)
    {
        var range = Scenery.CreateRidge(peaks, Shore, roughness, seed);
        recorder.Fill(range, new LinearGradient(new(0, range.Bounds.Top), new(0, Shore), [new(0, Color.Parse(top)), new(0.45, Color.Parse(top)), new(1, Color.Parse(mist))]));

        // The moon shines on the edges that are near it
        recorder.Stroke(range, new Stroke(1) { Join = LineJoin.Round }, new RadialGradient(s_moon, 170, s_moonlight.WithAlpha(0.6), s_moonlight.WithAlpha(0)));
    }

    private static void DrawLake(PictureRecorder recorder, Picture landscape)
    {
        var lake = new RectF64(0, Shore, Width, Height);
        using (recorder.Clip(lake))
        {
            // The landscape upside down, in thin strips that the waves move to the sides. Waves that are nearer look longer and higher
            var mirror = Matrix3x2F64.CreateScale(1, -1, new PointF64(0, Shore));
            using (recorder.Layer(new LayerOptions { Blur = 1.6 }))
            {
                for (var top = Shore; top < Height; top++)
                {
                    var depth = top - Shore;
                    var phase = 24 * Math.Log(1 + depth / 14);
                    var wave = (0.5 + depth * 0.028) * Math.Sin(phase) + depth * 0.012 * Math.Sin(phase * 0.41 + 1);
                    using (recorder.Clip(RectF64.FromSize(0, top, Width, 1)))
                    {
                        recorder.Draw(landscape, mirror * Matrix3x2F64.CreateTranslation(wave, 0));
                    }
                }
            }
            recorder.FillRect(lake, new LinearGradient(lake.TopLeft, lake.BottomLeft, Color.Parse("#141a55").WithAlpha(0.18), s_night.WithAlpha(0.82)));

            // The moon glitters on the waves
            var random = new Random(3);
            using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.Plus }))
            {
                for (var i = 0; i < 70; i++)
                {
                    var depth = 146 * Math.Pow(random.NextDouble(), 1.35);
                    var width = (5 + depth * 0.2) * (0.35 + random.NextDouble());
                    var x = s_moon.X + (random.NextDouble() - 0.5) * (18 + depth * 0.62);
                    recorder.FillEllipse(RectF64.FromSize(x - width / 2, Shore + 2 + depth, width, 0.7 + depth * 0.011), s_moonlight.WithAlpha(0.62 - depth * 0.0028));
                }
            }
        }

        // The bright line of the other shore
        recorder.FillRect(RectF64.FromSize(0, Shore - 0.4, Width, 1), new RadialGradient(new(s_moon.X, Shore), 330, s_moonlight.WithAlpha(0.85), s_moonlight.WithAlpha(0)));
    }

    /// <summary>Draws the near shore, with tall pines and a tent with a light in it.</summary>
    private static void DrawCamp(PictureRecorder recorder)
    {
        var ground = new PathBuilder()
            .MoveTo(new(0, 444)).CubicTo(new(70, 436), new(150, 452), new(236, 470)).CubicTo(new(330, 490), new(470, 494), new(560, 484))
            .CubicTo(new(650, 472), new(730, 452), new(800, 448)).LineTo(new(800, 500)).LineTo(new(0, 500)).Close().Build();
        recorder.Fill(ground, new LinearGradient(new(0, 440), new(0, 500), Color.Parse("#0a0e30"), Color.Parse("#04061a")));

        // The tent, and its light on the grass
        PointF64 tent = new(212, 452);
        var orange = Color.Parse("#ff9a3d");
        DrawGlow(recorder, tent, 150, orange.WithAlpha(0.7));
        var side = GeometryPath.Parse("M206 432 240 466 178 470Z");
        recorder.Fill(side, new RadialGradient(new(204, 462), 34, Color.Parse("#fff0b8"), Color.Parse("#ff8a2b")));
        recorder.Fill(GeometryPath.Parse("M206 432 240 466 252 462 214 431Z"), Color.Parse("#a8432a"));
        recorder.Fill(GeometryPath.Parse("M206 432 212 468.5 200 469Z"), Color.Parse("#fffbe6"));

        GeometryPath[] pines = [Scenery.CreatePine(21), Scenery.CreatePine(22), Scenery.CreatePine(23)];
        (double X, double Bottom, double Height)[] places =
        [
            (18, 470, 218), (62, 478, 270), (106, 474, 176), (140, 482, 128), (-8, 490, 260),
            (786, 480, 286), (742, 486, 214), (700, 482, 142), (816, 492, 190), (664, 484, 92),
        ];
        for (var i = 0; i < places.Length; i++)
        {
            var (x, bottom, height) = places[i];
            recorder.Fill(pines[i % 3], Color.Parse("#050823"), Matrix3x2F64.CreateScale(height) * Matrix3x2F64.CreateTranslation(x, bottom));
        }
    }

    private static void DrawTitle(PictureRecorder recorder)
    {
        using var builder = new TextLayoutBuilder(Fonts.Fallback);
        var title = builder.Append("XenoAtom.Drawing", new TextStyle(Fonts.GetDisplay(75, 700), Colors.White)).Build();
        PointF64 place = new((Width - title.Width) / 2, 58);

        // The text shines: the same text below it, blurred and with one color
        using (recorder.Layer(new LayerOptions { Blur = 30, TintColor = Color.Parse("#5f7dff").WithAlpha(0.55) }))
        {
            title.Draw(recorder, place);
        }
        var paint = new LinearGradient(new(0, title.Height * 0.2), new(0, title.Height * 0.85), Colors.White, Color.Parse("#c9d2ff"));
        foreach (var run in title.Runs)
        {
            recorder.DrawGlyphs(run.Glyphs!, paint, Matrix3x2F64.CreateTranslation(place.X, place.Y));
        }

        var line = builder.Clear().Append("Shapes, text and images for .NET, on the GPU or without one", new TextStyle(Fonts.GetDisplay(19, 400), Color.Parse("#e6eaff")) { LetterSpacing = 0.4 }).Build();
        line.Draw(recorder, new PointF64((Width - line.Width) / 2, place.Y + title.Height + 2));
    }

    private static void DrawGlow(PictureRecorder recorder, PointF64 center, double radius, Color color) => recorder.FillEllipse(GetCircle(center, radius), Scenery.CreateGlow(center, radius, color));
}
