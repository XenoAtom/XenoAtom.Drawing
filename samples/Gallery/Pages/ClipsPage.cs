using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

namespace Gallery.Pages;

/// <summary>What is drawn in a clip can only be seen inside of its shape, or outside of it.</summary>
internal sealed class ClipsPage : Page
{
    private readonly GeometryPath _flower = CreateFlower(petals: 7, radius: 74);
    private readonly GeometryPath _star = new PathBuilder().AddPolygon(CreateStar(72)).Build();
    private readonly GeometryPath _perforation = CreatePerforation(new RectF64(222, 285, 390, 415));
    private readonly GeometryPath _word;
    private readonly Picture _captions = Captions.Create("Clips", "`Clip` shows only what is inside of a shape, and `ClipOut` only what is outside of it",
        ("`Clip`: a rounded rectangle", 118, 238), ("a path", 306, 238), ("with a matrix", 494, 238), ("one in another one", 682, 238),
        ("`FillRule.EvenOdd`", 118, 432), ("`ClipOut`: holes at the edge", 306, 432), ("the outlines of a text", 494, 432), ("`ClipOut`: no shadow below glass", 682, 432));

    public ClipsPage()
    {
        using var builder = new TextLayoutBuilder(Fonts.Fallback);
        var layout = builder.Append("SEA", new TextStyle(Fonts.GetDisplay(92, 900))).Build();
        _word = new PathBuilder().AddGlyphs(layout.Runs[0].Glyphs!).Build();
        _word = _word.Transform(Matrix3x2F64.CreateFromRects(_word.Bounds, new RectF64(408, 292, 580, 408)));
    }

    public override void Draw(PictureRecorder recorder, double seconds)
    {
        recorder.Draw(_captions);

        using (recorder.Clip(new RoundedRectF64(GetCell(0), 36)))
        {
            DrawPhoto(recorder, SampleImages.Forest, GetCell(0));
        }
        using (recorder.Clip(_flower, Matrix3x2F64.CreateTranslation(306, 157)))
        {
            DrawPhoto(recorder, SampleImages.Balloons, GetCell(1));
        }

        // The matrix turns the clip. What is drawn in it stays as it is
        using (recorder.Clip(new RoundedRectF64(new RectF64(-70, -46, 70, 46), 10), Matrix3x2F64.CreateRotation(-0.3) * Matrix3x2F64.CreateTranslation(494, 157)))
        {
            DrawPhoto(recorder, SampleImages.Dunes, GetCell(2));
        }

        // Both circles count
        using (recorder.Clip(new RoundedRectF64(GetCircle(new(654, 157), 72), 72)))
        using (recorder.Clip(new RoundedRectF64(GetCircle(new(710, 157), 72), 72)))
        {
            DrawPhoto(recorder, SampleImages.Beach, GetCell(3));
        }

        using (recorder.Clip(_star, FillRule.EvenOdd, Matrix3x2F64.CreateTranslation(118, 356)))
        {
            DrawPhoto(recorder, SampleImages.City, GetCell(4));
        }

        // A stamp: its paper has holes at the edge
        using (recorder.ClipOut(_perforation))
        {
            var paper = new RectF64(222, 285, 390, 415);
            recorder.FillRect(paper, Colors.White);
            recorder.DrawImage(SampleImages.Landscape, paper.Deflate(11));
        }

        using (recorder.Clip(_word))
        {
            DrawPhoto(recorder, SampleImages.Beach, GetCell(6));
        }

        // The stripes lie on the ground at the round corners. The layer lets the clip cut both once, so the ground does not shine through there.
        // The shadow of a pane would make it dark, because one can look through it
        using (recorder.Clip(new RoundedRectF64(GetCell(7), 14)))
        using (recorder.Layer(new LayerOptions { IsCutOnce = true }))
        {
            recorder.FillRect(GetCell(7), Color.Parse("#ffd9a0"));
            for (var i = 0; i < 9; i++)
            {
                recorder.StrokeLine(new(560 + i * 30, 430), new(620 + i * 30, 270), new Stroke(13), Palette.Coral);
            }
            var pane = new RoundedRectF64(new RectF64(628, 314, 736, 398), 14);
            using (recorder.ClipOut(pane))
            {
                recorder.DrawShadow(pane, new Shadow { Color = Color.Parse("#4a1230").WithAlpha(0.6), Offset = new SizeF64(0, 8), Blur = 20 });
            }
            recorder.FillRoundedRect(pane, Colors.White.WithAlpha(0.45));
            recorder.StrokeRoundedRect(pane.Deflate(0.75), new Stroke(1.5), Colors.White.WithAlpha(0.8));
        }
    }

    private static RectF64 GetCell(int index) => RectF64.FromSize(32 + index % 4 * 188, 84 + index / 4 * 194, 172, 146);

    // The photo is wider than the cell. The clip around it cuts what is too much
    private static void DrawPhoto(PictureRecorder recorder, Bitmap photo, RectF64 cell) => recorder.DrawImage(photo, RectF64.FromSize(cell.Center.X - 109.5, cell.Top, 219, 146));

    private static GeometryPath CreateFlower(int petals, double radius)
    {
        var path = new PathBuilder().MoveTo(PointF64.Zero);
        for (var i = 0; i < petals; i++)
        {
            var angle = i * Math.Tau / petals - Math.PI / 2;
            var step = Math.PI / petals * 1.7;
            path.CubicTo(At(angle - step), At(angle + step), PointF64.Zero);
        }
        return path.Close().Build();

        PointF64 At(double angle) => new(Math.Cos(angle) * radius * 1.55, Math.Sin(angle) * radius * 1.55);
    }

    // To the corner after the next one, so that the lines cross each other
    private static PointF64[] CreateStar(double radius)
        => [.. from i in Enumerable.Range(0, 5) let angle = i * 2 * Math.Tau / 5 select new PointF64(Math.Sin(angle) * radius, 6 - Math.Cos(angle) * radius)];

    private static GeometryPath CreatePerforation(RectF64 paper)
    {
        const double Step = 10.8;
        var path = new PathBuilder();
        for (var x = paper.Left + 3; x < paper.Right; x += Step)
        {
            path.AddEllipse(GetCircle(new(x, paper.Top), 3.4)).AddEllipse(GetCircle(new(x, paper.Bottom), 3.4));
        }
        for (var y = paper.Top + 11; y < paper.Bottom - 5; y += Step)
        {
            path.AddEllipse(GetCircle(new(paper.Left, y), 3.4)).AddEllipse(GetCircle(new(paper.Right, y), 3.4));
        }
        return path.Build();
    }
}
