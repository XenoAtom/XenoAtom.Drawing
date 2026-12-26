using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

namespace Gallery.Pages;

/// <summary>A music player: the cover is also the blurred ground, and what lies on it is glass.</summary>
internal sealed class MusicPlayerPage : Page
{
    private readonly PictureRecorder _recorder = new();
    private readonly TextPen _pen;
    private readonly Picture _picture;

    public MusicPlayerPage()
    {
        _pen = new TextPen(_recorder);
        var cover = CreateCover();

        // The ground is the cover, enlarged and blurred. The clip keeps the page from being blurred at its edges
        using (_recorder.Clip(new RectF64(0, 0, Width, Height)))
        using (_recorder.Layer(new LayerOptions { Blur = 90, ColorMatrix = ColorMatrix.CreateSaturation(1.3) }))
        {
            _recorder.Draw(cover, Matrix3x2F64.CreateScale(1000 / 270.0) * Matrix3x2F64.CreateTranslation(-100, -300));
        }
        _recorder.FillRect(new RectF64(0, 0, Width, Height), new LinearGradient(new(0, 0), new(0, Height), Color.Parse("#0b0a26").WithAlpha(0.25), Color.Parse("#0b0a26").WithAlpha(0.72)));

        DrawCover(cover, new RectF64(48, 44, 318, 314));
        DrawSong();
        DrawList(new RectF64(540, 44, 752, 314));
        DrawWave(new RectF64(48, 344, 752, 404));
        DrawControls(new PointF64(400, 456));
        _picture = _recorder.Finish();
        _pen.Dispose();
    }

    public override Color Background { get; } = Color.Parse("#17123d");

    public override void Draw(PictureRecorder recorder, double seconds) => recorder.Draw(_picture);

