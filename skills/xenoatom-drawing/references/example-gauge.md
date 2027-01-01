# Example: a gauge, as frames of an animation

A complete program with `XenoAtom.Drawing` alone. It shows arcs, a turned needle, and frames without new bitmaps.

```csharp
using XenoAtom.Drawing;

var size = new Size32(300, 220);
var center = new PointF64(150, 150);
const double Start = -Math.PI * 1.1; // 0 points right, angles go clockwise
const double Sweep = Math.PI * 1.2;

// What stays the same is recorded once
var recorder = new PictureRecorder();
var track = new PathBuilder().ArcAround(center, 110, Start, Sweep).Build();
recorder.Stroke(track, new Stroke(18) { Cap = LineCap.Round }, Color.Parse("#e6e9ef"));
for (var i = 0; i <= 10; i++)
{
    var turn = Matrix3x2F64.CreateRotation(Start + Sweep * i / 10)
        * Matrix3x2F64.CreateTranslation(center.X, center.Y);
    recorder.StrokeLine(new(84, 0), new(i % 5 == 0 ? 72 : 78, 0), new Stroke(2), Colors.Gray, turn);
}
Picture face = recorder.Finish();

// A needle that points right from the origin
GeometryPath needle = new PathBuilder().AddPolygon(new(0, -5), new(80, 0), new(0, 5)).Build();
// Starts earlier than the arc: its round cap sticks out, and would get the last color
var colors = new SweepGradient(center, Start - 0.1, Start + Sweep,
    [new(0, Colors.SeaGreen), new(0.6, Colors.Gold), new(1, Colors.Crimson)]);

var renderer = new BitmapRenderer();
var target = new WritableBitmap(size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
var options = new RenderOptions { Background = Colors.White };
var arc = new PathBuilder();
for (var frame = 0; frame <= 20; frame++)
{
    double t = frame / 20.0;
    double value = 0.75 * (1 - Math.Pow(1 - t, 3)); // slows down at the end

    recorder.Clear();
    recorder.Draw(face);
    if (value > 0)
    {
        arc.Clear().ArcAround(center, 110, Start, Sweep * value);
        recorder.Stroke(arc, new Stroke(18) { Cap = LineCap.Round }, colors);
    }
    recorder.Fill(needle, Color.Parse("#334"),
        Matrix3x2F64.CreateRotation(Start + Sweep * value) * Matrix3x2F64.CreateTranslation(center.X, center.Y));
    recorder.FillEllipse(RectF64.FromSize(center.X - 9, center.Y - 9, 18, 18), Color.Parse("#334"));

    renderer.Render(target, recorder, options);
    target.Save($"gauge-{frame:00}.png");
}
```

- The needle is drawn around the origin. So turn it first, then move it.
- In a window, compute `t` from a clock, not from the number of frames.
