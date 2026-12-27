using System.Runtime.InteropServices;
using XenoAtom.Drawing;

namespace Gallery;

/// <summary>Images for the pages. They are computed, or drawn with a recorder, so there is no file, and no license of a photo.</summary>
internal static class SampleImages
{
    /// <summary>The size of all images except the cat.</summary>
    private static readonly RectF64 s_bounds = new(0, 0, 720, 480);

    // An image is only made for the first page that shows it
    private static readonly Lazy<Bitmap> s_landscape = new(static () => CreateLandscape(new Size32(720, 480)));
    private static readonly Lazy<Picture> s_forestPicture = new(static () => Record(DrawForest));
    private static readonly Lazy<Bitmap> s_forest = new(static () => Draw(DrawForest));
    private static readonly Lazy<Bitmap> s_dunes = new(static () => Draw(DrawDunes));
    private static readonly Lazy<Bitmap> s_beach = new(static () => Draw(DrawBeach));
    private static readonly Lazy<Bitmap> s_city = new(static () => Draw(DrawCity));
    private static readonly Lazy<Bitmap> s_balloons = new(static () => Draw(DrawBalloons));

    /// <summary>Gets hills with a sun that sets behind them.</summary>
    public static Bitmap Landscape => s_landscape.Value;

    /// <summary>Gets a forest in the mist of the morning.</summary>
    public static Bitmap Forest => s_forest.Value;

    /// <summary>Gets the forest as shapes, for a page that shows it larger than the image.</summary>
    public static Picture ForestPicture => s_forestPicture.Value;

    /// <summary>Gets a desert, with the sun from the left.</summary>
    public static Bitmap Dunes => s_dunes.Value;

    /// <summary>Gets a beach from above.</summary>
    public static Bitmap Beach => s_beach.Value;

    /// <summary>Gets a city at night.</summary>
    public static Bitmap City => s_city.Value;

    /// <summary>Gets balloons over green hills.</summary>
    public static Bitmap Balloons => s_balloons.Value;

