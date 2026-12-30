---
title: From Skia or System.Drawing
---
# From Skia or System.Drawing

Start with a [PictureRecorder](drawing.md) for your drawing calls, then give the whole recording to a renderer.

```csharp
var recorder = new PictureRecorder();
var rect = RectF64.FromSize(10, 20, 160, 80);
recorder.FillRect(rect, Colors.Teal);
recorder.StrokeRect(rect, new Stroke(2), Colors.Black);
recorder
    .ToBitmap(new(180, 120), new RenderOptions { Background = Colors.White })
    .Save("box.png");
```

Each call takes its paint and an optional matrix. To move several shapes together, call `Finish()` and draw the resulting `Picture` with one matrix. Clips and layers end with their `using`.

## From Skia

| Skia | XenoAtom.Drawing |
| :--- | :--- |
| `SkCanvas`, `SkPictureRecorder` | `PictureRecorder` |
| `SkPicture::playback` | `Draw(picture)`. To inspect the calls, use [Picture.Read](reading.md) |
| `SkSurface`, `makeImageSnapshot` | [DrawingSurface](surfaces.md), its live `View` and `Snapshot()` |
| `concat`, `translate`, `scale` | `Matrix3x2F64` on the draw |
| `SkM44`, perspective | [Plane](planes.md) with `Matrix4x4F64` |
| `clipRect`, `clipRRect`, `clipPath` | `Clip`, or `ClipOut` for difference |
| `saveLayer`, `SkBlendMode` | [Layer](layers.md) with `LayerOptions.BlendMode` |
| `SkPaint` | [Paint](paints.md) for the color, gradient or image. `Stroke` for the outline |
| `setAntiAlias(false)` | `SharpEdges()` around shapes, clips and images |
| `SkGradientShader` | `LinearGradient`, `RadialGradient` or `SweepGradient` |
| `SkImage::makeShader`, `SkTileMode` | `ImagePattern` with `ImageTile`. For gradients use `GradientSpread` |
| `drawImageRect`, `drawImageNine` | `DrawImage` with `ImageOptions.Source` or `NineSliceCenter` |
| `SkSamplingOptions` | [ImageOptions.Filter](images.md) |
| `SkPath`, `SkPathBuilder`, `SkParsePath` | [GeometryPath](paths.md), `PathBuilder` and `GeometryPath.Parse` |
| `SkPathMeasure`, `SkTrimPathEffect` | `PathMeasure` and `GetPart` |
| `SkDashPathEffect` | `Stroke.Dashes` |
| `SkColorFilters::Matrix` | `LayerOptions.ColorMatrix` with the same 20 numbers |
| `SkImageFilters::Blur` | `BlurFilter` with twice the sigma on each axis |
| `SkImageFilters::DropShadow` | `DropShadowFilter`. For a rectangle alone, `DrawShadow` draws its shadow |
| `SkImageFilters::Compose` | Chain [filter steps](effects.md) with `Input` |
| `SkImageFilters::MatrixConvolution` | `ConvolutionFilter` with the factors in reverse order |
| `SkCodec` | `Bitmap.Load` or [BitmapDecoder](image-files.md) for frames and partial files |
| `SkFontMgr`, `SkTypeface`, `SkFont` | [FontCollection](fonts.md), `FontFace` and `Font` |
| `SkParagraph`, `SkShaper` | [TextLayoutBuilder](text.md) and [TextShaper](text-lines.md) |
| `drawTextBlob`, `drawGlyphs` | `DrawGlyphs` with a `GlyphRun` |
| `SkFont::getPath` | `PathBuilder.AddGlyphs` for a run |

**Hairlines.** A stroke of width zero draws nothing here. For a line one pixel wide, transform the path into pixels and keep the stroke at one.

```csharp
recorder.Stroke(heart, matrix, new Stroke(1), Colors.Black);
```

Here `matrix` moves the path alone. This assumes one unit in the recorder is one screen pixel.

**Colors.** For premultiplied sRGB pixels from Skia use `BitmapAlpha.PremultipliedEncoded`. For the usual sRGB blend set `RenderOptions.BlendSpace` to `BlendSpace.EncodedSrgb`. On gradients set `Interpolation` to `ColorSpace.EncodedSrgb`. Set `IsAlphaSeparate` if Skia interpolates the color and alpha separately.

**What is left out.** There is no `kModulate`. `Multiply` gives the same result for two opaque inputs. For custom shaders and meshes, draw into your own texture and show it with [TextureImage](vulkan.md). Use `Clip` and `ClipOut` for intersections and differences on screen. They give you no new path.

`SvgPicture` reads [SVG files](svg.md) in place of `SKSvg`, and `GeometryPath` reads and writes SVG path data. The library has no PDF writer or Skottie player. Your program controls the timing of animated images.

## From System Drawing

| `System.Drawing` | XenoAtom.Drawing |
| :--- | :--- |
| `Graphics` | `PictureRecorder`, then `ToBitmap` or a [renderer](rendering.md) |
| `Graphics.Clear(color)` at the start | `RenderOptions.Background`. `recorder.Clear()` discards the recording |
| `Brush`, `Pen` | `Paint`, or a `Stroke` and a `Paint` |
| `FillRectangle`, `DrawRectangle` | `FillRect`, `StrokeRect` |
| `Rectangle(x, y, width, height)` | `RectF64.FromSize(x, y, width, height)` |
| `GraphicsPath` | `PathBuilder`, then `Build()` |
| `SetClip` | `using (recorder.Clip(rect))` |
| `SmoothingMode.None` | `SharpEdges()` |
| `DrawString`, `MeasureString` | `TextLayout.Create`, then `Draw`, `Width` and `Height` |
| `StringFormat` | `TextLayoutOptions`. For vertical alignment use the height of the layout |
| `FontFamily`, `Font` | `FontCollection.System.GetFont(family, size)` |
| `Image.FromFile`, `Image.Save` | `Bitmap.Load`, `Bitmap.Save` |
| `Bitmap.LockBits` | [WritableBitmap.LockWrite](live-images.md) to change pixels |
| `InterpolationMode` | `ImageOptions.Filter` |

**Coordinates.** The four arguments of `new RectF64` are the left, top, right and bottom edges. Angles are in radians. Write the matrix operations in the order you want them to happen.

```csharp
var turn = Matrix3x2F64.CreateRotation(Math.PI / 6);
var move = Matrix3x2F64.CreateTranslation(200, 160);
recorder.Fill(heart, Colors.Crimson, turn * move);
```

**Dashes.** Give lengths in drawing units. For `DashStyle.Dash` on a pen of width 2, use `new Stroke(2) { Dashes = [6, 2] }`.

**Text.** Font sizes use drawing units. With one pixel per unit at 96 DPI, a 12 point font takes size 16. The point you give to `Draw` is the top left of the layout, without the padding of `DrawString`.

**Colors.** The defaults are linear light for blending and Oklab for gradients. To match an sRGB drawing, use `BlendSpace.EncodedSrgb` for blending and `ColorSpace.EncodedSrgb` for gradients.

**What is left out.** Your window library supplies the window and handles printing. To print a page, render a bitmap at the resolution of the printer.
