---
title: "Drawing 17: surfaces that keep their pixels, and the colors of the screen"
status: ready
created: 2026-12-26
summary: What the canvas of HTML needs - drawing over old pixels with all blend modes, snapshots, reading back - and output to screens with wide gamut and high dynamic range, with what XenoAtom.Graphics lacks for it.
---

# Drawing 17: surfaces that keep their pixels, and the colors of the screen

Read [the overview](2026-12-25-drawing-00-overview.md) first, with its [rules for the plans of the web](2026-12-25-drawing-00-overview.md#rules-for-the-plans-of-the-web). The first part needs `PathBuilder` in the recorder and `PremultipliedSrgb` from [plan 14](2026-12-26-drawing-14-shapes.md). The second part starts in XenoAtom.Graphics.

## 1. The canvas

A canvas is a frame that never ends: a script draws over what is there, for as long as the page lives. Our recording fits it, and [HTML allows it](https://html.spec.whatwg.org/multipage/canvas.html#implementation-notes): the calls are kept until somebody needs the pixels. Recording a shape takes 10 ns. Four things are missing:

| Missing | Where it shows |
| :--- | :--- |
| A blend mode never sees what was in the target | `globalCompositeOperation`. Today, an engine needs two textures and copies the canvas each time |
| The pixels of an image are those of the moment when a frame is drawn | `drawImage(otherCanvas)`, when the other canvas changes afterwards |
| Reading back makes its textures for each call, and reads the whole target | `getImageData`, on 9 % of the pages |
| No number says how much was recorded | A script that never stops drawing |

```csharp
public readonly struct RenderOptions
{
    public bool BlendsWithTarget { get; init; } // modes and backdrops see the old pixels
}

public sealed class DrawingSurface : IDisposable
{
    public void Render(CommandBuffer commands, PictureRecorder recorder);
    public ImageSource Snapshot();
    public void Write(Rect32 area, ReadOnlySpan<byte> pixels, BitmapFormat format, BitmapAlpha alpha);
    public SurfaceRead BeginRead(CommandBuffer commands, Rect32 area, BitmapFormat format, BitmapAlpha alpha);
}
```

- **A recording without such a mode pays nothing** for `BlendsWithTarget`. With one, only the area of the recording is copied.
- **A snapshot shares the texture.** The surface takes another one when it is drawn into next, and copies the old pixels only if the new ones do not cover them all.
- **An opaque surface keeps its alpha at 1 after each draw**, also after `Clear` and `DestinationIn`, as a canvas with `alpha: false`.
- **Where a script splits its calls does not matter:** a surface that is drawn in one recording or in ten has the same pixels, but for the rounding of its format.
- **Reading never goes through linear light**, so opaque pixels come back with the same bytes.
- **A canvas can move to the processor.** Chromium does this after the second read. Our renderer without a GPU gives the same pixels within a known tolerance, so an engine can do it too. `WritableBitmap` gets the same snapshot.

Steps:

- [ ] `BlendsWithTarget`, with `Area`, `RedrawHistory`, `Background` and backdrops, in both renderers.
- [ ] `DrawingSurface` with snapshots, also of a surface that is drawn into itself.
- [ ] `Write`, and `BeginRead` that asks whether it is finished, without a wait. Its memory is kept for the next call.
- [ ] `PictureRecorder.RecordedBytes`, `Clear(rect)`, and no limit for the number of modes that read the target: their pages can be used again, so only the memory counts.
- [ ] A test plays recorded calls of canvases: charts, a game, a drawing program. The cases of `html/canvas` of [web-platform-tests](https://github.com/web-platform-tests/wpt) are written as calls.

**Zero allocations:** a canvas that is drawn, shown and read in each frame. A snapshot is one small object.

## 2. The colors of the screen

Colors are already right inside: `Color` holds every gamut, layers have 16-bit floats, and white is 203 cd/m² as in CSS. Only the last pass knows nothing but sRGB.

```csharp
public readonly struct OutputColor // default: as today
{
    public OutputPrimaries Primaries { get; init; } // Srgb, DisplayP3, Rec2020
    public OutputCurve Curve { get; init; }         // Automatic, Srgb, Linear, Pq, Hlg
    public double WhiteLevel { get; init; }         // cd/m². 203 if it is not set
    public double Headroom { get; init; }           // the brightest white, divided by the normal one
}
```

- **All of it happens in the last pass**, in a pipeline of its own. The shaders that draw do not change.
- **The headroom comes from the application**, because Vulkan does not know it. It can change in each frame.

Steps in XenoAtom.Graphics, on a branch and then as a package:

- [ ] Color spaces and formats of a swapchain: Display P3, linear sRGB with floats, PQ and HLG, with the metadata for HDR.
- [ ] Textures of other programs: Direct3D 11 on Windows, IOSurface on macOS. These are the frames of hardware decoders and of other processes. DMA-BUF on Linux is there.
- [ ] The time when a frame is shown.

Steps here:

- [ ] `OutputColor` in both renderers, compared with exact formulas. A sample shows a P3 and an HDR picture in a window.
- [ ] A canvas in Display P3, which mixes the numbers of P3, and one with 16-bit floats.
- [ ] Photos with a gain map, made once for each image and headroom, and `dynamic-range-limit` of CSS.

HDR cannot be tested in the CI beyond its numbers. The real screens are looked at by hand.