    /// <summary>Decodes all frames of a GIF.</summary>
    /// <param name="name">The name of the file in the Images folder.</param>
    public static WritableBitmap[] LoadFrames(string name)
    {
        using var decoder = BitmapCodecs.Gif.CreateDecoder(BitmapDecodeOptions.Default);
        decoder.Update(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Images", name)), isFinalBlock: true);
        var frames = new WritableBitmap[decoder.FrameCount];
        for (var i = 0; i < frames.Length; i++)
        {
            frames[i] = decoder.CreateTarget();
            decoder.Decode(i, frames[i]);
        }
        return frames;
    }

    /// <summary>Gets a cat with 11 × 16 pixels, and a transparent pixel on each side.</summary>
    public static Bitmap Cat { get; } = CreatePixelArt(
        ".............",
        ".#.........#.",
        ".##.......##.",
        ".###########.",
        ".##o#####o##.",
        ".##o#####o##.",
        ".####-n-####.",
        "..##-----##..",
        "....#####....",
        "...##---##.#.",
        "...#-----#.#.",
        "..##-----###.",
        "..###---####.",
        "..#########..",
        "..#########..",
        "..##-###-##..",
        "..---...---..",
        ".............");

    private static Bitmap CreateLandscape(Size32 size) => Bitmap.Create(size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, size, static (bytes, size) =>
    {
        var pixels = MemoryMarshal.Cast<byte, ColorRgba8>(bytes);
        Color top = Color.Parse("#2a3f7a"), middle = Color.Parse("#e0708a"), bottom = Color.Parse("#ffd08a"), night = Color.Parse("#1a2145");
        for (var y = 0; y < size.Height; y++)
        {
            for (var x = 0; x < size.Width; x++)
            {
                // The sky, with a sun and its glow
                double u = (double)x / size.Height, v = (double)y / size.Height;
                var color = v < 0.35 ? Mix(top, middle, v / 0.35) : Mix(middle, bottom, (v - 0.35) / 0.3);
                var distance = PointF64.Distance(new(u, v), new(1.02, 0.44));
                color = Mix(color, Colors.LightYellow, 0.75 * Math.Exp(-distance * 7));
                color = Mix(color, Colors.White, (0.075 - distance) * size.Height);

                // Five ranges of mountains. The near ones are darker
                for (var i = 0; i < 5; i++)
                {
                    var ridge = 0.5 + i * 0.1
                        + 0.055 * Math.Sin(u * (3.1 + i * 1.3) + i * 2.4)
                        + 0.028 * Math.Sin(u * (8.7 + i * 2.1) + i * 5.1)
                        + 0.008 * Math.Sin(u * (31 + i * 9) + i);
                    var mountain = Mix(Mix(middle, night, 0.25 + i * 0.17), bottom, Math.Max(0, 0.35 - i * 0.07 - (v - ridge)));
                    color = Mix(color, mountain, (v - ridge) * size.Height);
                }
                pixels[y * size.Width + x] = (ColorRgba8)color;
            }
        }
    });

    private static Bitmap Draw(Action<PictureRecorder> draw) => Record(draw).ToBitmap(new((int)s_bounds.Width, (int)s_bounds.Height));

    private static Picture Record(Action<PictureRecorder> draw)
    {
        var recorder = new PictureRecorder();
        draw(recorder);
        return recorder.Finish();
    }

    private static void DrawForest(PictureRecorder recorder)
    {
        recorder.FillRect(s_bounds, new LinearGradient(new(0, 0), new(0, 480), Color.Parse("#fdf1d3"), Color.Parse("#9fcdc0")));
        recorder.FillRect(s_bounds, Scenery.CreateGlow(new(500, 90), 420, Colors.White));

        GeometryPath[] pines = [Scenery.CreatePine(1), Scenery.CreatePine(2), Scenery.CreatePine(3), Scenery.CreatePine(4)];
        var random = new Random(8);
        for (var row = 0; row < 6; row++)
        {
            // The nearer, the larger and the darker
            var color = Color.Lerp(Color.Parse("#a9cfc2"), Color.Parse("#0c2f2d"), row / 5.0, ColorSpace.Oklab);
            var top = 190 + row * 52;
            for (double x = -20; x < 740; x += 13 + row * 8)
            {
                var height = (62 + row * 30) * (0.6 + 0.7 * random.NextDouble());
                var bottom = top + 26 * Math.Sin(x * 0.009 + row * 2.1) + 8;
                recorder.Fill(pines[random.Next(pines.Length)], color, Matrix3x2F64.CreateScale(height) * Matrix3x2F64.CreateTranslation(x, bottom));
            }
            // The ground hides the feet of the trees
            var ground = new PathBuilder().MoveTo(new(-20, 480));
            for (double x = -20; x <= 740; x += 20)
            {
                ground.LineTo(new(x, top - 6 - row * 5 + 26 * Math.Sin(x * 0.009 + row * 2.1)));
            }
            recorder.Fill(ground.LineTo(new(740, 480)).Close().Build(), color);
            if (row < 5)
            {
                recorder.FillRect(new RectF64(0, top - 50, 720, 480), new LinearGradient(new(0, top - 50), new(0, top + 80), Color.Parse("#f2f7ea").WithAlpha(0), Color.Parse("#e6f3ea").WithAlpha(0.6 - row * 0.09)));
            }
        }
    }

    private static void DrawDunes(PictureRecorder recorder)
    {
        recorder.FillRect(s_bounds, new LinearGradient(new(0, 0), new(0, 270), [new(0, Color.Parse("#2467b0")), new(0.6, Color.Parse("#9fcbe6")), new(1, Color.Parse("#ffe2b4"))]));
        recorder.FillRect(s_bounds, Scenery.CreateGlow(new(120, 110), 300, Color.Parse("#fff6d8")));
        recorder.FillEllipse(RectF64.FromSize(94, 84, 52, 52), Color.Parse("#fffbe9"));
        recorder.Fill(Scenery.CreateRidge([new(-10, 236), new(140, 214), new(300, 240), new(470, 208), new(610, 232), new(730, 214)], 480, 0.12, 4), Color.Parse("#d99b84"));

        DrawDune(560, 214, -60, 900, 420, "#ffcf8e", "#c4694c");
        DrawDune(190, 236, -260, 560, 460, "#ffc07a", "#b2543f");
        DrawDune(470, 288, -40, 860, 520, "#ffb163", "#97402f");
        DrawDune(80, 356, -300, 700, 620, "#ff9f50", "#78302b");

        // The left side is in the sun, and the right one in the shadow. Their edge is a curve from the top to the ground
        void DrawDune(double x, double top, double left, double right, double bottom, string bright, string dark)
        {
            var height = bottom - top;
            var lit = new PathBuilder().MoveTo(new(left, bottom)).CubicTo(new((left * 2 + x) / 3, bottom - height * 0.25), new(x - 110, top + 6), new(x, top));
            AddEdge(lit);
            recorder.Fill(lit.Close().Build(), new LinearGradient(new(x, top), new(x - 160, bottom), Color.Parse(bright), Color.Lerp(Color.Parse(bright), Color.Parse(dark), 0.45)));

            var shadow = new PathBuilder().MoveTo(new(right, bottom)).CubicTo(new((right * 2 + x) / 3, bottom - height * 0.18), new(x + 80, top + 22), new(x, top));
            AddEdge(shadow);
            recorder.Fill(shadow.Close().Build(), new LinearGradient(new(x, top), new(x + 260, bottom), Color.Parse(dark), Color.Lerp(Color.Parse(dark), Color.Parse(bright), 0.35)));

            void AddEdge(PathBuilder path) => path
                .CubicTo(new(x + 34, top + height * 0.3), new(x - 90, top + height * 0.45), new(x - 24, top + height * 0.7))
                .CubicTo(new(x + 10, top + height * 0.85), new(x - 40, bottom - 10), new(x - 60, bottom));
        }
    }

    private static void DrawBeach(PictureRecorder recorder)
    {
        recorder.FillRect(s_bounds, new LinearGradient(new(0, 0), new(420, 0), Color.Parse("#ffedc4"), Color.Parse("#eecb8f")));

        // The sea, whose color gets deeper, and lines of foam
        var water = new PathBuilder().MoveTo(new(360, -10)).CubicTo(new(420, 80), new(330, 150), new(390, 250)).CubicTo(new(440, 340), new(330, 400), new(380, 490));
        var edge = water.Build();
        var sea = water.LineTo(new(740, 490)).LineTo(new(740, -10)).Close().Build();
        recorder.Stroke(edge, new Stroke(34), Color.Parse("#c99f62").WithAlpha(0.45), Matrix3x2F64.CreateTranslation(-4, 0));
        recorder.Fill(sea, new LinearGradient(new(350, 0), new(720, 60), [new(0, Color.Parse("#b8f1e2")), new(0.25, Color.Parse("#4fd3cf")), new(0.6, Color.Parse("#139fc4")), new(1, Color.Parse("#0b6fae"))]));
        for (var i = 0; i < 4; i++)
        {
            using (recorder.Layer(new LayerOptions { Blur = 1.5 + i * 1.5, Opacity = 0.95 - i * 0.22 }))
            {
                recorder.Stroke(edge, new Stroke(9 - i * 1.5) { Cap = LineCap.Round }, Colors.White, Matrix3x2F64.CreateScale(1, 1 - i * 0.06) * Matrix3x2F64.CreateTranslation(i * 46, i * 13));
            }
        }

        Color[] colors = [Palette.Coral, Palette.Sky, Palette.Amber, Palette.Teal, Palette.Pink, Palette.Indigo];
        (double X, double Y)[] places = [(76, 84), (214, 62), (142, 196), (276, 172), (66, 318), (222, 306), (138, 426), (290, 432)];
        for (var i = 0; i < places.Length; i++)
        {
            var (x, y) = places[i];
            var turn = Matrix3x2F64.CreateRotation(i * 0.7) * Matrix3x2F64.CreateTranslation(x + 42, y + 34);
            recorder.FillRoundedRect(new RoundedRectF64(new RectF64(-15, -30, 15, 30), 3), Color.Lerp(colors[(i + 2) % 6], Colors.White, 0.35), turn);
            recorder.FillRect(new RectF64(-15, -20, 15, -14), Colors.White, turn);

            // An umbrella: eight parts of a circle in two colors
            using (recorder.Layer(new LayerOptions { Blur = 8, Opacity = 0.45 }))
            {
                recorder.FillEllipse(RectF64.FromSize(x - 24, y - 22, 72, 72), Color.Parse("#7a5230"));
            }
            for (var part = 0; part < 8; part++)
            {
                var sector = new PathBuilder().MoveTo(new(x, y)).ArcAround(new(x, y), 36, part * Math.Tau / 8 + i, Math.Tau / 8).Close().Build();
                recorder.Fill(sector, part % 2 == 0 ? colors[i % 6] : Colors.White);
            }
            recorder.FillEllipse(RectF64.FromSize(x - 3, y - 3, 6, 6), Color.Parse("#fff7e0"));
        }

        // A boat with the waves behind it
        var boat = Matrix3x2F64.CreateRotation(-0.5) * Matrix3x2F64.CreateTranslation(590, 190);
        using (recorder.Layer(new LayerOptions { Blur = 5 }))
        {
            recorder.Fill(GeometryPath.Parse("M-26 0-170 30-168 12-60 0-168-12-170-30Z"), Colors.White.WithAlpha(0.7), boat);
        }
        recorder.Fill(GeometryPath.Parse("M34 0C22-14 0-15-28-13V13C0 15 22 14 34 0Z"), Colors.White, boat);
        recorder.Fill(GeometryPath.Parse("M20 0C12-8 0-9-20-8V8C0 9 12 8 20 0Z"), Color.Parse("#c98a4e"), boat);
        recorder.FillRoundedRect(new RoundedRectF64(new RectF64(-8, -6, 6, 6), 2), Palette.Coral, boat);
    }

    private static void DrawCity(PictureRecorder recorder)
    {
        recorder.FillRect(s_bounds, new LinearGradient(new(0, 0), new(0, 480), [new(0, Color.Parse("#0a0d2e")), new(0.45, Color.Parse("#3a2a72")), new(0.75, Color.Parse("#c2527f")), new(1, Color.Parse("#ff9f6b"))]));
        var random = new Random(17);
        for (var i = 0; i < 90; i++)
        {
            var size = 0.8 + 1.6 * random.NextDouble();
            recorder.FillEllipse(RectF64.FromSize(720 * random.NextDouble(), 200 * random.NextDouble(), size, size), Colors.White.WithAlpha(0.3 + 0.6 * random.NextDouble()));
        }
        recorder.FillEllipse(RectF64.FromSize(540, 52, 62, 62), Color.Parse("#ffeccb"));

        // Three rows of houses with lights in their windows
        string[] walls = ["#54407f", "#2f2a61", "#12143c"];
        for (var row = 0; row < walls.Length; row++)
        {
            for (double x = -10; x < 720;)
            {
                var width = 34 + random.Next(5) * 9;
                var top = 200 + row * 66 - random.Next(100) + Math.Abs(x - 340) * 0.12;
                var house = new RectF64(x, top, x + width, 480);
                recorder.FillRect(house, Color.Parse(walls[row]));
                if (random.Next(4) == 0)
                {
                    recorder.FillRect(RectF64.FromSize(x + width / 2 - 1, top - 26, 2, 26), Color.Parse(walls[row]));
                }
                for (var y = top + 9; y < 470; y += 12)
                {
                    for (var window = x + 6; window < x + width - 6; window += 9)
                    {
                        if (random.Next(5) < 2)
                        {
                            recorder.FillRect(RectF64.FromSize(window, y, 5, 6), Color.Lerp(Color.Parse("#ffd98a"), Color.Parse("#ff9d5c"), random.NextDouble()).WithAlpha(0.35 + row * 0.3));
                        }
                    }
                }
                x += width + 3 + random.Next(3) * 4;
            }
        }

        // Lights near the camera are out of focus, and add their light to what is behind them
        using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.Plus }))
        {
            Color[] lights = [Palette.Amber, Palette.Pink, Palette.Sky, Palette.Coral, Palette.Teal];
            for (var i = 0; i < 26; i++)
            {
                var size = 26 + 50 * random.NextDouble();
                var bounds = RectF64.FromSize(760 * random.NextDouble() - 40, 330 + 150 * random.NextDouble(), size, size);
                recorder.FillEllipse(bounds, lights[i % lights.Length].WithAlpha(0.28));
                recorder.StrokeEllipse(bounds, new Stroke(1.5), lights[i % lights.Length].WithAlpha(0.3));
            }
        }
    }

    private static void DrawBalloons(PictureRecorder recorder)
    {
        recorder.FillRect(s_bounds, new LinearGradient(new(0, 0), new(0, 400), [new(0, Color.Parse("#4aa3e8")), new(0.6, Color.Parse("#bfe3f5")), new(1, Color.Parse("#fff0d2"))]));
        using (recorder.Layer(new LayerOptions { Blur = 16, Opacity = 0.85 }))
        {
            foreach (var (x, y, size) in (ReadOnlySpan<(double, double, double)>)[(110, 96, 1), (160, 84, 1.2), (214, 100, 0.9), (520, 60, 0.9), (570, 50, 1.1), (610, 66, 0.8), (380, 196, 0.8), (420, 188, 1)])
            {
                recorder.FillEllipse(RectF64.FromSize(x - 40 * size, y - 15 * size, 80 * size, 30 * size), Colors.White);
            }
        }

        string[] hills = ["#9ccfae", "#6fb487", "#418f66", "#1f6a50"];
        for (var i = 0; i < hills.Length; i++)
        {
            var hill = new PathBuilder().MoveTo(new(0, 480));
            for (double x = 0; x <= 720; x += 20)
            {
                hill.LineTo(new(x, 330 + i * 38 + 26 * Math.Sin(x * (0.006 + i * 0.002) + i * 2.2) + 6 * Math.Sin(x * 0.031 + i)));
            }
            recorder.Fill(hill.LineTo(new(720, 480)).Close().Build(), new LinearGradient(new(0, 300 + i * 38), new(0, 480), Color.Parse(hills[i]), Color.Lerp(Color.Parse(hills[i]), Color.Parse("#0f3d3a"), 0.4)));
        }

        // The small ones are far away
        Picture[] balloons = [Scenery.CreateBalloon(Palette.Coral, Color.Parse("#fff3dc")), Scenery.CreateBalloon(Palette.Indigo, Palette.Amber), Scenery.CreateBalloon(Palette.Teal, Color.Parse("#fff3dc")), Scenery.CreateBalloon(Palette.Pink, Color.Parse("#ffd36b"))];
        foreach (var (index, x, y, size) in (ReadOnlySpan<(int, double, double, double)>)[(3, 72, 236, 0.32), (2, 646, 216, 0.38), (0, 400, 268, 0.3), (1, 520, 172, 0.8), (3, 300, 120, 0.62), (0, 166, 214, 1.35), (2, 410, 60, 0.28)])
        {
            recorder.Draw(balloons[index], Matrix3x2F64.CreateScale(size) * Matrix3x2F64.CreateTranslation(x, y));
        }
    }

    private static Color Mix(Color from, Color to, double amount) => Color.Lerp(from, to, Math.Clamp(amount, 0, 1));

    private static Bitmap CreatePixelArt(params string[] rows)
        => Bitmap.Create(new Size32(rows[0].Length, rows.Length), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, rows, static (bytes, rows) =>
        {
            var pixels = MemoryMarshal.Cast<byte, ColorRgba8>(bytes);
            for (var i = 0; i < pixels.Length; i++)
            {
                pixels[i] = rows[i / rows[0].Length][i % rows[0].Length] switch
                {
                    '#' => (ColorRgba8)Colors.MediumSlateBlue,
                    'o' => (ColorRgba8)Colors.MidnightBlue,
                    'n' => (ColorRgba8)Colors.DeepPink,
                    '-' => (ColorRgba8)Colors.Lavender,
                    _ => default,
                };
            }
        });
}
