# Example: a dialog on glass that fades in

A complete program. It needs `XenoAtom.Drawing` and `XenoAtom.Drawing.Text`, and writes three frames.

```csharp
using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

var size = new Size32(480, 320);
var title = TextLayout.Create("Delete this album?",
    new TextStyle(FontCollection.System.GetFont("sans-serif", 20, new FontStyle(FontWeight.SemiBold)), Color.Parse("#1b2030")));
var button = TextLayout.Create("Delete", new TextStyle(FontCollection.System.GetFont("sans-serif", 15), Colors.White));

// The page below, recorded once
var recorder = new PictureRecorder();
recorder.FillRect(new RectF64(0, 0, size.Width, size.Height), new LinearGradient(new(0, 0), new(480, 320), Colors.MidnightBlue, Colors.MediumVioletRed));
for (var i = 0; i < 14; i++)
{
    var spot = RectF64.FromSize(i * 97 % 440, i * 61 % 280, 40 + i * 4, 40 + i * 4);
    recorder.FillEllipse(spot, Color.FromOklch(0.8, 0.15, i * 40));
}
Picture page = recorder.Finish();

for (var frame = 1; frame <= 3; frame++)
{
    double amount = frame / 3.0;
    recorder.Clear();
    recorder.Draw(page);
    DrawDialog(amount);
    recorder.ToBitmap(size, new RenderOptions { BlendSpace = BlendSpace.EncodedSrgb }).Save($"dialog-{frame}.png");
}

void DrawDialog(double amount)
{
    var box = new RoundedRectF64(RectF64.FromSize(90, 90, 300, 140), 18);
    var grow = Matrix3x2F64.CreateScale(0.9 + 0.1 * amount, 0.9 + 0.1 * amount, box.Rect.Center);

    // The shadow is outside of the glass, so it must not lie below it
    using (recorder.ClipOut(box, grow))
    {
        recorder.DrawShadow(box, new Shadow { Color = Colors.Black.WithAlpha(0.4 * amount), Offset = new(0, 12), Blur = 40 }, grow);
    }

    // Glass, tint and content fade as one
    using (recorder.Layer(new LayerOptions { BackdropFilter = Effects.Glass, BackdropArea = box, Opacity = amount }, grow))
    {
        recorder.FillRoundedRect(box, Colors.White.WithAlpha(0.55));
        recorder.StrokeRoundedRect(box.Deflate(0.5), new Stroke(1), Colors.White.WithAlpha(0.6));
        title.Draw(recorder, new PointF64(box.Rect.Center.X - title.Width / 2, box.Rect.Top + 28));

        var pill = new RoundedRectF64(RectF64.FromSize(box.Rect.Center.X - 60, box.Rect.Bottom - 56, 120, 36), 18);
        recorder.FillRoundedRect(pill, Colors.Crimson);
        button.Draw(recorder, new PointF64(
            pill.Rect.Center.X - button.Width / 2,
            pill.Rect.Center.Y - button.Height / 2));
    }
}

static class Effects
{
    // Made once: a filter never changes
    public static readonly LayerFilter Glass = new ColorMatrixFilter(ColorMatrix.CreateSaturation(1.6))
    {
        Input = new BlurFilter(36) { Edges = ImageTile.Mirror },
    };
}
```
