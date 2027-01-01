---
name: xenoatom-drawing
description: Draws 2D vector graphics in .NET with XenoAtom.Drawing (PictureRecorder, Picture, GeometryPath, Paint) into a bitmap or PNG without a GPU. Use for shapes, paths, strokes, gradients, colors, clips, matrices, charts, badges, and code ported from SkiaSharp or System.Drawing. Start here; the other xenoatom-drawing skills cover images, text, effects, SVG, windows and speed.
---
# XenoAtom.Drawing

Record drawing calls into a `PictureRecorder`, then give the recording to a renderer.

```csharp
using XenoAtom.Drawing;

var recorder = new PictureRecorder();
var card = RectF64.FromSize(20, 20, 200, 100); // left, top, width, height
recorder.FillRoundedRect(new RoundedRectF64(card, 12), Colors.SteelBlue);
recorder.StrokeLine(new(40, 70), new(200, 70), new Stroke(4) { Cap = LineCap.Round }, Colors.White);

recorder
    .ToBitmap(new(240, 140), new RenderOptions { Background = Colors.White })
    .Save("card.png");
```

## The model

| Type | Role | Lifetime |
| :--- | :--- | :--- |
| `PictureRecorder` | Takes the calls of one frame | Keep it and call `Clear()`. One thread at a time |
| `Picture` | What `Finish()` returns. Never changes | Keep it, draw it often, on any thread |
| `GeometryPath`, gradients, `Bitmap` | Never change. Renderers cache them **by reference** | Keep them. Do not make them again in each frame |
| `BitmapRenderer` | Draws without a GPU | Keep one per thread. Nothing to dispose |
| `VulkanRenderer`, `MetalRenderer` | Draw with the GPU | Dispose |

- There is no current state. Each call names its shape, its paint and an optional matrix **as the last argument**.
- A scope such as `Clip`, `Layer` or `SharpEdges` ends with its `using`.
- y goes down. Angles are radians, clockwise on the screen.
- `double` everywhere: use the types ending in `F64`.

## What goes wrong most often

- `new RectF64(a, b, c, d)` takes **left, top, right, bottom**. For a width and a height use `RectF64.FromSize`.
- `first * second` applies `first` first. `default(Matrix3x2F64)` is not the identity: use `Matrix3x2F64.Identity`.
- `recorder.Clear()` empties the recording. To fill the target with a color, set `RenderOptions.Background`.
- Without a `Background` the bitmap is transparent, and a target that you use again keeps its old pixels.
- The size of `ToBitmap` is in pixels and does not scale. For a 2x image give twice the size and `Transform = Matrix3x2F64.CreateScale(2)`.
- A stroke of width 0 draws nothing. A stroke is centered on its path: deflate a rectangle by half the width to keep a border inside.
- `Stroke.Dashes` are lengths in units, not multiples of the width.
- Colors blend as linear light, and gradients mix in Oklab. To match a browser, Skia or a design tool, set `BlendSpace = BlendSpace.EncodedSrgb` and `Interpolation = ColorSpace.EncodedSrgb`.
- `Color` has no public constructor: use `Color.Parse("#336699")`, `Color.FromSrgb(0x33, 0x66, 0x99)` or `Colors.Teal`.

## You want to

| To | Read |
| :--- | :--- |
| Draw rectangles, ellipses, lines; erase; get crisp edges | [references/shapes.md](references/shapes.md) |
| Build or parse a path, fill rules | [references/paths.md](references/paths.md) |
| Set width, caps, joins, dashes | [references/strokes.md](references/strokes.md) |
| Hit-test, measure, cut or flatten a path | [references/path-tools.md](references/path-tools.md) |
| Fill with a gradient | [references/gradients.md](references/gradients.md) |
| Parse, mix or convert colors | [references/colors.md](references/colors.md) |
| Compute with points, rectangles, insets | [references/geometry.md](references/geometry.md) |
| Move, turn, fit, animate | [references/matrices.md](references/matrices.md) |
| Cut by a shape, or keep a shape out | [references/clips.md](references/clips.md) |
| Reuse a part, nest pictures, record on threads | [references/pictures.md](references/pictures.md) |
| Render to a file, a stream or memory; scale; cancel | [references/output.md](references/output.md) |
| Choose blending, wide gamut or HDR output | [references/output-colors.md](references/output-colors.md) |
| Keep pixels and add to them (paint app, canvas) | [references/surfaces.md](references/surfaces.md) |
| Inspect a picture or write an exporter | [references/reading-pictures.md](references/reading-pictures.md) |
| Send pictures to another process | [references/processes.md](references/processes.md) |
| Port from Skia or SkiaSharp | [references/from-skia.md](references/from-skia.md) |
| Port from System.Drawing | [references/from-system-drawing.md](references/from-system-drawing.md) |
| Translate CSS boxes or an HTML canvas | [references/from-css.md](references/from-css.md), [references/from-canvas.md](references/from-canvas.md) |
| See a complete chart | [references/example-chart.md](references/example-chart.md) |
| See a complete gauge with an animation | [references/example-gauge.md](references/example-gauge.md) |

## The other skills

| Skill | For | Package that brings it |
| :--- | :--- | :--- |
| `xenoatom-drawing-text` | Fonts, labels, paragraphs, editors, shaping | `XenoAtom.Drawing.Text` |
| `xenoatom-drawing-images` | Image files, `DrawImage`, patterns, pixels, video, HDR photos | `XenoAtom.Drawing` |
| `xenoatom-drawing-effects` | Opacity of groups, blend modes, masks, shadows, blur, glass, filters, 3D | `XenoAtom.Drawing` |
| `xenoatom-drawing-performance` | Redraw only what changed, no allocations, statistics, memory | `XenoAtom.Drawing` |
| `xenoatom-drawing-vulkan` | Windows and textures with Vulkan, on all systems | `XenoAtom.Drawing.Vulkan` |
| `xenoatom-drawing-metal` | Windows, textures and surfaces with Metal | `XenoAtom.Drawing.Metal` |
| `xenoatom-drawing-svg` | SVG files | `XenoAtom.Drawing.Svg` |

All packages must have the same version. They need .NET 11, and work with NativeAOT. The library opens no window: take one from SDL3 or another library.

It does not have: a PDF writer, boolean operations on paths (`Clip` and `ClipOut` draw intersections and differences), and decoders for AVIF, JPEG XL or video.

The guide for people has more depth, as Markdown: `https://raw.githubusercontent.com/XenoAtom/XenoAtom.Drawing/main/site/docs/drawing.md`, and beside it `primitives.md`, `paths.md`, `paints.md`, `rendering.md`, `cpu.md`, `surfaces.md`, `reading.md`, `web-engine.md` and `web-reference.md`.
