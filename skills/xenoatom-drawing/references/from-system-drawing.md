# From System.Drawing

| `System.Drawing` | Here |
| :--- | :--- |
| `new Bitmap(w, h)` and `Graphics.FromImage` | `new PictureRecorder()`, and `ToBitmap(new(w, h))` at the end |
| `Graphics.Clear(color)` | `RenderOptions.Background`. `recorder.Clear()` empties the recording |
| `SolidBrush`, `LinearGradientBrush`, `TextureBrush` | A `Color`, a `LinearGradient`, an `ImagePattern` |
| `Pen(color, width)` | `new Stroke(width)` and the color |
| `Rectangle(x, y, w, h)` | `RectF64.FromSize(x, y, w, h)` |
| `FillRectangle`, `DrawRectangle` | `FillRect`, `StrokeRect` |
| `FillEllipse`, `DrawEllipse`, `DrawLine` | `FillEllipse`, `StrokeEllipse`, `StrokeLine` |
| `FillPie`, `DrawArc` | `PathBuilder.ArcAround`, in radians |
| `FillPolygon`, `DrawLines` | `PathBuilder.AddPolygon`, `LinesTo` |
| `GraphicsPath` | `PathBuilder`, then `Build()` |
| `TranslateTransform`, `RotateTransform` | A `Matrix3x2F64` at the end of each call |
| `SetClip`, `ResetClip` | `using (recorder.Clip(rect))` |
| `SmoothingMode.None` | `using (recorder.SharpEdges())` |
| `DrawString` | `TextLayout.Create(text, style).Draw(recorder, topLeft)` |
| `MeasureString` | `layout.Width`, `layout.Height` |
| `StringFormat` | `TextLayoutOptions` |
| `new Font("Arial", 12)` | `FontCollection.System.GetFont(["Arial", "sans-serif"], 16)` |
| `Image.FromFile`, `Image.Save` | `Bitmap.Load`, `Bitmap.Save` |
| `Bitmap.LockBits`, `SetPixel` | `WritableBitmap.LockWrite` |
| `InterpolationMode` | `ImageOptions.Filter` |
| `ColorMatrix`, `ImageAttributes` | `LayerOptions.ColorMatrix` |

## What is different

- **Font sizes are pixels** at a scale of 1. Points × 96 / 72: 12 pt is 16.
- **Dashes are lengths.** `DashStyle.Dash` on a pen of width 2 is `new Stroke(2) { Dashes = [6, 2] }`.
- **No padding around text.** `DrawString` adds some. The layout here starts at its point.
- **Angles are radians,** and a sweep is positive clockwise, as in GDI+.
- **No half pixel offset.** Pixel (0, 0) covers 0 to 1. `DrawRectangle(pen, 0, 0, 10, 10)` with a pen of 1 is `StrokeRect(new RectF64(0.5, 0.5, 10.5, 10.5), new Stroke(1), color)`.
- **Order of matrices.** `TranslateTransform(a); RotateTransform(b);` is `CreateRotation(b) * CreateTranslation(a)`.
- **Colors.** For the same look of transparent colors set `BlendSpace = BlendSpace.EncodedSrgb`, and `Interpolation = ColorSpace.EncodedSrgb` on gradients.
- **Nothing to dispose** in recorders, paints, paths and bitmaps.
- **All systems, also servers.** There is no printing: render a page at the resolution of the printer.

```csharp
using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

// var g = Graphics.FromImage(image); g.Clear(Color.White); g.FillRectangle(Brushes.Navy, 10, 10, 180, 40);
// g.DrawString("Total", new Font("Arial", 12), Brushes.White, 20, 20);
var recorder = new PictureRecorder();
recorder.FillRect(RectF64.FromSize(10, 10, 180, 40), Colors.Navy);
var font = FontCollection.System.GetFont(["Arial", "sans-serif"], 16);
TextLayout.Create("Total", new TextStyle(font, Colors.White)).Draw(recorder, new PointF64(20, 20));
recorder.ToBitmap(new(200, 60), new RenderOptions { Background = Colors.White }).Save("total.png");
```
