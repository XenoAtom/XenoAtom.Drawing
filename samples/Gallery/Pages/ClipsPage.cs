using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

namespace Gallery.Pages;

/// <summary>What is drawn in a clip can only be seen inside of its shape, or outside of it.</summary>
internal sealed class ClipsPage : Page
{
    private readonly Bitmap _photo = SampleImages.Landscape;
    private readonly GeometryPath _flower = CreateFlower(new PointF64(312, 148), petals: 7, radius: 68);
    private readonly GeometryPath _word;
    private readonly Picture _captions = Captions.Create("Clips",
        ("Clip: a rounded rectangle", 116, 228), ("a path", 312, 228), ("one in another one", 498, 228), ("ClipOut: a hole", 684, 228),
        ("The outlines of a text", 230, 440), ("A shadow with ClipOut: nothing of it lies below the glass", 590, 440));

    public ClipsPage()
    {
        using var builder = new TextLayoutBuilder(Fonts.Fallback);
        var layout = builder.Append("CLIP", new TextStyle(Fonts.GetSans(150, 900))).Build();
        var path = new PathBuilder();
        foreach (ref readonly var run in layout.Runs)
        {
            path.AddGlyphs(run.Glyphs!);
        }
        _word = new PathBuilder().AddPath(path.Build(), Matrix3x2F64.CreateTranslation(230 - layout.Width / 2, 340 - layout.Height / 2)).Build();
    }

    public override void Draw(PictureRecorder recorder, double seconds)
    {
        recorder.Draw(_captions);

        using (recorder.Clip(new RoundedRectF64(new RectF64(32, 80, 200, 216), 28)))
        {
            recorder.DrawImage(_photo, new RectF64(14, 80, 218, 216));
        }

        using (recorder.Clip(_flower))
        {
            recorder.DrawImage(_photo, new RectF64(210, 80, 414, 216));
        }

        // Both clips count
        using (recorder.Clip(new RoundedRectF64(new RectF64(414, 80, 550, 216), 68)))
        using (recorder.Clip(new RoundedRectF64(new RectF64(446, 80, 582, 216), 68)))
        {
            recorder.DrawImage(_photo, new RectF64(396, 80, 600, 216));
        }

        using (recorder.ClipOut(new RoundedRectF64(new RectF64(650, 114, 718, 182), 34)))
        {
            recorder.DrawImage(_photo, new RectF64(600, 80, 768, 216), new ImageOptions { Source = RectF64.FromSize(60, 0, 593, 480) });
        }

        using (recorder.Clip(_word))
        {
            for (var i = 0; i < 24; i++)
            {
                var color = Color.FromOklch(0.72f, 0.17f, i * 15);
                recorder.FillEllipse(new RectF64(230 - 260 + i * 9, 340 - 260 + i * 9, 230 + 260 - i * 9, 340 + 260 - i * 9), color);
            }
        }

        // A sheet of glass over stripes
        for (var i = 0; i < 8; i++)
        {
            recorder.StrokeLine(new(430 + i * 40, 270), new(470 + i * 40, 430), new Stroke(10), Colors.LightSkyBlue);
        }
        var glass = new RoundedRectF64(new RectF64(480, 290, 700, 410), 18);
        using (recorder.ClipOut(glass))
        {
            recorder.DrawShadow(glass, new Shadow { Color = Colors.MidnightBlue.WithAlpha(0.45f), Offset = new SizeF64(0, 6), Blur = 22 });
        }
        recorder.FillRoundedRect(glass, Colors.White.WithAlpha(0.6f));
        recorder.StrokeRoundedRect(glass, new Stroke(1.5), Colors.White);
    }

    private static GeometryPath CreateFlower(PointF64 center, int petals, double radius)
    {
        var path = new PathBuilder().MoveTo(center);
        for (var i = 0; i < petals; i++)
        {
            var angle = i * Math.Tau / petals;
            var step = Math.PI / petals * 1.7;
            path.CubicTo(At(angle - step), At(angle + step), center);
        }
        return path.Close().Build();

        PointF64 At(double angle) => new(center.X + Math.Cos(angle) * radius * 1.55, center.Y + Math.Sin(angle) * radius * 1.55);
    }
}
