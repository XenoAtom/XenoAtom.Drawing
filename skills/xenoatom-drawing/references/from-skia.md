# From Skia or SkiaSharp

| SkiaSharp | Here |
| :--- | :--- |
| `SKSurface`, `SKCanvas`, `SKPictureRecorder` | `PictureRecorder`, then `ToBitmap` or a renderer |
| `canvas.Clear(color)` | `RenderOptions.Background`. `recorder.Clear()` empties the recording |
| `canvas.Save()`, `Translate`, `Scale`, `Restore()` | A `Matrix3x2F64` at the end of each call, or a `Picture` drawn with one |
| `Save`, `ClipRect`, `Restore` | `using (recorder.Clip(rect))` |
| `SKClipOperation.Difference` | `ClipOut` |
| `SaveLayer(paint)`, `SKBlendMode` | `using (recorder.Layer(new LayerOptions { … }))` |
| `SKPaint { Style = Fill, Color }` | The color itself |
| `SKPaint { Style = Stroke, StrokeWidth }` | `new Stroke(width)` and a paint |
| `IsAntialias = false` | `using (recorder.SharpEdges())` |
| `SKRect(l, t, r, b)`, `SKRect.Create(x, y, w, h)` | `new RectF64(l, t, r, b)`, `RectF64.FromSize(x, y, w, h)` |
| `DrawCircle(c, r)` | `FillEllipse` or `StrokeEllipse` with the box of the circle |
| `DrawArc` | `PathBuilder.ArcAround`, in radians |
| `SKPath`, `SKPath.ParseSvgPathData` | `PathBuilder`, `GeometryPath.Parse` |
| `SKPathMeasure` | `PathMeasure` |
| `SKPathEffect.CreateDash(intervals, phase)` | `Stroke.Dashes`, `DashOffset` |
| `SKShader.CreateLinearGradient`, `…Radial…`, `…Sweep…` | `LinearGradient`, `RadialGradient`, `SweepGradient` |
| `SKShader.CreateBitmap`, `SKShaderTileMode` | `ImagePattern`, `ImageTile` |
| `SKImageFilter.CreateBlur(sigma, sigma)` | `LayerOptions.Blur = 2 * sigma` |
| `SKImageFilter.CreateDropShadow` | `DropShadowFilter`, blur = 2 × sigma. For a box: `DrawShadow` |
| `SKColorFilter.CreateColorMatrix` | `LayerOptions.ColorMatrix`, the same 20 numbers |
| `SKBitmap.Decode`, `SKImage.Encode` | `Bitmap.Load` or `Bitmap.Decode`, `Bitmap.Encode` or `Save` |
| `DrawBitmap(src, dst)` | `DrawImage(image, dst, new ImageOptions { Source = src })` |
| `SKTypeface`, `SKFont` | `FontFace`, `Font`, `FontCollection.System.GetFont` |
| `DrawText(text, x, y)` | `TextLayout.Create(…).Draw(recorder, topLeft)` |
| `SKSvg` | `SvgPicture` in `XenoAtom.Drawing.Svg` |

## What is different

- **Order of matrices.** `canvas.Translate(a); canvas.Scale(b);` is `CreateScale(b) * CreateTranslation(a)`.
- **Degrees.** Skia takes degrees, this library radians. Both go clockwise.
- **Hairlines.** Width 0 draws nothing. Use `recorder.Stroke(path, matrix, new Stroke(1), paint)`, where the matrix gives pixels.
- **Text.** The point is the top left of the layout, not the baseline. For a baseline at y, draw at `y - layout.Lines[0].Baseline`.
- **Colors.** For the same look set `BlendSpace = BlendSpace.EncodedSrgb` in the `RenderOptions`, and `Interpolation = ColorSpace.EncodedSrgb` on gradients.
- **Pixels.** `kPremul` is `BitmapAlpha.PremultipliedEncoded`, `kUnpremul` is `BitmapAlpha.Straight`.
- **Disposal.** Recorders, pictures, paths, paints and bitmaps have none.
- **Convolution.** `ConvolutionFilter` takes the factors in reverse order.

```csharp
// canvas.Save(); canvas.Translate(100, 50); canvas.RotateDegrees(30); canvas.DrawPath(path, fill); canvas.Restore();
recorder.Fill(heart, Colors.Crimson, Matrix3x2F64.CreateRotation(30 * Math.PI / 180) * Matrix3x2F64.CreateTranslation(100, 50));
```

Code with many calls below one matrix: record them into a second recorder, and draw that one with the matrix.

Not there: custom shaders, vertices and meshes (draw them into a texture and show it with `TextureImage`), boolean path operations (nest `Clip` and `ClipOut`), PDF output, Skottie.
