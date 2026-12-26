---
title: "Drawing 17: surfaces that keep their pixels, and the colors of the screen"
status: in-progress
created: 2026-12-26
summary: What the canvas of HTML needs - drawing over old pixels with all blend modes, snapshots, reading back - and output to screens with wide gamut and high dynamic range, with what XenoAtom.Graphics lacks for it.
---

# Drawing 17: surfaces that keep their pixels, and the colors of the screen

Read [the overview](2026-12-25-drawing-00-overview.md) first, with its [rules for the plans of the web](2026-12-25-drawing-00-overview.md#rules-for-the-plans-of-the-web). The first part needs `PathBuilder` in the recorder and `PremultipliedSrgb` from [plan 14](2026-12-26-drawing-14-shapes.md). The cases of the canvas with filters and text also need plans [13](2026-12-26-drawing-13-filters.md) and [15](2026-12-26-drawing-15-web-text.md). Reading and writing pixels needs none of them. The second part starts in XenoAtom.Graphics.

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
    public bool ContinuesTarget { get; init; } // draws on, and modes and backdrops see the old pixels
}

public sealed class DrawingSurface : IDisposable
{
    public RenderResult Render(PictureRecorder recorder); // submitted by the surface
    public ImageSource Snapshot();
    public void Write(Rect32 area, ReadOnlySpan<byte> pixels, BitmapFormat format, BitmapAlpha alpha);
    public SurfaceRead BeginRead(Rect32 area, BitmapFormat format, BitmapAlpha alpha);
}
```

- **A frame replaces, a canvas continues.** Two equal recordings of a half transparent red give more red the second time, though nothing differs between them. So `ContinuesTarget` excludes `Background`, `Area` and `RedrawHistory`, which are about whole frames. For showing the canvas, the surface collects the areas that were written.
- **A recording without such a mode pays nothing** for `ContinuesTarget`. With one, the old pixels are loaded before the first draw. What it reads and what it writes are two areas: a backdrop reads more, and `Source` and `DestinationIn` change all of the clip.
- **The surface submits its own commands, once and in order.** With commands of the caller, a snapshot could be read before it was drawn, or be drawn again after it was given away. A caller with commands of its own renders into a texture, as today.
- **A snapshot shares the texture and never changes.** The surface takes another one when it is drawn into next, and copies the old pixels only if the new ones do not cover them all. To show the canvas in each frame, an engine uses a view that is made once. A snapshot is for pixels that must stay.
- **All of a recording or nothing:** if a limit stops it, the surface keeps its old pixels, and `RenderResult` says so. Drawing half of it again would blend it twice.
- **An opaque surface keeps its alpha at 1 after each draw**, also after `Clear` and `DestinationIn`, as a canvas with `alpha: false`.
- **Where a script splits its calls does not matter:** a surface that is drawn in one recording or in ten has the same pixels, but for the rounding of its format.
- **Reading never goes through linear light**, so opaque pixels come back with the same bytes.
- **A canvas can move to the processor.** Chromium does this after the second read. Our renderer without a GPU gives the same pixels within a known tolerance, so an engine can do it too. `WritableBitmap` gets the same snapshot.

Steps:

- [x] `PictureRecorder.RecordedBytes` and `ClearRect`. `Clear()` forgets a recording, so the erase has a name of its own. It is an empty `Clear` layer in a clip.
  - Apple M4 Pro, Release, KosmicKrisp: 3,891 passed, 10 skipped, no warnings. A later erase and the count allocate nothing. Instructions against `4fb14d7e`, Dashboard, Moving shapes, Map, Board, Icons: 0.006, 0.004, 0.008, 0.016, 0.000 % without PGO and -0.094, 0.093, -0.059, 0.012, 0.000 % with it. Other programs used 1.7 cores and 20 % of the GPU.
- [x] `ContinuesTarget` in both renderers. Tests cover the same recording twice, one recording or ten, an empty `Source`, a first backdrop and replay of GPU commands.
  - On an Apple M4 Pro with KosmicKrisp, the Release build had no warnings. 3,922 tests passed and 10 were skipped. After warmup, continued drawing with a mode and a blur allocated no managed memory on the calling thread in either renderer.
  - Against `775f7bfa`, the instruction counts for Dashboard, Moving shapes, Map, Board and Icons changed by +0.0041, -0.0091, -0.0028, +0.0187 and +0.0044 % without PGO. With PGO they changed by -0.0887, -0.0070, -0.3313, -0.0196 and +0.0004 %.
  - With PGO, Icons rose by 0.303 % in the first pair. Across nine pairs in alternating order the minimum rose from 15,351,956 to 15,367,891 (+0.1038 %) and the median from 15,414,661 to 15,414,721 (+0.0004 %). Both differences were within the 0.2 % spread seen with unchanged code.
- [ ] `DrawingSurface` with snapshots, also of a surface that is drawn into itself, and the same type for the renderer without a GPU.
- [ ] `Write`, and `BeginRead` that asks whether it is finished, without a wait. Its memory is kept for the next call, until the GPU is done and the caller has let go of it.
- [x] The GPU reuses one copy per working format. The old limit of 256 passes is gone. A test draws 301 overlapping layers with `Difference`. Memory and layer pixel limits still apply.
- [ ] A test plays recorded calls of canvases: charts, a game, a drawing program. The cases of `html/canvas` of [web-platform-tests](https://github.com/web-platform-tests/wpt) are written as calls.

**Zero allocations:** a canvas that is drawn, shown and read in each frame. Only a snapshot is a new object.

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

- **For the screen, all of it happens in the last pass**, in a pipeline of its own. The shaders that draw do not change.
- **What a canvas mixes is another question.** One in Display P3 mixes the encoded numbers of P3, which cannot be done at the end, and its colors must not be cut to sRGB before. So a surface has a space in which it mixes and stores, beside today's two. Its colors are converted before they are mixed, on the processor where that is possible. A surface with the space of today costs what it costs today.
- **The headroom comes from the application**, because Vulkan does not know it. It can change in each frame.

Steps in XenoAtom.Graphics, on a branch and then as a package:

- [ ] Color spaces and formats of a swapchain: Display P3, linear sRGB with floats, PQ and HLG, with the metadata for HDR.
- [ ] Textures of other programs: Direct3D 11 on Windows, IOSurface on macOS. These are the frames of hardware decoders and of other processes. DMA-BUF on Linux is there.
- [ ] The time when a frame is shown.

Steps here:

- [ ] `OutputColor` in both renderers, compared with exact formulas. A sample shows a P3 and an HDR picture in a window.
- [ ] A canvas in Display P3 and one with 16-bit floats. Tests: a red that sRGB does not have, a transparent gradient between two such colors, reading back as P3 and as sRGB.
- [ ] Photos with a gain map, made once for each image and headroom, and `dynamic-range-limit` of CSS.

HDR cannot be tested in the CI beyond its numbers. The real screens are looked at by hand.
