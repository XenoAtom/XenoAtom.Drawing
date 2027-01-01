# An HTML canvas

A canvas keeps its pixels: use a [drawing surface](surfaces.md) with `BlendSpace.EncodedSrgb`. For code that draws everything in each frame, a plain `PictureRecorder` is simpler and faster.

Keep the state (`save`, `restore`, the matrix, the styles, the clips) in your own code. The recorder has none.

| Canvas 2D | Here |
| :--- | :--- |
| `getContext("2d")` | `renderer.CreateSurface(size, new SurfaceOptions { BlendSpace = BlendSpace.EncodedSrgb })` |
| `fillRect`, `strokeRect`, `clearRect` | `FillRect`, `StrokeRect`, `ClearRect` |
| `beginPath`, `moveTo`, `lineTo`, `closePath` | `PathBuilder.Clear`, `MoveTo`, `LineTo`, `Close` |
| `quadraticCurveTo`, `bezierCurveTo` | `QuadraticTo`, `CubicTo` |
| `arc(x, y, r, a0, a1)` | `ArcAround(new(x, y), r, a0, a1 - a0)` |
| `ellipse` | `ArcAround(center, new SizeF64(rx, ry), rotation, start, sweep)` |
| `fill("evenodd")` | `Fill(path, FillRule.EvenOdd, paint)` |
| `lineWidth`, `lineCap`, `lineJoin` | `Stroke` |
| `miterLimit` | `Stroke.MiterLimit`. A canvas starts with 10, `Stroke` with 4 |
| `setLineDash`, `lineDashOffset` | `Dashes`, `DashOffset` |
| `createLinearGradient`, `createRadialGradient` | The gradients, with `Interpolation = ColorSpace.EncodedSrgb, IsAlphaSeparate = true` |
| `createConicGradient(angle, x, y)` | `SweepGradient(new(x, y), angle, stops)` |
| `createPattern(image, "repeat")` | `ImagePattern` with `TileX` and `TileY` |
| `globalAlpha` | `new Paint(source).MultiplyOpacity(alpha)`, or `ImageOptions.Opacity` |
| `globalCompositeOperation` | `LayerOptions.BlendMode`. `copy` is `Source`, `lighter` is `Plus` |
| `shadowBlur`, `shadowOffsetX` | `DropShadowFilter` in a layer, with the same blur |
| `filter = "blur(4px)"` | `LayerOptions.Blur = 8` |
| `isPointInPath`, `isPointInStroke` | `Touches`, `StrokeTouches` |
| `imageSmoothingEnabled = false` | `ImageFilter.Nearest` |
| `drawImage(image, sx, sy, sw, sh, dx, dy, dw, dh)` | `DrawImage(image, destination, new ImageOptions { Source = … })` |
| `getImageData`, `putImageData` | `BeginRead` and `Write`, `Rgba8Srgb` with `Straight` |
| `toBlob` | Read the pixels, make a `Bitmap`, `Encode` |

The matrix of a canvas changes the path when a point is added, and the stroke when it is drawn. With one matrix for both, draw the path in its own coordinates and give the matrix to the call:

```csharp
// ctx.setTransform(…); ctx.globalCompositeOperation = "multiply"; ctx.fill(path);
using (recorder.Clip(card)) // the clip limits what modes such as "copy" clear
using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.Multiply }))
{
    recorder.Fill(heart, Colors.Teal, matrix);
}
```

- A layer or a clip cannot stay open between two batches of a surface. Close it, and open it again in the next batch.
- `drawImage(canvas, …)` of the canvas itself needs `surface.Snapshot()`.
