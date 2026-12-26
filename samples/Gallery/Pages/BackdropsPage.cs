using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

namespace Gallery.Pages;

/// <summary>Panes of glass that change what is behind them, as backdrop-filter of CSS does. Something moves there, so they change in each frame.</summary>
internal sealed class BackdropsPage : Page
{
    private static readonly RectF64 s_view = new(32, 64, 768, 468);
    private static readonly Color s_ink = Color.Parse("#1a2145");

    // A bubble with a tip
    private readonly GeometryPath _bubble = new PathBuilder()
        .AddRoundedRect(new RoundedRectF64(new RectF64(0, 0, 208, 134), 18))
        .AddPolygon(new(40, 126), new(84, 126), new(48, 160))
        .Build();
    private readonly Bitmap _photo = SampleImages.Landscape;
    private readonly TextLayout[] _texts =
    [
        CreateText("Blur 8", s_ink), CreateText("Blur 40, strong colors", s_ink), CreateText("Blur 40, dark", Colors.White),
        CreateText("No blur, only a matrix", Colors.White), CreateText("In a clip with a path", s_ink), CreateText("Two panes", s_ink),
    ];
    private readonly Picture _captions = Captions.Create("Frosted glass");

    public override bool IsAnimated => true;

    public override void Draw(PictureRecorder recorder, double seconds)
    {
        recorder.Draw(_captions);

        using (recorder.Clip(new RoundedRectF64(s_view, 16)))
        {
            recorder.DrawImage(_photo, RectF64.FromSize(s_view.Left, s_view.Top - 40, s_view.Width, s_view.Width / 1.5));
            for (var i = 0; i < 6; i++)
            {
                var x = 164 + i % 3 * 236 + 110 * Math.Sin(seconds * 0.9 + i * 1.7);
                var y = 172 + i / 3 * 188 + 76 * Math.Cos(seconds * 0.7 + i * 2.3);
                recorder.FillEllipse(RectF64.FromSize(x - 34, y - 34, 68, 68), Color.FromOklch(0.78f, 0.17f, 20 + i * 60));
            }

            DrawPane(recorder, GetPane(0), new Backdrop { Blur = 8 }, Colors.White.WithAlpha(0.3f));
            DrawPane(recorder, GetPane(1), new Backdrop { Blur = 40, ColorMatrix = ColorMatrix.CreateSaturation(1.8f) }, Colors.White.WithAlpha(0.45f));
            DrawPane(recorder, GetPane(2), new Backdrop { Blur = 40, ColorMatrix = ColorMatrix.CreateBrightness(0.3f) }, Colors.Black.WithAlpha(0.2f));
            DrawPane(recorder, GetPane(3), new Backdrop { ColorMatrix = ColorMatrix.CreateSaturation(0) }, Colors.Black.WithAlpha(0.25f));

            // The clip gives the backdrop its shape
            var bubble = GetPane(4);
            using (recorder.Clip(_bubble, Matrix3x2F64.CreateTranslation(bubble.Left, bubble.Top)))
            {
                recorder.DrawBackdrop(bubble, new Backdrop { Blur = 24 });
                recorder.FillRect(bubble, Colors.White.WithAlpha(0.45f));
            }

            // The second pane also blurs the edge of the first one
            var pane = GetPane(5);
            DrawPane(recorder, new RectF64(pane.Left, pane.Top, pane.Right - 48, pane.Bottom - 40), new Backdrop { Blur = 12 }, Colors.White.WithAlpha(0.35f));
            DrawPane(recorder, new RectF64(pane.Left + 48, pane.Top + 40, pane.Right, pane.Bottom), new Backdrop { Blur = 12 }, Colors.White.WithAlpha(0.35f));

            for (var i = 0; i < _texts.Length; i++)
            {
                var place = i == 5 ? new PointF64(pane.Left + 64, pane.Top + 54) : new PointF64(GetPane(i).Left + 16, GetPane(i).Top + 14);
                _texts[i].Draw(recorder, place);
            }
        }
    }

    private static void DrawPane(PictureRecorder recorder, RectF64 rect, Backdrop backdrop, Color color)
    {
        var pane = new RoundedRectF64(rect, 18);
        recorder.DrawBackdrop(pane, backdrop);
        recorder.FillRoundedRect(pane, color);
        recorder.StrokeRoundedRect(pane.Deflate(0.5), new Stroke(1), Colors.White.WithAlpha(0.5f)); // The light on the edge of the glass
    }

    private static RectF64 GetPane(int index) => RectF64.FromSize(60 + index % 3 * 236, 92 + index / 3 * 188, 208, 160);

    private static TextLayout CreateText(string text, Color color) => TextLayout.Create(text, new TextStyle(Fonts.GetSans(15, 600), color));
}
