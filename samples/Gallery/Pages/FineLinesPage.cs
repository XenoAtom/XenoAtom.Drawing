using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

namespace Gallery.Pages;

/// <summary>A banknote of an invented city: thousands of lines that are thinner than a pixel, letters of a tenth of a millimeter, and a lens over them.</summary>
internal sealed class FineLinesPage : Page
{
    private static readonly Color s_paper = Color.Parse("#f3efe2");
    private static readonly Color s_green = Color.Parse("#0f5a52");
    private static readonly Color s_blue = Color.Parse("#23407f");
    private static readonly Color s_red = Color.Parse("#a63446");

    private readonly Picture _picture;

    public FineLinesPage()
    {
        var recorder = new PictureRecorder();
        var note = CreateNote();
        recorder.Draw(note);
        DrawLens(recorder, note);
        _picture = recorder.Finish();
    }

    public override Color Background => s_paper;

    public override void Draw(PictureRecorder recorder, double seconds) => recorder.Draw(_picture);

    private static void DrawLens(PictureRecorder recorder, Picture note)
    {
        // The lens draws the same picture again, seven times as large. So its lines are as sharp as before
        PointF64 lens = new(650, 346), target = new(496, 422);
        const double Zoom = 7, Radius = 98;
        recorder.DrawShadow(new RoundedRectF64(GetCircle(lens, Radius + 8), Radius + 8), new Shadow { Color = Color.Parse("#1c1a12").WithAlpha(0.55), Offset = new SizeF64(6, 16), Blur = 36 });
        var place = Matrix3x2F64.CreateTranslation(lens.X, lens.Y);
        var handle = GeometryPath.Parse("M74 74 112 112");
        recorder.Stroke(handle, new Stroke(26) { Cap = LineCap.Round }, Color.Parse("#2a2320"), place);
        recorder.Stroke(handle, new Stroke(8) { Cap = LineCap.Round }, Colors.White.WithAlpha(0.18), place * Matrix3x2F64.CreateTranslation(3, -4));
        using (recorder.Clip(new RoundedRectF64(GetCircle(lens, Radius), Radius)))
        {
            recorder.FillEllipse(GetCircle(lens, Radius), s_paper);
            recorder.Draw(note, Matrix3x2F64.CreateTranslation(-target.X, -target.Y) * Matrix3x2F64.CreateScale(Zoom) * place);
            recorder.FillEllipse(GetCircle(lens, Radius), new RadialGradient(lens, Radius, [new(0, Colors.Transparent), new(0.8, Colors.Transparent), new(1, Color.Parse("#1c2a40").WithAlpha(0.35))]));
        }
        recorder.StrokeEllipse(GetCircle(lens, Radius + 4), new Stroke(9), new LinearGradient(new(lens.X - 80, lens.Y - 80), new(lens.X + 80, lens.Y + 80), [new(0, Color.Parse("#f7e3b0")), new(0.35, Color.Parse("#b98a3c")), new(0.6, Color.Parse("#f2d58f")), new(1, Color.Parse("#7d5a22"))]));
        recorder.StrokeEllipse(GetCircle(target, Radius / Zoom), new Stroke(1.2), s_red);
    }

    private static Picture CreateNote()
    {
        var recorder = new PictureRecorder();
        using var pen = new TextPen(recorder);
        recorder.FillRect(new RectF64(0, 0, Width, Height), s_paper);

        // The ground: waves in three colors that go over into each other
        var paint = new LinearGradient(new(0, 0), new(Width, 0), [new(0, s_green.WithAlpha(0.5)), new(0.5, s_blue.WithAlpha(0.45)), new(1, s_red.WithAlpha(0.45))]);
        for (var i = 0; i < 94; i++)
        {
            var wave = new PathBuilder();
            for (double x = 0; x <= Width; x += 8)
            {
                var y = 14 + i * 5 + 9 * Math.Sin(x * 0.016 + i * 0.09) + 5 * Math.Sin(x * 0.043 - i * 0.16);
                _ = x == 0 ? wave.MoveTo(new(x, y)) : wave.LineTo(new(x, y));
            }
            recorder.Stroke(wave.Build(), new Stroke(0.35), paint);
        }

        // The medal at the left
        PointF64 medal = new(206, 248);
        recorder.FillEllipse(GetCircle(medal, 148), new RadialGradient(medal, 160, [new(0, s_paper), new(0.85, s_paper), new(1, s_paper.WithAlpha(0))]));
        DrawRosette(recorder, medal, 150, 24, 0.16, 36, s_green, 0.4);
        DrawRosette(recorder, medal, 116, 15, 0.24, 30, s_blue, 0.4);
        DrawRosette(recorder, medal, 74, 9, 0.38, 26, s_red, 0.4);
        DrawRosette(recorder, medal, 38, 7, 0.45, 14, s_green, 0.4);

        // The number: lines that become thicker inside of the digits
        var font = Fonts.GetDisplay(148, 800);
        var layout = TextLayout.Create("100", new TextStyle(font));
        var outline = new PathBuilder().AddGlyphs(layout.Runs[0].Glyphs!).Build();
        outline = outline.Transform(Matrix3x2F64.CreateTranslation(new PointF64(536, 142) - outline.Bounds.Center));
        var digits = outline.Bounds.Inflate(4);
        recorder.Fill(outline, s_paper);
        using (recorder.Clip(outline))
        {
            for (var y = digits.Top; y < digits.Bottom + 14; y += 1.6)
            {
                var share = Math.Min((y - digits.Top) / digits.Height, 1);
                recorder.StrokeLine(new(digits.Left, y), new(digits.Right, y - 14), new Stroke(0.3 + 1.1 * share), Color.Lerp(s_green, s_blue, share));
            }
        }
        StrokeOutside(recorder, outline, new Stroke(1), s_blue);

        pen.Write("BANK OF PORT LUMEN", new TextStyle(new Font(Fonts.Serif, 21, new FontOptions { Variations = [new FontVariation("wght", 600), new FontVariation("opsz", 30)] }), s_blue) { LetterSpacing = 3 }, 536, 38, 0.5);
        pen.Write("one hundred lumen", new Font(Fonts.SerifItalic, 25, new FontOptions { Variations = [new FontVariation("wght", 500)] }), s_green, 536, 212, 0.5);
        pen.Write("PL 2026 0451 77", new TextStyle(Fonts.GetMono(12), s_red) { LetterSpacing = 1.5 }, 60, 446);
        pen.Write("100", Fonts.GetDisplay(30, 800), s_blue, 56, 34);

        DrawSmallLetters(recorder, pen);
        DrawBorder(recorder);
        return recorder.Finish();
    }