    /// <summary>Records the cover, 270 × 270 units: paper lanterns that rise from a lake.</summary>
    private static Picture CreateCover()
    {
        var recorder = new PictureRecorder();
        var bounds = new RectF64(0, 0, 270, 270);
        using (recorder.Clip(bounds))
        {
            recorder.FillRect(bounds, new LinearGradient(new(0, 0), new(0, 270), [new(0, Color.Parse("#14104a")), new(0.45, Color.Parse("#5b2a86")), new(0.72, Color.Parse("#d8497f")), new(0.73, Color.Parse("#3a1b63")), new(1, Color.Parse("#120c3a"))]));
            recorder.Fill(Scenery.CreateRidge([new(-5, 176), new(50, 150), new(110, 184), new(180, 158), new(275, 180)], 197, 0.25, 3), Color.Parse("#4a2272"));

            var random = new Random(21);
            for (var i = 0; i < 70; i++)
            {
                recorder.FillEllipse(GetCircle(new(270 * random.NextDouble(), 130 * random.NextDouble()), 0.3 + 0.6 * random.NextDouble()), Colors.White.WithAlpha(0.3 + 0.6 * random.NextDouble()));
            }

            var lantern = GeometryPath.Parse("M-9-13C-14-6-13 6-8 14H8C13 6 14-6 9-13Z");
            for (var i = 0; i < 24; i++)
            {
                var depth = i / 23.0;
                PointF64 place = new(18 + 234 * random.NextDouble(), 22 + 150 * random.NextDouble());
                var size = 0.25 + 1.35 * depth * depth;
                Draw(place, size, 0.75 + 0.25 * depth);

                // Its light on the water
                using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.Plus, Blur = 2 }))
                {
                    recorder.FillEllipse(RectF64.FromSize(place.X - 7 * size, 208 + 50 * depth, 14 * size, 2 + 2 * size), Color.Parse("#ff9a4d").WithAlpha(0.6));
                }
            }

            void Draw(PointF64 place, double size, double strength)
            {
                using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.Plus }))
                {
                    recorder.FillEllipse(GetCircle(place, 46 * size), Scenery.CreateGlow(place, 46 * size, Color.Parse("#ff8a3d").WithAlpha(0.7 * strength)));
                }
                var transform = Matrix3x2F64.CreateScale(size) * Matrix3x2F64.CreateTranslation(place.X, place.Y);
                recorder.Fill(lantern, new RadialGradient(new(0, 9), 26, [new(0, Color.Parse("#fffbd8")), new(0.45, Color.Parse("#ffc14f")), new(1, Color.Parse("#f0602f"))]), transform);
                recorder.FillRoundedRect(new RoundedRectF64(new RectF64(-8, 12.5, 8, 15.5), 1.5), Color.Parse("#8a2d2a"), transform);
            }
        }
        return recorder.Finish();
    }

    private void DrawCover(Picture cover, RectF64 bounds)
    {
        var frame = new RoundedRectF64(bounds, 16);
        _recorder.DrawShadow(frame, new Shadow { Color = Colors.Black.WithAlpha(0.5), Offset = new SizeF64(0, 18), Blur = 46 });
        using (_recorder.Clip(frame))
        {
            _recorder.Draw(cover, Matrix3x2F64.CreateTranslation(bounds.Left, bounds.Top));
        }
        _recorder.StrokeRoundedRect(frame.Deflate(0.5), new Stroke(1), Colors.White.WithAlpha(0.18));
    }

    private void DrawSong()
    {
        _pen.Write("NOW PLAYING", new TextStyle(Fonts.GetSans(9.5, 700), Color.Parse("#ffc79a")) { LetterSpacing = 1.6 }, 346, 58);
        _pen.Write("Paper", Fonts.GetDisplay(42, 700), Colors.White, 344, 76);
        _pen.Write("Lanterns", Fonts.GetDisplay(42, 700), Colors.White, 344, 120);
        _pen.Write("The Quiet Orbit", Fonts.GetSans(14.5, 550), Colors.White.WithAlpha(0.92), 346, 182);
        _pen.Write("Songs for a Slow Moon", Fonts.GetSans(12), Colors.White.WithAlpha(0.65), 346, 204);

        // What kind of music it is
        double x = 346;
        foreach (var text in (ReadOnlySpan<string>)["Ambient", "Piano"])
        {
            var width = TextLayout.Create(text, new TextStyle(Fonts.GetSans(10.5, 550))).Width + 20;
            _recorder.FillRoundedRect(new RoundedRectF64(RectF64.FromSize(x, 238, width, 22), 11), Colors.White.WithAlpha(0.14));
            _pen.Write(text, Fonts.GetSans(10.5, 550), Colors.White, x + 10, 242);
            x += width + 8;
        }
        _recorder.Fill(GeometryPath.Parse("M12 21C5 15.5 2 12 2 8.2A5.2 5.2 0 0 1 12 6A5.2 5.2 0 0 1 22 8.2C22 12 19 15.5 12 21Z"), Palette.Coral, Matrix3x2F64.CreateScale(0.92) * Matrix3x2F64.CreateTranslation(345, 281));
        _pen.Write("2,431", Fonts.GetSans(12, 550), Colors.White.WithAlpha(0.8), 374, 284);
    }

    private void DrawList(RectF64 bounds)
    {
        var pane = new RoundedRectF64(bounds, 16);
        _recorder.DrawBackdrop(pane, new Backdrop { Blur = 24 });
        _recorder.FillRoundedRect(pane, Colors.White.WithAlpha(0.11));
        _recorder.StrokeRoundedRect(pane.Deflate(0.5), new Stroke(1), new LinearGradient(bounds.TopLeft, bounds.BottomRight, Colors.White.WithAlpha(0.4), Colors.White.WithAlpha(0.05)));
        _pen.Write("Up next", Fonts.GetSans(12.5, 650), Colors.White, bounds.Left + 16, bounds.Top + 13);

        (string Name, string Artist, string Length)[] songs = [("Paper Lanterns", "The Quiet Orbit", "4:12"), ("Harbour Lights", "Nine Small Boats", "3:47"), ("Slow Rain", "Fern & Folk", "5:03"), ("Glass Garden", "The Quiet Orbit", "2:58"), ("Last Tram Home", "Velvet Atlas", "4:36")];
        for (var i = 0; i < songs.Length; i++)
        {
            var top = bounds.Top + 40 + i * 44;
            if (i == 0)
            {
                _recorder.FillRoundedRect(new RoundedRectF64(new RectF64(bounds.Left + 7, top, bounds.Right - 7, top + 42), 10), Colors.White.WithAlpha(0.14));
            }
            DrawSmallCover(i, RectF64.FromSize(bounds.Left + 14, top + 6, 30, 30));
            _pen.Write(songs[i].Name, Fonts.GetSans(11.5, 600), Colors.White, bounds.Left + 54, top + 5);
            _pen.Write(songs[i].Artist, Fonts.GetSans(10), Colors.White.WithAlpha(0.65), bounds.Left + 54, top + 21);
            if (i == 0)
            {
                for (var bar = 0; bar < 4; bar++)
                {
                    var height = 5 + (bar * 7 + 4) % 11;
                    _recorder.FillRoundedRect(new RoundedRectF64(RectF64.FromSize(bounds.Right - 34 + bar * 4.5, top + 28 - height, 2.5, height), 1.2), Color.Parse("#ffc79a"));
                }
            }
            else
            {
                _pen.Write(songs[i].Length, Fonts.GetSans(10), Colors.White.WithAlpha(0.65), bounds.Right - 16, top + 13, 1);
            }
        }
    }

    private void DrawSmallCover(int index, RectF64 bounds)
    {
        using (_recorder.Clip(new RoundedRectF64(bounds, 6)))
        {
            var place = Matrix3x2F64.CreateTranslation(bounds.Left, bounds.Top);
            _recorder.FillRect(bounds, new LinearGradient(bounds.TopLeft, bounds.BottomRight, Color.FromOklch(0.72, 0.16, 40 + index * 75), Color.FromOklch(0.42, 0.16, 330 + index * 75)));
            for (var i = 0; i < 4; i++)
            {
                switch (index)
                {
                    case 0: _recorder.FillEllipse(GetCircle(new(6 + i * 6, 22 - i * 5), 2 + i), Color.Parse("#ffe6a8").WithAlpha(0.9), place); break;
                    case 1: _recorder.FillRect(RectF64.FromSize(4 + i * 6.5, 20 - i % 2 * 7, 3.5, 20), Colors.White.WithAlpha(0.75), place); break;
                    case 2: _recorder.StrokeLine(new(5 + i * 7, 6), new(1 + i * 7, 25), new Stroke(1.5) { Cap = LineCap.Round }, Colors.White.WithAlpha(0.8), place); break;
                    case 3: _recorder.StrokeEllipse(GetCircle(new(15, 15), 3 + i * 3.5), new Stroke(1.3), Colors.White.WithAlpha(0.8), place); break;
                    default: _recorder.StrokeLine(new(0, 9 + i * 5), new(30, 4 + i * 7), new Stroke(1.3), Colors.White.WithAlpha(0.8), place); break;
                }
            }
        }
    }

    private void DrawWave(RectF64 bounds)
    {
        // The part that was played is brighter. Below the line, the same wave is smaller
        const int Count = 176;
        const double Played = 0.38;
        var paint = new LinearGradient(bounds.TopLeft, bounds.TopRight, [new(0, Color.Parse("#ffd08a")), new(Played, Color.Parse("#ff6f91")), new(1, Color.Parse("#ff6f91"))]);
        var random = new Random(31);
        for (var i = 0; i < Count; i++)
        {
            var share = (double)i / Count;
            var loud = 0.25 + 0.75 * Math.Pow(Math.Sin(share * Math.PI), 0.7) * (0.55 + 0.45 * Math.Sin(share * 23));
            var height = Math.Max(2.5, 42 * loud * (0.35 + 0.65 * random.NextDouble()));
            var x = bounds.Left + share * bounds.Width;
            var isPlayed = share < Played;
            _recorder.FillRoundedRect(new RoundedRectF64(RectF64.FromSize(x, bounds.Top + 42 - height, 2.4, height), 1.2), isPlayed ? paint : Colors.White.WithAlpha(0.42));
            _recorder.FillRoundedRect(new RoundedRectF64(RectF64.FromSize(x, bounds.Top + 44, 2.4, height * 0.36), 1.2), isPlayed ? new Paint(paint).MultiplyOpacity(0.4) : Colors.White.WithAlpha(0.18));
        }
        var now = bounds.Left + Played * bounds.Width;
        _recorder.FillRoundedRect(new RoundedRectF64(new RectF64(now - 1, bounds.Top - 4, now + 1, bounds.Top + 62), 1), Colors.White);
        _recorder.FillEllipse(GetCircle(new(now, bounds.Top - 4), 4), Colors.White);
        _pen.Write("1:36", Fonts.GetSans(10.5, 600), Colors.White, bounds.Left, bounds.Bottom + 6);
        _pen.Write("4:12", Fonts.GetSans(10.5), Colors.White.WithAlpha(0.7), bounds.Right, bounds.Bottom + 6, 1);
    }

    private void DrawControls(PointF64 center)
    {
        var button = new RoundedRectF64(GetCircle(center, 26), 26);
        _recorder.DrawShadow(button, new Shadow { Color = Color.Parse("#ff6f91").WithAlpha(0.55), Offset = new SizeF64(0, 6), Blur = 24 });
        _recorder.FillRoundedRect(button, Colors.White);
        foreach (var side in (ReadOnlySpan<double>)[-1, 1])
        {
            _recorder.FillRoundedRect(new RoundedRectF64(RectF64.FromSize(center.X + side * 5.5 - 2.5, center.Y - 10, 5, 20), 1.5), Color.Parse("#2a1a55"));

            // To the song before, and to the next one
            var place = Matrix3x2F64.CreateScale(side, 1) * Matrix3x2F64.CreateTranslation(center.X + side * 58, center.Y);
            _recorder.Fill(GeometryPath.Parse("M-8-9 6 0-8 9ZM6-9H9.5V9H6Z"), Colors.White, place);
        }
        var line = new Stroke(1.8) { Cap = LineCap.Round, Join = LineJoin.Round };
        _recorder.Stroke(GeometryPath.Parse("M-9-5H-5L4 5H9M-9 5H-5L-3 3M2-3 4-5H9M6-8 9-5 6-2M6 2 9 5 6 8"), line, Color.Parse("#ffc79a"), Matrix3x2F64.CreateTranslation(center.X - 108, center.Y));
        _recorder.Stroke(GeometryPath.Parse("M-9 1V-1A4 4 0 0 1-5-5H8M5-8 8-5 5-2M9-1V1A4 4 0 0 1 5 5H-8M-5 2-8 5-5 8"), line, Colors.White.WithAlpha(0.7), Matrix3x2F64.CreateTranslation(center.X + 108, center.Y));

        // How loud it is
        _recorder.Fill(GeometryPath.Parse("M-8-3H-4L1-7V7L-4 3H-8Z"), Colors.White.WithAlpha(0.8), Matrix3x2F64.CreateTranslation(632, center.Y));
        _recorder.Stroke(GeometryPath.Parse("M4-3.5A5 5 0 0 1 4 3.5M7-6.5A9.5 9.5 0 0 1 7 6.5"), line, Colors.White.WithAlpha(0.8), Matrix3x2F64.CreateTranslation(632, center.Y));
        _recorder.FillRoundedRect(new RoundedRectF64(new RectF64(652, center.Y - 2, 752, center.Y + 2), 2), Colors.White.WithAlpha(0.25));
        _recorder.FillRoundedRect(new RoundedRectF64(new RectF64(652, center.Y - 2, 720, center.Y + 2), 2), Colors.White);
        _recorder.FillEllipse(GetCircle(new(720, center.Y), 5.5), Colors.White);

        _pen.Write("Bedroom speaker", Fonts.GetSans(11, 550), Colors.White.WithAlpha(0.85), 72, center.Y - 8);
        _recorder.StrokeRoundedRect(new RoundedRectF64(RectF64.FromSize(49, center.Y - 9, 13, 18), 3), new Stroke(1.5), Colors.White.WithAlpha(0.85));
        _recorder.FillEllipse(GetCircle(new(55.5, center.Y + 2.5), 3), Colors.White.WithAlpha(0.85));
    }
}
