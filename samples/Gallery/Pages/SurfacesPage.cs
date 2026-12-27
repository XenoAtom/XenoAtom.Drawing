using XenoAtom.Drawing;

namespace Gallery.Pages;

/// <summary>Three moments of the same drawing. A snapshot gives the other two fish.</summary>
internal sealed class SurfacesPage : Page
{
    private static readonly Rect32 s_area = new(0, 0, 432, 680);
    private readonly Picture _captions = Captions.Create("Surfaces", "Each recording adds to the same `DrawingSurface`. A `Snapshot` keeps the fish to draw again.",
        ("water behind the first fish", 148, 446), ("two copies of the snapshot", 400, 446), ("lilies and ripples on top", 652, 446));
    private readonly Bitmap[] _stages = MakePond();

    public override void Draw(PictureRecorder recorder, double seconds)
    {
        for (var i = 0; i < _stages.Length; i++)
        {
            var left = 32 + 252 * i;
            DrawCard(recorder, RectF64.FromSize(left, 84, 232, 386));
            var area = RectF64.FromSize(left + 8, 92, 216, 340);
            using var clip = recorder.Clip(new RoundedRectF64(area, 8));
            recorder.DrawImage(_stages[i], area);
        }
        recorder.Draw(_captions);
    }

    private static Bitmap[] MakePond()
    {
        var renderer = new BitmapRenderer();
        using var pond = renderer.CreateSurface(s_area.Size);
        var recorder = new PictureRecorder();
        var stages = new Bitmap[3];
        var bytes = new byte[s_area.Width * s_area.Height * 4];

        recorder.Draw(Koi(), Matrix3x2F64.CreateRotation(-0.49) * Matrix3x2F64.CreateTranslation(155, 296));
        DrawPart();
        using var saved = pond.Snapshot();

        // Put the water behind the fish. The snapshot still has a transparent background.
        using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.DestinationOver }))
        {
            recorder.FillRect(s_area, new LinearGradient(new(0, 0), new(300, 680),
                [new(0, Color.Parse("#10a9ac")), new(0.52, Color.Parse("#11547e")), new(1, Color.Parse("#141d52"))]));
            for (var i = 0; i < 38; i++)
            {
                var x = (i * 103 + 37) % 432;
                var y = (i * 173 + 11) % 680;
                recorder.FillEllipse(GetCircle(new(x, y), 1.5 + i % 4), Colors.White.WithAlpha(0.12));
            }
            Ripples(recorder, new(355, 124), 95);
            Ripples(recorder, new(32, 492), 128);
        }
        DrawPart();
        stages[0] = Read();

        foreach (var (scale, angle, x, y) in new[] { (0.73, 2.98, 312, 286), (0.47, 1.75, 120, 539) })
        {
            var place = Matrix3x2F64.CreateTranslation(-155, -296) * Matrix3x2F64.CreateScale(scale)
                * Matrix3x2F64.CreateRotation(angle) * Matrix3x2F64.CreateTranslation(x, y);
            recorder.DrawImage(saved, s_area, place);
        }
        DrawPart();
        stages[1] = Read();

        Ripples(recorder, new(340, 575), 110);
        Ripples(recorder, new(93, 128), 56);
        Leaf(recorder, new(46, 28), 66, 0.4);
        Leaf(recorder, new(150, 8), 44, -0.5);
        Leaf(recorder, new(418, 472), 58, 2.2);
        Leaf(recorder, new(368, 605), 92, 3.6);
        Leaf(recorder, new(245, 674), 52, -1.1);
        Blossom(recorder, new(324, 559), 59);
        Blossom(recorder, new(106, 49), 36);
        DrawPart();
        stages[2] = Read();
        return stages;

        void DrawPart()
        {
            if (!pond.Render(recorder).IsComplete) throw new InvalidOperationException("The pond could not be drawn.");
            recorder.Clear();
        }

        // A Gallery page can be shown with either renderer, so keep the three moments as bitmaps.
        Bitmap Read()
        {
            using var read = pond.BeginRead(s_area, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
            read.CopyTo(bytes);
            return new(s_area.Size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, bytes);
        }
    }

    private static Picture Koi()
    {
        var recorder = new PictureRecorder();
        var ink = Color.Parse("#1a2549");
        var red = Color.Parse("#ff5232");
        var ivory = Color.Parse("#fff5d5");
        var tail = GeometryPath.Parse("M22 117 C-2 157 -51 142 -76 180 Q-47 169 -27 186 Q-30 214 -14 236 C-20 174 47 175 43 112 Z");
        var body = GeometryPath.Parse("M0 -187 C63 -187 58 -84 32 -14 S70 93 33 142 C5 93 -41 61 -49 -25 S-58 -187 0 -187 Z");
        recorder.Fill(tail, ivory.WithAlpha(0.86));
        var fin = GeometryPath.Parse("M-37 -86 Q-115 -70 -85 -6 Q-55 -13 -38 -48 Z");
        foreach (var side in new[] { 1, -1 })
        {
            var place = Matrix3x2F64.CreateScale(side, 1);
            recorder.Fill(fin, ivory.WithAlpha(0.78), place);
            for (var i = 0; i < 5; i++)
            {
                recorder.StrokeLine(new(-38, -75), new(-81 + i * 7, -15 - i * 5), new Stroke(2), red.WithAlpha(0.4), place);
            }
        }
        recorder.Fill(body, new LinearGradient(new(-55, 0), new(49, 0), [new(0, Color.Parse("#ffbc80")), new(0.55, ivory), new(1, Colors.White)]));
        using (recorder.Clip(body))
        {
            recorder.FillEllipse(new(-35, -196, 39, -123), red);
            recorder.Fill(GeometryPath.Parse("M-63 -140 Q28 -101 12 -79 T-18 -14 L-70 -2 Z"), red);
            recorder.FillEllipse(new(22, -85, 68, 0), ink);
            recorder.FillEllipse(new(-66, -21, -19, 42), ink);
            recorder.FillEllipse(new(-11, 6, 62, 92), red);
            recorder.FillEllipse(new(8, 103, 53, 146), red);
            recorder.FillEllipse(GetCircle(new(4, -39), 11), red);
            recorder.FillEllipse(GetCircle(new(19, -97), 7), ink);
            recorder.Fill(GeometryPath.Parse("M-6 -86 Q-29 -2 17 51 Q-4 -11 -6 -86 Z"), Colors.White.WithAlpha(0.54));
        }
        foreach (var x in new[] { -37, 37 })
        {
            recorder.FillEllipse(GetCircle(new(x, -148), 6), ink);
            recorder.FillEllipse(GetCircle(new(x + 1, -150), 2), Colors.White);
        }
        return recorder.Finish();
    }

    private static void Ripples(PictureRecorder recorder, PointF64 center, double radius)
    {
        foreach (var scale in new[] { 0.55, 0.83, 1 })
        {
            recorder.StrokeEllipse(GetCircle(center, radius * scale), new Stroke(2), Colors.White.WithAlpha(0.26));
        }
    }

    private static void Leaf(PictureRecorder recorder, PointF64 center, double radius, double angle)
    {
        var place = Matrix3x2F64.CreateRotation(angle) * Matrix3x2F64.CreateTranslation(center.X, center.Y);
        using var cut = recorder.ClipOut(GeometryPath.Parse("M0 0 L120 -36 V12 Z"), place);
        recorder.FillEllipse(GetCircle(center, radius), new LinearGradient(new(center.X, center.Y - radius), new(center.X, center.Y + radius),
            Color.Parse("#b4df76"), Color.Parse("#1ab28a")));
        for (var i = 1; i < 12; i++)
        {
            recorder.StrokeLine(new(0, 0), new(radius * 0.85, 0), new Stroke(2), Colors.White.WithAlpha(0.24),
                Matrix3x2F64.CreateRotation(i * Math.Tau / 12) * place);
        }
    }

    private static void Blossom(PictureRecorder recorder, PointF64 center, double radius)
    {
        var petal = GeometryPath.Parse("M0 0 Q-34 -40 0 -61 Q34 -40 0 0");
        for (var i = 0; i < 16; i++)
        {
            var place = Matrix3x2F64.CreateScale(radius / (i < 8 ? 60 : 90)) * Matrix3x2F64.CreateRotation(i * Math.PI / 4 + (i < 8 ? 0 : Math.PI / 8))
                * Matrix3x2F64.CreateTranslation(center.X, center.Y);
            recorder.Fill(petal, i < 8 ? Color.Parse("#ff92ae") : Color.Parse("#fff1ee"), place);
        }
        recorder.FillEllipse(GetCircle(center, radius * 0.24), Palette.Amber);
    }
}