    /// <summary>Draws many closed waves around a point. Each one is a bit turned against the one before it.</summary>
    private static void DrawRosette(PictureRecorder recorder, PointF64 center, double radius, int waves, double depth, int count, Color color, double width)
    {
        const int Steps = 480;
        Span<PointF64> points = stackalloc PointF64[Steps];
        for (var i = 0; i < count; i++)
        {
            var phase = i * Math.Tau / count;
            for (var step = 0; step < Steps; step++)
            {
                var angle = step * Math.Tau / Steps;
                var distance = radius * (1 - depth + depth * Math.Sin(waves * angle + phase) * (0.75 + 0.25 * Math.Sin(3 * angle + phase * 2)));
                points[step] = new(center.X + distance * Math.Cos(angle), center.Y + distance * Math.Sin(angle));
            }
            recorder.Stroke(new PathBuilder().AddPolygon(points).Build(), new Stroke(width), color.WithAlpha(0.85));
        }
    }

    /// <summary>Writes lines with letters that are 2 units high, and one that is even smaller.</summary>
    private static void DrawSmallLetters(PictureRecorder recorder, TextPen pen)
    {
        const string Words = "ONE HUNDRED LUMEN · PORT LUMEN · LIGHT IS FREE FOR ALL · ";
        var style = new TextStyle(Fonts.GetSans(2.6, 600), s_blue) { LetterSpacing = 0.12 };
        for (var i = 0; i < 9; i++)
        {
            recorder.FillRect(RectF64.FromSize(402, 404.6 + i * 4, 224, 0.12), s_green);
            pen.Write(i % 2 == 0 ? Words + Words : "· " + Words + Words, style with { Color = i % 3 == 0 ? s_red : i % 3 == 1 ? s_blue : s_green }, 402, 404.7 + i * 4);
        }
        recorder.StrokeRect(new RectF64(398, 402, 636, 443), new Stroke(0.5), s_blue);
    }

    private static void DrawBorder(PictureRecorder recorder)
    {
        // Two waves that cross each other, many times, between two frames
        var frame = new RectF64(14, 14, Width - 14, Height - 14);
        recorder.StrokeRect(frame, new Stroke(1.4), s_blue);
        recorder.StrokeRect(frame.Deflate(13), new Stroke(0.5), s_blue);
        for (var i = 0; i < 6; i++)
        {
            foreach (var side in (ReadOnlySpan<double>)[-1, 1])
            {
                DrawWave(new(frame.Left + 6.5, frame.Top + 6.5), new(frame.Right - 6.5, frame.Top + 6.5), side * (i + 1) * 0.85);
                DrawWave(new(frame.Right - 6.5, frame.Top + 6.5), new(frame.Right - 6.5, frame.Bottom - 6.5), side * (i + 1) * 0.85);
                DrawWave(new(frame.Right - 6.5, frame.Bottom - 6.5), new(frame.Left + 6.5, frame.Bottom - 6.5), side * (i + 1) * 0.85);
                DrawWave(new(frame.Left + 6.5, frame.Bottom - 6.5), new(frame.Left + 6.5, frame.Top + 6.5), side * (i + 1) * 0.85);
            }
        }

        void DrawWave(PointF64 from, PointF64 to, double height)
        {
            var length = PointF64.Distance(from, to);
            var along = (to - from) / length;
            var across = new SizeF64(-along.Height, along.Width);
            var count = Math.Round(length / 12);
            var path = new PathBuilder().MoveTo(from);
            for (double at = 1; at <= length; at++)
            {
                path.LineTo(from + along * at + across * (height * Math.Sin(at / length * count * Math.PI)));
            }
            recorder.Stroke(path.Build(), new Stroke(0.3), s_green);
        }
    }
}
