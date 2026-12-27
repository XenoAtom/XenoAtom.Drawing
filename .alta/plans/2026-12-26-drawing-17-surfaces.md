---
title: "Drawing 17: surfaces that keep their pixels, and the colors of the screen"
status: in-progress
created: 2026-12-26
summary: What the canvas of HTML needs - drawing over old pixels with all blend modes, snapshots, reading back - and output to screens with wide gamut and high dynamic range, with what XenoAtom.Graphics lacks for it.
---

# Drawing 17: surfaces that keep their pixels, and the colors of the screen

Read [the overview](2026-12-25-drawing-00-overview.md) first, with its [rules for the plans of the web](2026-12-25-drawing-00-overview.md#rules-for-the-plans-of-the-web). Recording and continuing need no new bitmap format. Storing and transferring premultiplied sRGB bytes uses `PremultipliedEncoded` from [plan 14](2026-12-26-drawing-14-shapes.md). The cases of the canvas with filters and text also use plans [13](2026-12-26-drawing-13-filters.md) and [15](2026-12-26-drawing-15-web-text.md). The second part starts in XenoAtom.Graphics.

## 1. The canvas

A script draws over the same canvas for as long as the page lives. [HTML allows it](https://html.spec.whatwg.org/multipage/canvas.html#implementation-notes) to keep the calls until somebody needs the pixels. Recording a shape takes 10 ns.

| What the engine uses | Where it shows |
| :--- | :--- |
| `ContinuesTarget` lets blend modes see the old pixels | `globalCompositeOperation` |
| A snapshot keeps the pixels of the moment | `drawImage(otherCanvas)`, when the other canvas changes afterwards |
| A read of just the rectangle it needs | `getImageData`, on 9 % of the pages |
| `RecordedBytes` tells it when to draw and start another recording | A script that never stops drawing |

```csharp
public readonly record struct SurfaceOptions
{
    public BlendSpace BlendSpace { get; init; } // Linear by default, EncodedSrgb for HTML
    public bool IsOpaque { get; init; }
}

public sealed class DrawingSurface : IDisposable
{
    public Size32 Size { get; }
    public SurfaceOptions Options { get; }
    public ImageSource View { get; }
    public RenderResult Render(PictureRecorder recorder); // submitted by the surface
    public RenderResult Render(Picture picture);
    public SurfaceSnapshot Snapshot();
    public void Write(Rect32 area, ReadOnlySpan<byte> pixels, BitmapFormat format, BitmapAlpha alpha);
    public void Write(Rect32 area, ReadOnlySpan<byte> pixels, int stride, BitmapFormat format, BitmapAlpha alpha);
    public SurfaceRead BeginRead(Rect32 area, BitmapFormat format, BitmapAlpha alpha);
    public void Trim();
    public void Dispose();
}
```

- **A frame replaces, a canvas continues.** Two equal recordings of a half transparent red give more red the second time, though nothing differs between them. So `ContinuesTarget` excludes `Background`, `Area` and `RedrawHistory`, which are about whole frames. For showing the canvas, the surface collects the areas that were written.
- **A recording without a mode or backdrop at its root needs no extra copy.** Otherwise the renderer loads the old pixels before the first draw. A backdrop reads beyond its bounds. `Source` and `DestinationIn` change all of the clip.
- **The surface submits its own commands, once and in order.** With commands of the caller, a snapshot could be read before it was drawn, or be drawn again after it was given away. A caller with commands of its own renders into a texture, as today.
- **A snapshot shares the texture and never changes.** The surface takes another one when it is drawn into next, and copies the old pixels only if the new ones do not cover them all. To show the canvas in each frame, an engine uses a view that is made once. A snapshot is for pixels that must stay.
- **All of a recording or nothing:** if a limit stops it, the surface keeps its old pixels, and `RenderResult` says so. Drawing half of it again would blend it twice.
- **An opaque surface keeps its alpha at 1 after each draw**, also after `Clear` and `DestinationIn`, as a canvas with `alpha: false`.
- **Where a script splits its calls does not matter:** a surface that is drawn in one recording or in ten has the same pixels, but for the rounding of its format.
- **Opaque pixels come back with the same bytes.** A read of straight colors undoes the multiplication by alpha in the space of the surface.
- **A canvas can move to the processor.** Chromium does this after the second read. Our renderer without a GPU gives the same pixels within a known tolerance, so an engine can do it too. `WritableBitmap` gets the same snapshot.

Steps:

- [x] `PictureRecorder.RecordedBytes` and `ClearRect`. `Clear()` forgets a recording, so the erase has a name of its own. It is an empty `Clear` layer in a clip.
  - Apple M4 Pro, Release, KosmicKrisp: 3,891 passed, 10 skipped, no warnings. A later erase and the count allocate nothing. Instructions against `4fb14d7e`, Dashboard, Moving shapes, Map, Board, Icons: 0.006, 0.004, 0.008, 0.016, 0.000 % without PGO and -0.094, 0.093, -0.059, 0.012, 0.000 % with it. Other programs used 1.7 cores and 20 % of the GPU.
- [x] `ContinuesTarget` in both renderers. Tests cover the same recording twice, one recording or ten, an empty `Source`, a first backdrop and replay of GPU commands.
  - On an Apple M4 Pro with KosmicKrisp, the Release build had no warnings. 3,922 tests passed and 10 were skipped. After warmup, continued drawing with a mode and a blur allocated no managed memory on the calling thread in either renderer.
  - Against `775f7bfa`, the instruction counts for Dashboard, Moving shapes, Map, Board and Icons changed by +0.0041, -0.0091, -0.0028, +0.0187 and +0.0044 % without PGO. With PGO they changed by -0.0887, -0.0070, -0.3313, -0.0196 and +0.0004 %.
  - With PGO, Icons rose by 0.303 % in the first pair. Across nine pairs in alternating order the minimum rose from 15,351,956 to 15,367,891 (+0.1038 %) and the median from 15,414,661 to 15,414,721 (+0.0004 %). Both differences were within the 0.2 % spread seen with unchanged code.
- [x] A continued recording counts as a small area in both renderers. Tests draw 1,000 times between two frames of a window and on a renderer that draws only a canvas.
- [x] Text has gray edges throughout a continuation. Opaque targets keep alpha one after each root draw. Tests divide random draws between recordings and check the bounds of blurs, shadows and filter graphs.
- [x] A mode can replace a faint color in a bitmap. Pixels beside it keep their bytes, including colors behind zero alpha.
- [x] A continued frame keeps the target format for 16-bit UNorm and 32-bit floats. Before a blur, a backdrop copies whole pixels to a page with 16-bit floats.
- [x] [`DrawingSurface`](../../doc/surfaces.md) with a live view and snapshots, including drawing into itself, in both renderers. `WritableBitmap.Snapshot` shares pixels until the next write.
  - A snapshot, a redraw history or GPU commands can still read an earlier version. Only a complete recording replaces it. The GPU can divide long series of modes between submissions when no live image needs to be read twice.
  - 160 focused checks passed, including disposal, replay, incomplete recordings, division into cells and the examples in the docs. Drawing and showing a surface allocated no managed memory on the calling thread after warmup.
- [x] `BlendSpace.EncodedSrgb` for HTML canvases in both renderers. Each pixel holds four bytes, with the numbers of sRGB multiplied by alpha. The GPU uses UNorm. Straight bytes convert directly to and from the products.
  - Only the encoded canvas leaves out the pattern against bands on an 8-bit target. A later draw or read sees the rounded colors. An ordinary frame keeps its pattern even with `ContinuesTarget`.
  - [Tests](../../src/XenoAtom.Drawing.Vulkan.Tests/EncodedSurfaceTests.cs) copy all 32,896 pairs of product and alpha through views, snapshots and layers. They also check the stored bytes before a sampler or a read can limit them to alpha.
  - On an Apple M4 Pro with KosmicKrisp, the Release build had no warnings. Across 11 groups, 4,668 tests passed and 10 were skipped. After warmup, a write, a draw, a display and a read allocated no managed memory on the calling thread in either blend space.
  - Against `e10c1918` without PGO, instructions rose by 0.0077 % for Dashboard, 0.0032 % for Moving shapes, 0.0005 % for Map, 0.0118 % for Board and 0.0003 % for Icons. For a stroke, display and read on a linear 3840 × 2160 canvas, median frame time over five pairs went from 2.4726 to 2.4382 ms on the CPU and from 0.7610 to 0.7413 ms with Vulkan.
  - For 1920 × 1080 straight RGBA bytes, converting directly instead of going through `Color` cut the CPU write from 7.7482 to 0.6375 ms and the read from 16.9690 to 1.8654 ms. With Vulkan the write went from 7.8666 to 0.7850 ms and the read from 17.4952 to 2.4197 ms, including the wait in `CopyTo`.
  - Seven rounds alternated the display order of three 3072 × 2048 canvases. At full size the median GPU times for linear, encoded with alpha and encoded opaque were 0.2832, 0.5101 and 0.4813 ms. At 80 % they were 0.2287, 0.5064 and 0.5027 ms.
  - The extra time for the opaque encoded canvas over the linear one had a paired median of 0.2003 ms at full size (range −0.2529 to +0.2607 ms) and 0.2754 ms at 80 % (range +0.2608 to +0.3973 ms). Both medians were below 0.3 ms, so the existing sampler decodes the UNorm texture without a separate sRGB view.
- [x] [`Write` and `BeginRead`](../../doc/surfaces.md#writing-and-reading-pixels) for straight, opaque and `PremultipliedEncoded` RGBA and BGRA bytes. `SurfaceRead.IsCompleted` checks without waiting. Its memory can be used again once the GPU is done and the caller has let go of it.
- [x] A worker can copy and dispose a read while the surface keeps drawing. `DrawingSurface.Trim` releases spare versions and unused read buffers.
- [x] The GPU reuses one copy per working format. A frame allows 4,096 extra passes in a row for modes and backdrops. A test draws 301 overlapping layers with `Difference`, beyond the old limit of 256.
  - Even with a shared copy, too many passes in one command buffer can lose the device. In isolated runs on an M4 Pro with KosmicKrisp, both sizes completed 16,384 passes and timed out at 32,768. At 65,536 on the small target the driver aborted the test host.
  - For 4,096 passes covering the whole target, the median of three frames including submission and GPU completion was 373.67 ms at 96 × 64 and 1,655.87 ms at 3072 × 2048. Recording alone took 187.95 and 199.43 ms.
- [x] [Canvas tests](../../src/XenoAtom.Drawing.Vulkan.Tests/CanvasRenderingTests.cs) replay a chart, a game and a drawing program. The tests include the following calls from [web-platform-tests](https://github.com/web-platform-tests/wpt/tree/master/html/canvas/tools/yaml).
  - [Drawing into the same canvas](https://github.com/web-platform-tests/wpt/blob/master/html/canvas/tools/yaml/drawing-images-to-the-canvas.yaml), [a source outside the canvas](https://github.com/web-platform-tests/wpt/blob/master/html/canvas/tools/yaml/compositing.yaml), [erasing with a clip or transform](https://github.com/web-platform-tests/wpt/blob/master/html/canvas/tools/yaml/drawing-rectangles-to-the-canvas.yaml) and [the order of the bytes](https://github.com/web-platform-tests/wpt/blob/master/html/canvas/tools/yaml/pixel-manipulation.yaml) give the same results in either blend space. The [global alpha cases](https://github.com/web-platform-tests/wpt/blob/master/html/canvas/tools/yaml/compositing.yaml) mix a fill and a second canvas with the numbers of sRGB.
- [x] The [Gallery page](../../doc/gallery.md#surfaces) shows three steps of one drawing.

**Zero allocations:** a canvas that is drawn, shown and read in each frame. Only a snapshot is a new object.

## 2. The colors of the screen

Colors are already right inside: `Color` holds every gamut, layers have 16-bit floats, and white is 203 cd/m² as in CSS. Only the last pass knows nothing but sRGB.

- **For the screen, all of it happens in the last pass**, in a pipeline of its own. The shaders that draw do not change.
- **What a canvas mixes is another question.** One in Display P3 mixes the encoded numbers of P3, which cannot be done at the end, and its colors must not be cut to sRGB before. So a surface has a space in which it mixes and stores, beside today's two. Its colors are converted before they are mixed, on the processor where that is possible. A surface with the space of today costs what it costs today.
- **The headroom comes from the application**, because Vulkan does not know it. It can change in each frame.

Steps in XenoAtom.Graphics, on a branch and then as a package:

- [ ] Color spaces and formats of a swapchain: Display P3, linear sRGB with floats, PQ and HLG, with the metadata for HDR.
- [ ] Textures of other programs: Direct3D 11 on Windows, IOSurface on macOS. These are the frames of hardware decoders and of other processes. DMA-BUF on Linux is there.
- [ ] The time when a frame is shown.

Steps here:

- [x] `OutputColor` in both renderers, compared with exact formulas. A sample shows a P3 and an HDR picture in a window.
  - Apple M4 Pro, Release, KosmicKrisp: `B10_G10_R10_A2_UNorm` target support, `ColorPrimaries`, `OutputCurve`, `OutputColor`, exact `double` reference (`OutputColorReference`), lazy `OutputPass` on Vulkan with 16-bit float working target (32-bit only for 32-bit targets), `HdrLines` (`Vector128<float>` tables within 0.1 of a 10-bit step everywhere), Display P3 dithering without clipping out-of-sRGB colors, `Gallery` `wide-gamut` page (saved as Display P3 PNG with `cICP`) + `--p3`/`--hdr`/`--pq` window modes. Zero managed allocations in steady state when `Headroom` changes every frame.
  - Five-scene instruction counts (Dashboard, Moving shapes, Map, Board, Icons): Vulkan `FrameBuilder` against `fb76b7e5`: `-0.0015, -0.0014, +0.0286, +0.0527, +0.0079 %` without PGO; `+0.0037, -0.0024, -0.0064, +0.0082, -0.0732 %` with PGO (Map and Icons from 5 alternating pairs). CPU `BitmapRenderer` (`MaxThreads = 1`, without PGO) against `9f5ae26a`: `+0.0183, +0.0030, +0.0158, +0.0114, +0.0231 %`. All within +0.1 %.
  - CPU `Pq` and `Hlg` (1000 × 1000 gradient, `Rgb10Srgb`, Apple M4 Pro): `Math.Pow`/`Math.Log` in `double` took 52.96 ms/MPix (`Pq`) and 13.94 ms/MPix (`Hlg`) on 1 thread (11.77 / 2.63 ms on 14 threads); `HdrLines` reduced this to 5.75 ms/MPix (`Pq`, 5.69 min) and 5.67 ms/MPix min (`Hlg`) on 1 thread (1.37 / 1.24 ms min on 14 threads; same-turn `Display P3` `Srgb` into `Rgb10Srgb` took 7.42 ms/MPix min on 1 thread, 1.81 ms on 14 threads).
  - Last pass at 3072 × 2048 on Apple M4 Pro (KosmicKrisp; working target 72.5 MiB = 12 bytes/px for all 16-bit float working target modes): Display P3 8-bit full frame +0.11 ms (p10) / +0.13 ms (median), 64 × 64 `Area` 0.034 ms (+0.000 ms); 16-bit float `Linear` (`Headroom = 4`) full frame +0.13 ms (p10) / +0.17 ms (median), 64 × 64 `Area` 0.034 ms (+0.000 ms); 10-bit Rec. 2020 `Pq` full frame +0.32 ms (p10), 64 × 64 `Area` 0.036 ms (+0.000 ms) (other programs used 0.7–1.2 cores and 0.1–0.2 % GPU).
  - Real wide-gamut/HDR screens were not inspected by hand yet.
- [ ] A canvas in Display P3 and one with 16-bit floats. Tests: a red that sRGB does not have, a transparent gradient between two such colors, reading back as P3 and as sRGB.
- [ ] Photos with a gain map, made once for each image and headroom, and `dynamic-range-limit` of CSS.

HDR cannot be tested in the CI beyond its numbers. The real screens are looked at by hand.
