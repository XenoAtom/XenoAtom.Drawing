# Example: a bar and line chart

A complete program. It needs `XenoAtom.Drawing` and `XenoAtom.Drawing.Text`.

```csharp
using System.Globalization;
using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

(string Name, double Bars, double Line)[] data =
    [("Jan", 42, 35), ("Feb", 58, 44), ("Mar", 71, 60), ("Apr", 65, 72), ("May", 88, 80), ("Jun", 93, 91)];
var size = new Size32(640, 360);
var plot = new RectF64(left: 56, top: 48, right: size.Width - 24, bottom: size.Height - 40);
var maximum = 100.0;

var recorder = new PictureRecorder();
var small = new TextStyle(FontCollection.System.GetFont("sans-serif", 12), Color.Parse("#667"));
var title = new TextStyle(FontCollection.System.GetFont("sans-serif", 18, new FontStyle(FontWeight.SemiBold)), Color.Parse("#223"));

DrawText("Visits and orders", title, new(plot.Left, 14), 0);

// Grid: lines on the middle of a pixel stay sharp
for (var value = 0; value <= 100; value += 25)
{
    double y = Math.Round(GetY(value)) + 0.5;
    recorder.StrokeLine(new(plot.Left, y), new(plot.Right, y), new Stroke(1), Color.Parse("#dde"));
    DrawText(value.ToString(CultureInfo.InvariantCulture), small, new(plot.Left - 8, y), 1);
}

// Bars
double step = plot.Width / data.Length;
var fill = new LinearGradient(new(0, plot.Top), new(0, plot.Bottom), Colors.SteelBlue, Colors.LightSteelBlue);
for (var i = 0; i < data.Length; i++)
{
    double center = plot.Left + (i + 0.5) * step;
    var bar = new RectF64(center - step * 0.3, GetY(data[i].Bars), center + step * 0.3, plot.Bottom);
    recorder.FillRoundedRect(new RoundedRectF64(bar, 4, 4, 0, 0), fill);
    DrawText(data[i].Name, small, new(center, plot.Bottom + 16), 0.5);
}

// Line: one path with one stroke, then the points over it
var line = new PathBuilder();
for (var i = 0; i < data.Length; i++)
{
    var point = new PointF64(plot.Left + (i + 0.5) * step, GetY(data[i].Line));
    _ = i == 0 ? line.MoveTo(point) : line.LineTo(point);
}
recorder.Stroke(line, new Stroke(3) { Join = LineJoin.Round, Cap = LineCap.Round }, Colors.Coral);
for (var i = 0; i < data.Length; i++)
{
    var dot = RectF64.FromSize(plot.Left + (i + 0.5) * step - 5, GetY(data[i].Line) - 5, 10, 10);
    recorder.FillEllipse(dot, Colors.White);
    recorder.StrokeEllipse(dot, new Stroke(2.5), Colors.Coral);
}

// Twice the pixels, for a sharp picture on any screen
recorder.ToBitmap(new(size.Width * 2, size.Height * 2), new RenderOptions
{
    Background = Colors.White,
    Transform = Matrix3x2F64.CreateScale(2),
}).Save("chart.png");

double GetY(double value) => plot.Bottom - value / maximum * plot.Height;

// align: 0 starts at the point, 0.5 is centered, 1 ends there. Always centered from top to bottom
void DrawText(string text, TextStyle style, PointF64 place, double align)
{
    var layout = TextLayout.Create(text, style);
    layout.Draw(recorder, new PointF64(place.X - layout.Width * align, place.Y - layout.Height / 2));
}
```

- Many points (more than a few per pixel): reduce them to the minimum and maximum of each pixel column first.
- A live chart: keep the recorder, the paint and the builders in fields, `Clear()` them, and give the recorder to a renderer.
- For tooltips, compute the index from the mouse: `(int)((mouse.X - plot.Left) / step)`.
