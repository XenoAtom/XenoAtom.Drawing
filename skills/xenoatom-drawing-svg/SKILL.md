---
name: xenoatom-drawing-svg
description: Reads SVG files in .NET with XenoAtom.Drawing.Svg (SvgPicture) and draws them sharp at any size, or converts them to PNG. Use for SVG icons, logos and themes with currentColor, SVG to PNG or ICO sizes, uploads of SVG files, and differences to a browser. Single path data ("M0 0L10 10") and SVG filters built in code are in xenoatom-drawing and xenoatom-drawing-effects.
---
# SVG files with XenoAtom.Drawing.Svg

```csharp
using XenoAtom.Drawing;
using XenoAtom.Drawing.Svg;

SvgPicture logo = SvgPicture.Load("logo.svg"); // read once, keep it, use it on any thread

var recorder = new PictureRecorder();
var place = RectF64.FromSize(20, 20, 100, 100); // left, top, width, height
var source = new RectF64(PointF64.Zero, logo.Size);
recorder.Draw(logo.Picture, Matrix3x2F64.CreateFromRects(source, place)); // stretched to the place
recorder.ToBitmap(new(140, 140)).Save("logo.png");
```

`SvgPicture.Picture` is a normal `Picture`. Nothing has to be disposed.

## What goes wrong most often

- Basics, from the skill `xenoatom-drawing`: `new RectF64(left, top, right, bottom)`, or `RectF64.FromSize(left, top, width, height)`. `FillRect`, `FillRoundedRect`, `FillEllipse`, `Fill(path, …)`, `StrokeLine`. The matrix is the last argument.
- `Draw(logo.Picture)` uses the size that the file asks for. Scale it with a matrix.
- `Size` is in CSS pixels. The picture starts at (0, 0), whatever the `viewBox` says. Do not apply `ViewBox` yourself.
- `CreateFromRects` stretches. Compute a rectangle with the same aspect ratio first.
- Icons are black? They use `currentColor`: set `SvgOptions.CurrentColor` when you load. It cannot be changed afterwards: load once per color, or tint with a layer.
- **Do not load in each frame.** Parsing is the expensive part.
- `.svgz` must go through a `GZipStream`.
- Transparent parts look different from a browser until the frame or a layer mixes `BlendSpace.EncodedSrgb`.
- Text needs its fonts on this computer, and looks different elsewhere. Give fonts of your own.
- Animations, scripts and `foreignObject` are left out. `Omissions` lists each kind once, at most 100: a `ReadOnlySpan<SvgOmission>`, so `foreach` and `Length`, no `Count` and no LINQ.

## You want to

| To | Read |
| :--- | :--- |
| Load from a file, text, stream or resource; handle errors | [references/load.md](references/load.md) |
| Convert to PNG, in several sizes | [references/to-png.md](references/to-png.md) |
| Use icons in the colors of a theme | [references/icons.md](references/icons.md) |
| Get fonts and linked images right | [references/fonts-and-images.md](references/fonts-and-images.md) |
| Know what is supported | [references/supported.md](references/supported.md) |
| Look like a browser | [references/browser-look.md](references/browser-look.md) |
| Accept files from strangers | [references/untrusted.md](references/untrusted.md) |

There is no writer for SVG files. `GeometryPath.ToSvgString()` gives the data of one path.

More depth, as Markdown: `https://raw.githubusercontent.com/XenoAtom/XenoAtom.Drawing/main/site/docs/svg.md`.
