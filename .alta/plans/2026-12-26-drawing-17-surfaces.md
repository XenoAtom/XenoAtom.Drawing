---
title: "Drawing 17: surfaces that keep their pixels, and the colors of the screen"
status: done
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

- [x] Color spaces and formats of a swapchain: Display P3, linear sRGB with floats, PQ and HLG, with the metadata for HDR. Released in XenoAtom.Graphics 1.3.0.
- [x] Textures of other programs (Direct3D 11 on Windows, IOSurface on macOS; DMA-BUF on Linux was there), and the time when a frame is shown. Written, and tested on this Mac and with Lavapipe. They stay on a branch of XenoAtom.Graphics until their tests have run on Windows, which is a step of [plan 10](2026-12-25-drawing-10-ready.md) and [a known issue](../../doc/known-issues.md#images-and-video) until then.

Steps here:

- [x] `OutputColor` in both renderers, compared with exact formulas. A sample shows a P3 and an HDR picture in a window.
  - Apple M4 Pro, Release, KosmicKrisp: `B10_G10_R10_A2_UNorm` target support, `ColorPrimaries`, `OutputCurve`, `OutputColor`, exact `double` reference (`OutputColorReference`), lazy `OutputPass` on Vulkan with 16-bit float working target (32-bit only for 32-bit targets), `HdrLines` (`Vector128<float>` tables within 0.1 of a 10-bit step everywhere), Display P3 dithering without clipping out-of-sRGB colors, `Gallery` `wide-gamut` page (saved as Display P3 PNG with `cICP`) + `--p3`/`--hdr`/`--pq` window modes. Zero managed allocations in steady state when `Headroom` changes every frame.
  - Five-scene instruction counts (Dashboard, Moving shapes, Map, Board, Icons): Vulkan `FrameBuilder` against `fb76b7e5`: `-0.0015, -0.0014, +0.0286, +0.0527, +0.0079 %` without PGO; `+0.0037, -0.0024, -0.0064, +0.0082, -0.0732 %` with PGO (Map and Icons from 5 alternating pairs). CPU `BitmapRenderer` (`MaxThreads = 1`, without PGO) against `9f5ae26a`: `+0.0183, +0.0030, +0.0158, +0.0114, +0.0231 %`. All within +0.1 %.
  - CPU `Pq` and `Hlg` (1000 × 1000 gradient, `Rgb10Srgb`, Apple M4 Pro): `Math.Pow`/`Math.Log` in `double` took 52.96 ms/MPix (`Pq`) and 13.94 ms/MPix (`Hlg`) on 1 thread (11.77 / 2.63 ms on 14 threads); `HdrLines` reduced this to 5.75 ms/MPix (`Pq`, 5.69 min) and 5.67 ms/MPix min (`Hlg`) on 1 thread (1.37 / 1.24 ms min on 14 threads; same-turn `Display P3` `Srgb` into `Rgb10Srgb` took 7.42 ms/MPix min on 1 thread, 1.81 ms on 14 threads).
  - Last pass at 3072 × 2048 on Apple M4 Pro (KosmicKrisp; working target 72.5 MiB = 12 bytes/px for all 16-bit float working target modes): Display P3 8-bit full frame +0.11 ms (p10) / +0.13 ms (median), 64 × 64 `Area` 0.034 ms (+0.000 ms); 16-bit float `Linear` (`Headroom = 4`) full frame +0.13 ms (p10) / +0.17 ms (median), 64 × 64 `Area` 0.034 ms (+0.000 ms); 10-bit Rec. 2020 `Pq` full frame +0.32 ms (p10), 64 × 64 `Area` 0.036 ms (+0.000 ms) (other programs used 0.7–1.2 cores and 0.1–0.2 % GPU).
  - Real wide-gamut/HDR screens were not inspected by hand yet.
- [x] A canvas in Display P3 and one with 16-bit floats. Tests: a red that sRGB does not have, a transparent gradient between two such colors, reading back as P3 and as sRGB.
  - `BlendSpace.EncodedDisplayP3` (for canvases, `RenderOptions`, filter steps, `PictureImage`, planes, 3D spaces, and gradients) and `SurfaceOptions.IsFloat16` (8 bytes/pixel `R16_G16_B16_A16_Float` storage in any blend space; encoded float surfaces keep values outside 0 to 1 with the mirrored sRGB curve; `Linear` float surfaces preserve additive alpha-0 light while encoded surfaces zero it on write). No new `BitmapFormat`: to produce float16 HTML `ImageData`, an engine reads straight `BitmapFormat.RgbaF16Linear` and applies the Display P3 matrix (when needed) and mirrored sRGB curve in `float`; across `[0, 1]` the half-float round trip adds at most `0.000031` in sRGB and `0.00034` in Display P3 (saturating above encoded `106.9`), smaller than the `0.00049` half-ULP error of a browser's premultiplied float16 store.
  - `FilterPlan` cuts cross-gamut filter graphs on clipped targets once at the end with `FilterOperation.CutColor` (zero cost for sRGB + Linear SVG graphs). `SurfaceTransfer.SanitizeHalfRow` sanitizes `NaN` to 0, clamps infinite colors to ±65,504 with their sign, and clamps alpha to `[0, 1]` using `Vector128<ushort>` (verified bit-for-bit against scalar over all 65,536 half-float bit patterns; 1920 × 1080 raw half-float row pass on Apple M4 Pro: `14.684 ms` scalar → `4.205 ms` `Vector128`, `3.49×`; end-to-end 1080p `Linear f16` `PremultipliedLinear` write `1.008 ms` CPU / `2.211 ms` Vulkan).
  - [Tests](../../src/XenoAtom.Drawing.Vulkan.Tests/DisplayP3AndFloatSurfaceTests.cs) (CPU and Vulkan), zero-allocation checks in [SurfacePixelTests](../../src/XenoAtom.Drawing.Vulkan.Tests/SurfacePixelTests.cs) (0 bytes across all 6 surface kinds in both renderers), `wide-gamut` [Gallery page](../../doc/gallery.md#wide-gamut-and-hdr), and updated [surfaces](../../doc/surfaces.md) and [web-engine](../../doc/web-engine.md) docs.
  - **Five-scene instruction counts without PGO (`e6553a7f` → `d67eed1a`, Apple M4 Pro, Release; Dashboard, Moving shapes, Map, Board, Icons):**
    - Vulkan `FrameBuilder` (`Linear`): `-0.071, +0.116, -0.054, +0.090, -0.068 %`
    - CPU `BitmapRenderer` (`MaxThreads = 1`, `Linear`): `+0.029, -0.029, +0.050, +0.045, +0.036 %`
    - Vulkan `FrameBuilder` (`EncodedSrgb`): `+0.128, +0.212, +0.079, +0.183, +0.116 %`
    - CPU `BitmapRenderer` (`MaxThreads = 1`, `EncodedSrgb`): `+0.034, -0.018, +0.064, +0.057, +0.055 %`
  - **What a canvas costs (Apple M4 Pro, Release, without PGO).** One thread of the processor, warmed up, median of three rounds in ms. A stroke into a canvas of 3840 × 2160, the whole canvas shown at its size, and 1920 × 1080 straight pixels written and read, also for a canvas on the GPU. The instructions of the 8-bit kinds that were there before stay within 0.4 % of `e6553a7f`.

| Canvas (straight format) | Stroke | Show | Write | Read | Write, GPU | Read, GPU |
| :--- | ---: | ---: | ---: | ---: | ---: | ---: |
| `Linear`, before (`Rgba8Srgb`) | 0.59 | 24.6 | 4.45 | 5.42 | 5.13 | 6.03 |
| `Linear` (`Rgba8Srgb`) | 0.61 | 25.2 | 4.32 | 5.20 | 5.05 | 5.88 |
| `EncodedSrgb`, before (`Rgba8Srgb`) | 0.56 | 26.7 | 0.81 | 1.80 | 1.44 | 2.59 |
| `EncodedSrgb` (`Rgba8Srgb`) | 0.58 | 27.3 | 0.75 | 1.79 | 2.41 | 2.62 |
| `EncodedDisplayP3` (`Rgba8DisplayP3`) | 0.57 | 35.8 | 0.79 | 1.78 | 2.19 | 2.69 |
| `Linear`, 16-bit floats (`RgbaF16Linear`) | 0.56 | 33.0 | 5.20 | 6.26 | 6.36 | 6.98 |
| `EncodedSrgb`, 16-bit floats (`RgbaF16Linear`) | 0.57 | 37.1 | 9.69 | 17.5 | 10.8 | 18.3 |
| `EncodedDisplayP3`, 16-bit floats (`RgbaF16Linear`) | 0.58 | 41.9 | 10.9 | 18.7 | 12.1 | 19.6 |

  - The write of an encoded canvas on the GPU is about 1.2 ms at best in both versions. Its median moves between 1.3 and 2.5 ms from round to round, also before the change.
- [x] Photos with a gain map, made once for each image and headroom, and `dynamic-range-limit` of CSS.

### Photos with a gain map and HDR roll-off

- **Types:** `GainMapChannel`, `GainMapMetadata` (with one `ColorPrimaries Primaries`, `Automatic` = base primaries; base profiles outside sRGB/Display P3/Rec. 2020 are converted at decode, so the gain applies to converted colors) and `GainMapImage : ImageSource` (`Load`/`LoadAsync`/`Decode` like `Bitmap`, validating all metadata, non-empty bitmaps, and opaque `Gray8Srgb`/`Rgba8Srgb` map). `BitmapInfo.HasGainMap` comes from the primary JPEG alone. One `double? PeakLuminance` (cd/m²) on `BitmapInfo`, `VideoFormat`, and read-only on `Bitmap` (from PNG `cLLI` if > 0, else `mDCV`; propagated by `BitmapDecodeOptions.CreateBitmap`). `ImageOptions.MaxHeadroom` and `ImagePattern.MaxHeadroom` cap effective headroom without growing recorded commands when unset.
- **Effective headroom and formula:** `MaxHeadroom` starts from what is shown without it and only lowers: for a gain map, $H = \min(\text{Headroom} \mathbin{??} \text{BaseHeadroom}, \text{MaxHeadroom} \mathbin{??} \infty)$; for PQ/HLG roll-off, $H = \min(\text{Headroom} \mathbin{??} \infty, \text{MaxHeadroom} \mathbin{??} \infty)$. Without `Headroom`, a gain map draws `Base` with zero cost (unless `MaxHeadroom < BaseHeadroom`) and PQ/HLG draws as today. An sRGB target caps at $H = 1$ when `Headroom` is set. Weight $w = \text{clamp}((\log_2 H - \log_2 H_b) / (\log_2 H_a - \log_2 H_b), 0, 1)$, negated when $H_a < H_b$ (HDR base) and $0$ when $H_a = H_b$; per channel $g = \text{Min} + (\text{Max} - \text{Min}) \cdot v^{1/\gamma}$, $I_{\text{out}} = (I_{\text{base}} + \text{BaseOffset}) \cdot 2^{w g} - \text{AlternateOffset}$.
- **Non-color map data and orientation:** gain map bytes are logarithms with a gamma, never colors: they bypass sRGB curves, ICC profiles (the secondary JPEG's ICC is read only to resolve alternate primaries), dithering, and `ImagePyramid` (their own halving averages raw map values without sRGB linearization). The map inherits the base's EXIF orientation; `IgnoreOrientation`, `MinSize`, `MaxWidth`, `MaxHeight` and combined `MaxMemory` apply to both.
- **Files:** JPEG with ISO/IEC 21496-1 (`APP2 urn:iso:std:iso:ts:21496:-1`, primary has version only, secondary has full metadata) and XMP (`APP1 hdrgm:` with spec defaults and `rdf:Seq` per-channel lists; secondary found via MPF or GContainer XMP), parsed with a zero-allocation UTF-8 XML reader (`XmpXmlReader`, adding 16 KB to NativeAOT `HelloDrawing` vs 3,775 KB for `System.Xml`). ISO wins when both are present. Denominator 0 or missing/damaged secondary throws `BitmapDecodeException` in `GainMapImage`, while `Bitmap.Load` still returns the base.
- **Applied levels and moving headroom:** each applied `R16F` level is computed directly from the same level of base and map (never `AddLevels` on the applied texture; all levels are allocated from the start with `HasLevels = true`). Both renderers share `GainMapMapping` ($r = s M_0 / W_0$, map level $L$ is the smallest with $r / 2^L \le 1.5$, origin and scale in floats with `precise` in GLSL) and `ReduceRawRegion` ($2^L \times 2^L$ squares from level 0), so windows, crops, small copies and whole levels match bit-for-bit. Translucent 8-bit bases use 16-bit linear float before gain in both renderers so premultiplied values are never rounded to 8 bits. On Vulkan, each applied `ImagePage` owns its `GainMapPageSources` (base texture and single-level raw map textures per level, counted in `Bytes`); sources are dropped after `SweepInterval` frames without a weight change and first under budget pressure (protecting pages whose weight changed in this frame or the one before). Applied textures are keyed by weight (or $H$ and peak) and reused in place only when no recording can still read them (`ImagePage.Textures`, `Readers`), with zero managed allocations while headroom moves. One renderer per screen is documented for screens with different headrooms (Section 2.3), keeping single-entry zero-alloc moving headroom without doubling VRAM. `GainMapKernels.ApplyRows` uses `Vector128<float>` SIMD (`VectorMath.Exp2`/`Pow`) across `SharedWork` threads (`GainMapRows`), and `ImageReducer.ReduceRaw` builds all requested raw map levels in one multi-threaded pass (verified bit-for-bit against `ReduceRawRegion`). Twenty 12 MP photos at 800 × 600 px use level 2 (~158 MB applied + ~75 MB source = ~233 MB vs 2.56 GB naive). `PictureImage`, planes, `ImageSlot` and `DrawingSurface` track headroom dependency (`DrawingSurface` has no output headroom, showing `Base` unless `MaxHeadroom < BaseHeadroom`), and `PipelineFinder` / `VulkanRenderer.PrepareAsync` prepares gain-map and roll-off pipelines ahead of time.
  - **Apple M4 Pro, Release, before (`9afd479a`) vs after (`1c95a62b`) SIMD + threading (median of 5):**
    - CPU 4000 × 3000 1/4-gray-map 1:1 moving headroom (`apply` delta = moving − steady): `gamma = 1` 1t `211.24 -> 147.10 ms` (`apply` `122.70 -> 58.15 ms`, 2.1×), 8t `135.39 -> 18.58 ms` (`apply` `123.78 -> 6.82 ms`, 18.1×); `gamma = 1.1` 1t `263.85 -> 170.25 ms` (`apply` `176.14 -> 80.45 ms`, 2.2×), 8t `187.41 -> 23.52 ms` (`apply` `175.77 -> 11.76 ms`, 14.9×).
    - First frame of 4000 × 3000 photo drawn at 800 × 600 (median of 5 cold photos): 1/4 gray map CPU 1t `86.14 -> 59.28 ms` (1.45×), 8t `75.25 -> 37.67 ms` (2.0×); full 4000 × 3000 RGB map CPU 1t `157.01 -> 92.44 ms` (1.7×), 8t `152.07 -> 42.69 ms` (3.6×), Vulkan `36.01 -> 10.86 ms` (3.3×).
  - **Five-scene instruction counts (Dashboard, Moving shapes, Map, Board, Icons):** `9afd479a` vs `f9188b5d` — Vulkan `FrameBuilder` PGO=0 `-0.001%..-0.493%`, PGO=1 `-0.001%..-0.458%`; CPU `BitmapRenderer` (`MaxThreads = 1`, PGO=0) max `+0.0054%`. Refactor `f9188b5d` vs `1ef2b40e` — Vulkan PGO=0 `-0.002%..+0.003%`, CPU `MaxThreads = 1` PGO=0 `-0.000%..-0.012%`, library lines `89,120 -> 88,667` (`-453`). Local tests on `f16e9f63`: 5,217 passed, 10 skipped, 0 failed.
- **HDR roll-off (PQ and HLG):** hue-preserving $C^1$ rational knee in Rec. 2020 linear light on $M = \max(R, G, B)$ with $K = \min(1, 0.75 + 0.25(H - 1))$, $u = \min(M, P) - K$, $L = P - K$, $D = H - K$, $f(M) = K + D u / (D + u(1 - D / L))$ when $P > H$ and $M > K$ (for $H = 1$, PQ white 1.0 becomes 0.875). Runs per level for HDR `Bitmap`s with `PeakLuminance` and in a separate lazy video pipeline (non-Rec. 2020 video goes through Rec. 2020 for $M$).

| Input (× white, $P = 4{,}000\text{ cd/m}^2$) | Ours $H=1$ | Chromium $H=1$ | Ours $H=2$ | Chromium $H=2$ | Ours $H=4$ | Chromium $H=4$ |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 0.25 (51 cd/m²) | 0.250 | 0.200 | 0.250 | 0.223 | 0.250 | 0.236 |
| 0.50 (102 cd/m²) | 0.500 | 0.334 | 0.500 | 0.401 | 0.500 | 0.447 |
| 0.75 (152 cd/m²) | 0.750 | 0.429 | 0.750 | 0.548 | 0.750 | 0.636 |
| 1.00 (203 cd/m²) | 0.876 | 0.501 | 1.000 | 0.670 | 1.000 | 0.808 |
| 2.00 (406 cd/m²) | 0.961 | 0.670 | 1.514 | 1.010 | 1.781 | 1.361 |
| 4.00 (812 cd/m²) | 0.985 | 0.808 | 1.781 | 1.361 | 2.631 | 2.082 |
| 10.00 (2,030 cd/m²) | 0.997 | 0.933 | 1.945 | 1.753 | 3.558 | 3.151 |
| 19.70 (4,000 cd/m²) | 1.000 | 1.000 | 2.000 | 2.000 | 4.000 | 4.000 |

- **Real-file comparison against macOS ImageIO (`kCGImageSourceDecodeToHDR`, 9 files outside the repository, relative linear error):**

| File kind | Format | Median | 95 % | Max |
| :--- | :--- | ---: | ---: | ---: |
| Phone photo 1 (Display P3, 1/4 gray map) | XMP | 0.0055 | 0.0157 | 0.2227 |
| Phone photo 2 (Display P3, 1/4 gray map) | XMP | 0.0044 | 0.0149 | 0.2217 |
| Camera photo 1 (Display P3, 3-ch map) | XMP | 0.0015 | 0.0115 | 0.0602 |
| Camera photo 2 (Display P3, 3-ch map) | XMP | 0.0027 | 0.0098 | 0.0351 |
| High-headroom photo (sRGB, 3-ch map) | XMP | 0.0011 | 0.0121 | 0.3470 |
| HDR photo (Display P3, 3-ch map) | ISO + XMP | 0.0011 | 0.0145 | 0.0574 |
| HDR ramp chart (sRGB, 3-ch map) | ISO | 0.0031 | 0.0181 | 0.0471 |
| Wide-gamut P3 chart (sRGB base, P3 alt) | ISO | 0.0152 | 0.1011 | 0.2203 |
| Wide-gamut Rec. 2020 chart (sRGB base, 2020 alt) | ISO | 0.0178 | 0.4411 | 0.6290 |

On the two wide-gamut charts with `use_base_colour_space = false`, our decoder applies the gain in the secondary JPEG's Display P3 or Rec. 2020 primaries per ISO/IEC 21496-1 (yielding extended linear sRGB values down to -0.22 and -0.67 on cyan), whereas macOS ImageIO applies the gain in the base sRGB primaries.

- **Smaller levels ("halve both, then apply" vs "apply at level 0, then halve in linear light", PQ error at $H = 4$, 1 px star at $H = 8$):** a smaller map waits at level 0 until the base level shrinks below the map's size (`GetMapLevel`), so its pixels are not blurred before the base reaches the same resolution.

| Image | Level | Mean PQ | Max PQ | > 5 % PQ |
| :--- | :---: | ---: | ---: | ---: |
| Phone photo 1 (4080 × 3072, 1/4 map) | 1 / 2 / 3 | 0.0000 / 0.0002 / 0.0002 | 0.0143 / 0.0561 / 0.0502 | 0.00 / 0.00 / 0.00 % |
| Phone photo 2 (4080 × 3072, 1/4 map) | 1 / 2 / 3 | 0.0000 / 0.0002 / 0.0002 | 0.0105 / 0.0422 / 0.0492 | 0.00 / 0.00 / 0.00 % |
| Camera photo 1 (2400 × 3000, full map) | 1 / 2 / 3 | 0.0007 / 0.0020 / 0.0037 | 0.2271 / 0.2070 / 0.1866 | 0.09 / 0.32 / 0.57 % |
| Camera photo 2 (3000 × 2098, full map) | 1 / 2 / 3 | 0.0001 / 0.0003 / 0.0005 | 0.1048 / 0.0974 / 0.0951 | 0.01 / 0.01 / 0.02 % |
| High-headroom photo (512 × 768, full map) | 1 / 2 / 3 | 0.0001 / 0.0002 / 0.0003 | 0.0197 / 0.0300 / 0.0392 | 0.00 / 0.00 / 0.00 % |
| HDR photo (550 × 367, full map) | 1 / 2 / 3 | 0.0015 / 0.0027 / 0.0042 | 0.0635 / 0.0618 / 0.0695 | 0.03 / 0.10 / 0.42 % |
| Synthetic 1 px bright star (0.01 vs 1, $H = 8$) | 1 / 2 / 3 | 0.0099 / 0.0423 / 0.1312 | 0.1583 / 0.1691 / 0.1312 | 6.25 / 25.00 / 100.00 % |

HDR cannot be tested in the CI beyond its numbers. The real screens are looked at by hand.
