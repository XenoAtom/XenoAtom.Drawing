---
title: "Drawing 4: the renderer, first slice"
status: done
created: 2026-12-25
summary: Record a picture, turn its paths into tiles, draw it with Vulkan, and keep its data on the GPU. Solid colors only. The comparison with Skia at its end decides whether the architecture stands.
---

# Drawing 4: the renderer, first slice

Read [the overview](2026-12-25-drawing-00-overview.md) first. This plan adds pictures and tiles to `src/XenoAtom.Drawing/`, which plan 7 began with the bitmaps, and creates `src/XenoAtom.Drawing.Vulkan/`. It needs plans 1, 2 and 3 (XenoAtom.Graphics 1.1.0 from nuget.org).

It is narrow and complete: few features, but recording, tiles, shaders, reuse, tests and measurements all exist at the end. Plans 6, 7 and 8 add to this without changing its shape.

## The API

```csharp
var recorder = new PictureRecorder();
recorder.FillRect(new RectF64(0, 0, 800, 600), Colors.White);
recorder.FillRoundedRect(card, Colors.SteelBlue, transform);
recorder.Fill(path, Colors.Teal, transform);
recorder.Stroke(path, new Stroke(2) { Join = LineJoin.Round }, Colors.Black, transform);
using (recorder.Clip(bounds)) recorder.Draw(otherPicture, scroll);
Picture picture = recorder.Finish();          // immutable, shared between threads

using var renderer = new VulkanRenderer(device);
renderer.Render(commands, framebuffer, picture, RenderOptions.Default);
```

- A `Picture` can contain other pictures with a transform. This is the unit that stays on the GPU: a list that scrolls is one picture, drawn at another place.
- `Render` records commands, it does not submit them. The command buffer can be submitted late, more than once, or never (see "Data that stays on the GPU").
- `Paint` is a small value or an immutable object. A `Color` converts to it. Plan 8 adds gradients and images: leave the place for them.
- Clips in this plan: rectangles, and rounded rectangles in the shader.
- Errors: a call with NaN draws nothing. The docs say so. Nothing throws for the content of a drawing.

## How it works

```mermaid
flowchart LR
  P["Picture"] --> E{"Data on the GPU?"}
  E -->|"yes"| T["Table: place, clip, color"]
  E -->|"no"| F["Flatten, sort into tiles"] --> B["Buffer of the picture"] --> T
  T --> S["Schedule: passes in order, opaque parts first in each"] --> V["Draws"]
```

- **Tiles of 16×16 pixels.** For each tile that an outline touches: its place, the winding number at its **upper left corner**, and its edges with two bytes per coordinate. An edge that crosses the left side of a tile changes the winding along that side: it leaves a vertical closing edge there. A rectangle that runs through a whole tile from $y=3.25$ to $9.25$ is the test for it. A point on the border of two tiles belongs to one of them, by one rule for all. The winding goes on through empty tiles, and an outline cut off at the left of the view still counts. Between two touched tiles of a row, one quad covers the inside. The sorting is in `XenoAtom.Drawing`, without Vulkan, so that plan 9 uses it too.
- **The fragment shader** adds up the signed area of the edges. This is exact while the winding numbers in a tile take two neighboring values. Two equal contours that cover half a pixel would add up to a full one, so the CPU marks the tiles where contours overlap, and the shader computes 16 samples with the fill rule for them. Find a cheap and safe mark. Strokes overlap themselves at joins: count how many tiles are marked in the scenes.
- **Limits.** Any number of edges can lie in one pixel, and neither smaller tiles nor an atlas change that. So the number of edges per tile, the winding number, the offsets in buffers and the work of the shader have checked limits. Beyond them, the CPU computes the coverage of the tile with the reference algorithm of the package, and the tile becomes bytes in the atlas. This way always ends.
- **Depth.** Every draw has a depth in the order of the painter. Only fragments that are opaque **and** fully covered write it, in a first pass from front to back: tiles that are completely inside, and the inside of formula shapes. Everything else follows in the order of the painter, with the depth test and without writing. When a pass has more draws than depth has values, it is split. A framebuffer without a depth target is drawn in the order of the painter.
- **Passes.** The schedule is a list of passes with what each one reads. This plan has one pass and the conversion at the end, but the list is there, because plan 8 adds layers, and draws that read what is below them.
- **Formula shapes:** rectangle, rounded rectangle, ellipse, line, and the strokes of these. One quad each. Straight rectangles on whole pixels need no blending.
- **Reuse.** The data of a path depends on its scale and rotation and on the fraction of its position. A move by whole pixels reuses all. Another scale needs new tiles, however small the change: at 4,000 pixels from the origin, a zoom of 1.001 moves an edge by 4 pixels. Flattened lines are kept apart from the tiles, and serve other scales while their error, after the matrix, is proven to be within the tolerance.
- **Memory** has a budget and an order in which old data goes. A place in a buffer or an atlas is written again only when no recording needs it: pages only grow, and a full page is replaced by a new one, or `CommandBuffer.CurrentRecording` of plan 3 says that the recording has ended (`RecordingToken.IsReleased`). Recordings do not end in the order in which they began, so a page keeps the token of **every** recording that reads it.
- **Few pipelines**, all created with the renderer, with the pipeline cache of XenoAtom.Graphics.
- **C# structs for the shaders** are generated or checked by a test, so that a mistake in a layout fails a test.

## What the other plans give

**Values** (plan 1, `doc/primitives.md`)
- Pass points, sizes, rectangles and colors by value, and matrices and `RoundedRectF64` with `in`.
- `first * second` applies `first` first. `default(Matrix3x2F64)` is not the identity.
- `RectF64.Union` ignores empty rectangles, so the bounds of points come from `RectF64.FromPoints`.
- `Matrix3x2F64.Transform(points, result)` writes `PointF64` or `PointF32` for many points. The result must not overlap the points, except `PointF64` exactly in place.
- The machine code test covers every public method of the `*Callers` classes and every method of the `*Kernels` classes of Primitives. Do the same for the kernels of the tiles.

**Paths and strokes** (plan 2, `doc/paths.md`)
- Of the budget of 0.125 pixels, the lines of a curve or of a stroke use 0.1 (`PathFlattener.DefaultTolerance`). The rest is for the coordinates of the tiles.
- Lines arrive in an `ILineSink`, a struct, in batches. `Flatten` and `Stroke` take the view and do less work outside of it.
- Fill the outline of a stroke with `FillRule.NonZero`. Its winding number is at least 1 inside, never negative, and above 1 where the stroke covers itself.
- Ask `TryGetLine`, `TryGetRect`, `TryGetRoundedRect` and `TryGetEllipse` before the stroker: Skia is faster for the outline of a plain circle or rectangle, and the formula shapes need none.
- Hostile input can give very many lines: a stroke with 2 dash lengths and 6 segments gave 35 million in 0.6 s. The renderer has a limit of its own, and the docs say what is drawn beyond it.
- `GeometryPath.ContentComparer` finds an equal path for a cache.
- `XenoAtom.Drawing.Testing` has the exact reference (`ReferenceRasterizer`, `CoverageMap`), `StrokeReference`, `CurveVerifier`, and `PngFile` for pictures of a failure.

**XenoAtom.Graphics 1.1** (plan 3)
- `TextureUsage.MutableFormat` and `FramebufferAttachmentDescription.Format` give an sRGB view of a target. `GraphicsAdapter.Limits` has the limits.
- `CommandBuffer.CurrentRecording` costs 1.3 ns, and `RecordingToken.IsReleased` 0.36 ns. A token stays unreleased until its command buffer begins again, is reset or is disposed.
- On this Mac, `VK_DRIVER_FILES` must name KosmicKrisp, because an old MoltenVK is installed.

**Bitmaps** (plan 7, `doc/images.md`): `Bitmap.Encode` writes the golden images, and `Bitmap.Decode` reads them.

**Glyphs** (plan 2, `doc/glyphs.md`) are drawn in plan 6. For the atlas of this plan, the rules for a renderer matter now: a source is identified by its reference and held weakly, and the key of kept pixels has the whole scale on the screen, not the size of the run.

## Steps

- [x] `PictureRecorder` and `Picture`, compact in memory. Recording and drawing again without a snapshot allocates nothing once warm; `Finish()` allocates the arrays of the picture and nothing else. Measure all threads, not only the one that calls.
- [x] Tiles from lines, tested against the reference: draw the tiles with a slow C# version of the shader, and compare with the exact picture. Equal contours on top of each other, both fill rules, outlines beyond every side of the view.
- [x] The shaders and a first path on the screen of a test (a texture that is read back). Golden images: within 1 of 255 of the reference for area, in the float target. The samples have their own budget: write down the pattern, and the mean and the worst error.
- [x] Formula shapes, clips, and the order of draws with depth. An edge with a coverage of 0.4 over a background shows the other 0.6.
- [x] Data that stays on the GPU, the table per frame, the budget. Tests with recordings that are submitted late, or dropped.
- [x] The atlas for small paths that stay, filled by the GPU. Finished coverage cannot be intersected with a clip exactly, so an entry keeps the way to its edges, for the tiles where a clip meets it.
- [x] Linear blending into sRGB formats, the float working target with one conversion at the end, and the option for encoded blending, which then counts for layers too. The docs say what 8 bits cost: 32 black layers with an opacity of 1/255 over white change nothing, and a float target gives 241.
- [x] Vulkan in the CI: Lavapipe and the validation layers, as in the CI of XenoAtom.Graphics.
- [x] Scenes: a dashboard, a list that scrolls with a clip, icons, a large map, thousands of moving shapes. They stay in the repository as code or small files, and every later plan measures with them. Text joins them in plan 6.
- [x] **The Skia to compare with**, before the renderer is tuned. Strike2D (`~/code/Stackrift/Strike2D`, read only) builds Ganesh and has Graphite turned off, so find out which backends SkiaSharp 4.159 really runs here: Ganesh or Graphite, Metal or Vulkan. Write down the choice.
- [x] **The three ways to get coverage** once more, in the real renderer on Vulkan, with the upload: edges in the shader, bytes from the CPU, the atlas.
- [x] **The comparison with Skia** on this Mac: the same scenes, the same quality of the edges, time of the CPU with the upload, and time until the GPU is done, for a first frame, a frame where nothing changed, a scroll, and a frame where all changed. Median and spread of repeated runs.
- [x] `doc/drawing.md` and `doc/vulkan.md`, and the review.

## Results

### The Skia to compare with

SkiaSharp 4.159 on this Mac has Graphite on **Metal**. Graphite on Vulkan and on Dawn is not compiled in. Ganesh on Metal works too.

Both draw paths with 4 samples per pixel, so an edge has 5 levels. Graphite with `InternalMultisampleCount = 1` has 190 to 256 levels, from an atlas that the CPU fills; 8 and 16 silently give 4. Our edges have 256 levels. So there are two comparisons: **the fastest Skia**, with 4 samples, and **the Skia of the same quality**, which is Graphite with 1. Stars of 48 lines that fill 3072 × 2048 pixels, in milliseconds until everything is recorded, and until the GPU is done:

| Size and number | Ganesh | Graphite, 4 samples | Graphite, 1 sample |
|---|---|---|---|
| 48 px, 2688 | 1.2 / 2.1 | 1.3 / 2.0 | 19.5 / 21.6 |
| 192 px, 160 | 0.15 / 1.1 | 0.09 / 0.4 | 3.1 / 4.3 |
| 768 px, 8 | 0.02 / 0.24 | 0.01 / 0.24 | 0.69 / 1.5 |

The machine had other work: a second run gave up to twice as much for the first row.

### Recording

A shape takes 10 ns to record on this Mac, and about 84 bytes. Skia takes 25 ns for the same 5,000 shapes. Recording again after `Clear` allocates nothing, and `Finish` only the arrays of the picture. The recorder has no threads and no pools, so there is no other thread to measure. A path that is a rectangle, a rounded rectangle, an ellipse or a line is recorded as such.

**A recorder draws another recorder** (2026-12-29). A GUI records a group of controls again when one of them changes, and the arrays of its picture were the only thing it still allocated. `Draw(PictureRecorder, matrix)` copies the content behind what is there and moves its indices, as if the calls had been made there. So the renderers, the comparison of frames, the reader and the messages between processes know nothing of it.

- **Not a picture whose arrays are used again:** a picture never changes. Another thread can still draw it, and `RedrawHistory` compares pictures by reference.
- **Matrices are copied when something uses them.** The first version copied the whole list twice if there was a layer. After ten copies into each other, a rectangle in a layer had 2,047 matrices instead of 2.
- **Three differences from a picture:** a scope of `SharpEdges` also counts for what comes from a recorder. A single shape can take the opacity of the layer around it, which changes its edge where a clip of the layer cuts it. And content that switches between a picture and a recorder is drawn again once.
- **Times** on this Mac, to record the group and draw it (`GroupBenchmarks`):

| Buttons with 4 commands | As a picture | From its recorder |
|---|---|---|
| 1 | 132 ns, 672 bytes | 129 ns, 0 bytes |
| 40 | 2.36 µs, 14,400 bytes | 2.52 µs, 0 bytes |

### Tiles

`PathTiler` takes a path or a stroke, a matrix and a view, and fills a `TileList`; `TileBuilder` sorts the lines, and `TileCoverage` computes the bytes of a tile. None of them knows Vulkan.

- **Coordinates** are multiples of 1/2048 of a pixel, so both borders of a tile fit into 16 bits. The largest error of a pixel with one contour is below 0.002, half a step of 8 bits.
- **The origin** of the tiles is the first pixel of the shape, not of the screen. A small icon needs fewer tiles, and a shape moved by whole pixels has the same tiles.
- **Moves count, not places.** The outline walks from tile to tile. A move over the border between two rows changes the winding number of everything at its right, and a move over the border between two columns leaves a closing edge. The result does not depend on which tile a point on a border belongs to.
- **The mark for overlaps** is cheap: a convex path has none, and a tile that one curve crosses without turning back has none. In a marked tile, the shader looks at the edges that go through the inside of a pixel. One edge cannot overlap itself, and neither can two that follow each other. Only other pixels take 16 samples, and only if these find winding numbers that are more than one apart, the samples decide; otherwise the area is right. Horizontal edges cover nothing, but are kept for this rule.
- **The inner loop** is `TileKernels.AddLinesInTile`: the lines of an outline as long as it stays in a tile. `MachineCodeTests` in `XenoAtom.Drawing.Tests` reads its machine code, from the small program `XenoAtom.Drawing.MachineCode`. The test found that each point went over the stack. Without that, and without a branch for lines along the border of a pixel, a star of 48 pixels takes 0.37 µs instead of 0.41, a circle 0.80 instead of 0.88, and a text of 32 pixels 22.5 instead of 23.6. Long polylines take the same time as before.
- **The view** goes to the flattener and to the stroker. For a long dashed line of which a part is visible, the tiles take 164 µs instead of 708. A stroke in a view gives the same pixels as the whole one: 300 random strokes, with dashes, curves and widths beyond the view, in all 1.5 million pixels.
- **The pattern of the samples** is a permutation of 16 rows and columns that a search found. For a straight edge at any angle, its mean error is 0.025 and the worst one 0.12. For random polygons that cross themselves, 8 of 20,480 pixels are more than 0.002 away from the exact picture, and the worst one 0.17.
- **Limits:** a tile with more than 255 edges becomes 256 bytes of coverage, in the place of 32 edges, by the CPU in one pass over its edges. So there is no atlas for it. A shape with more than 4 million edges in the view is not drawn.
- **Time** of one thread on this Mac, with the lines of the curves, without allocations: 0.36 µs for a star of 48 lines and 48 pixels, 2.5 µs with 192 pixels, 10.4 µs with 768 pixels; 0.8 µs for a circle of 100 pixels; 22 µs for 75 glyphs of 32 pixels; about 145 µs for a chart of 10,000 lines.
- **Without the profile of the JIT**, as with NativeAOT, calls stay in the hot loops that a profile removes. The small methods of `TileBuilder` are now always inlined, which helps in both cases, and `Star768` takes 12.5 µs instead of 13.6 there. The flattener still takes 1.8 times as long for text (17.7 and 9.9 µs), and dashes take 1.6 times as long (255 and 158 µs), mostly in the stroker. Measure with `DOTNET_TieredPGO=0` too, and with the case `Mix`, which has all kinds of paths.

### The shader, and the ways to get coverage

The GPU gives the exact coverage of paths without overlaps within 1/255 in a float target, and the same as the C# version of the shader for paths that cross themselves. The layer for validation, with the check of barriers, says nothing. All of this ran on KosmicKrisp on this Mac.

Stars of 48 lines that fill 3072 × 2048 pixels, median of 140 frames, in milliseconds until the GPU is done (`dotnet run -c Release -- coverage` in the benchmarks). "New" builds all tiles for another scale and uploads them, with one thread. "Kept" draws what is already on the GPU.

| Size and number | Edges, new | Edges, kept | Bytes of the CPU, new | Bytes, kept | Skia, 4 samples |
|---|--:|--:|--:|--:|--:|
| 24 px, 10,880 | 7.4 | 3.5 | 203 | 0.85 | not measured yet |
| 48 px, 2,688 | 2.2 | 1.2 | 102 | 0.56 | 2.0 |
| 192 px, 160 | 0.92 | 0.58 | 46 | 0.76 | 0.4 to 1.1 |
| 768 px, 8 | 0.43 | 0.39 | 4.8 | 0.80 | 0.24 |

- **Edges in the shader win in frames that change.** The code that makes the bytes was written to be right, not fast, but the raster atlas of Skia, which is tuned, also takes 21.6 ms for the second row.
- **Finished coverage wins for small paths that stay**, by 2 to 4 times. The bytes that are kept show what an atlas can give. Above about 100 pixels, it gives nothing.
- The first version of the shader took the samples whenever two edges covered a pixel partly, also at its left. That was half of the time of the GPU.

### Formula shapes, clips and depth

One formula draws all shapes: a rounded rectangle, without a smaller one in it, under any affine matrix. The coverage of a pixel is the exact area of the half plane at the nearest edge, with a correction for its curvature.

| Shape | Largest error of a pixel |
|---|--:|
| Rectangles with horizontal and vertical sides, and their strokes | 0 |
| Turned rectangles | 0.03 |
| Circles with a radius of 30, 5, 2 and 1 pixels | 0.002, 0.01, 0.03, 0.08 |
| Lines with butt ends | 0.02 |
| Round ends of a line of 0.25 pixels | 0.14 |

- **Tiles instead of the formula:** dashes, bevel joins, strokes of ellipses and of corners that are not circles, two opposite corners that reach beside each other, shapes with a half size above 16,384 pixels or more than 32,768 pixels away, and matrices that are almost flat.
- **Clips.** A rectangle cuts the box of a pixel, which is exact. Every other clip is a formula too, and one shape names the clip around it. Where the edge of a shape meets the edge of such a clip in one pixel, 16 samples of both decide, so two equal edges count once.
- **Depth.** Whole pixels of opaque shapes are drawn first, from the last to the first one, and write depth; all others follow in their order. `Render` clears the depth, so a target has no depth of its own below a picture. A frame with more draws than the depth has values (65,534 with 16 bits, 8 million otherwise) is drawn without depth, in place of a pass that is split: it is right, only slower.

### Data that stays on the GPU

`TileCache` keeps the tiles of paths, and knows no object of the GPU. `EdgeStore` owns the buffer with their edges.

- **There is no contract for the recordings.** The plan wanted that who drops a recording tells the renderer. It is not needed, because a place in the buffer is written once, before anything reads it, with `GraphicsDevice.UpdateBuffer`: the device makes these updates before its next submission, whatever that is. So a recording can be submitted late, more than once, or never, and tests do all three.
- **A full buffer is replaced, not cleaned up.** New edges come after all others. When there is no place left, the edges that are still of use are copied to another buffer by the GPU, in a submission of the renderer. The old one is used again when `RecordingToken.IsReleased` says so for every recording that reads it. A frame that needs more than there is gets a larger buffer, in which everything keeps its place.
- **What goes first:** tiles that a single frame has drawn, but not the last one, then tiles that no frame has drawn for 120 frames. If more than 64 MB would stay, only the tiles of the last frame do. The smallest buffer has 2 MB.
- **The key** is the path, the rule or the stroke, the four numbers of the matrix for scale and rotation, and the place within a pixel in steps of 1/4096, so that rounding errors change nothing. A path that is the same object is the same path, equal points are not enough. Shapes that become tiles, such as a rectangle with dashes, have their numbers as the key.
- **The instances** stay in memory of the CPU, and each frame copies the ones that it draws, 16 bytes per tile.
- A path much larger than the view has tiles for the view and a quarter of its size on each side.
- **Limits:** every list of a frame fits into the largest buffer that a shader can read. What comes after is not drawn.

### Threads

`TileBatch` makes the tiles of many shapes and knows no Vulkan, so plan 9 can use it. The renderer first walks over all commands and collects the shapes that have no tiles. Then up to 8 threads make them: the one that calls `Render`, and helpers from the thread pool, one for each 50 µs of work. At the end, the new instances are put between the others, in the order of the painter. If all shapes have tiles, none of this happens.

- The result does not depend on the threads, not even the places in the buffer, and a test compares it with one tiler after the other.
- It allocates nothing in any thread. A busy thread pool makes a frame slower, but cannot stop it, because the calling thread takes every piece of work that nobody else has taken.
- **At the end, the calling thread looks for the last helper for 50 µs, and then sleeps until its signal.** Until December 30, 2026, it called `Thread.Yield` instead. On a busy computer, macOS then gave its processor away for 10 ms, though the helpers were done after some microseconds: every fourth small frame was late (`pace` of the benchmarks). Spinning comes first because a busy system also takes up to 10 ms and more to wake up a thread. The helpers themselves were hardly ever stopped, so 50 µs of work for each is still right: a larger value made frames of a millisecond slower and gave no fewer late ones. Windows keeps `Thread.Yield` after the 50 µs: a wait there can call other code of the program in the middle of a frame, when the thread is in a single-threaded apartment. Nobody has measured it there.
- One path is made by one thread, so a single huge path gains nothing.

Time of the CPU for a frame where all changed, without the upload, in milliseconds:

| Threads | 1 | 2 | 4 | 6 | 8 | 10 | 12 | Nothing changed |
|---|--:|--:|--:|--:|--:|--:|--:|--:|
| Dashboard | 0.68 | 0.33 | 0.26 | 0.23 | 0.21 | 0.22 | 0.22 | |
| List | 0.13 | 0.10 | 0.11 | 0.11 | 0.10 | 0.11 | 0.10 | 0.04 |
| Icons | 2.27 | 1.43 | 1.00 | 0.92 | 0.89 | 0.86 | 0.92 | 0.22 |
| Map | 4.11 | 2.43 | 1.59 | 1.34 | 1.22 | 1.13 | 1.14 | 0.42 |
| Moving shapes | 0.89 | 0.75 | 0.67 | 0.67 | 0.68 | 0.69 | 0.70 | 0.46 |

The scenes with text are not in this table. Until December 26, 2026, this benchmark drew them without an atlas, so it made the tiles of each small glyph. With the rule of the renderer (`TileCache.NeedsNewAtlas`), a frame of `Page` where all changed takes about a third of the time on one thread, and one where nothing changed almost none. So older results of `Editor` and `Page` cannot be compared with new ones.

Of the 1.22 ms of `Map`, the walk takes 0.25, the threads 0.58, and to put their results together 0.27. The plan wanted to keep flattened lines for other scales. With the threads this is not worth its memory and its proof, so it is not done.

### The atlas

`TileCache` decides which tiles have a slot, and `AtlasStore` owns the texture: 1 byte per pixel, 4096 pixels wide, 1 to 16 MB.

- **It keeps tiles, not small paths.** The plan wanted finished coverage for paths below about 100 pixels. What costs time is not the size of a path but the edges of a tile, so each tile decides for itself: the ones that may overlap, or that have at least 2 edges. A large path has cheap tiles and expensive ones.
- **A compute shader fills it** in a submission of the renderer, from the edges, with the same code as the shader for the pixels. A path gets its slots in the second frame that draws it, so what changes in every frame never does this work.
- **Where a clip cuts pixels**, the tiles of the shape use their edges, which are always there.
- **A full atlas starts again** with another texture, if a larger one is possible, or if a quarter of its slots belongs to tiles that nobody draws any more, but not more than once in 60 frames. What has no slot uses its edges.
- **The coverage has 8 bits**, so a pixel of a kept tile differs by up to half a step from the first frame.

Time of the GPU for one frame in milliseconds, the fastest tenth of 800:

| | Dashboard | List | Icons | Map | Moving shapes |
|---|--:|--:|--:|--:|--:|
| Without the atlas | 0.460 | 0.246 | 0.554 | 0.877 | 0.490 |
| Only tiles that may overlap | 0.305 | | 0.295 | 0.691 | 0.423 |
| Also tiles with 5 edges or more | 0.302 | | 0.279 | 0.681 | 0.426 |
| With 3 edges or more | 0.299 | | 0.269 | 0.621 | 0.414 |
| **With 2 edges or more** | 0.295 | 0.231 | 0.266 | 0.594 | 0.410 |
| All | 0.293 | 0.233 | 0.265 | 0.586 | 0.413 |

The missing numbers were disturbed by other work. The depth is worth more than the atlas: without it, `Dashboard` takes 0.523 and `List` 0.654.

### Tiles of 8 × 8 pixels: slower where it counts

Another rasterizer, [ochre](https://github.com/micahrj/ochre), has tiles of 8 × 8 pixels. Measured on 2026-12-28 on an Apple M4 Pro, with all shaders and stores changed to this size. The time of a frame on the GPU in ms, as the median of three runs in turns that differ by less than 5 %, from 16 × 16 to 8 × 8:

| Scene | Tiles | Nothing changed | | All changed | |
|---|--:|--:|--:|--:|--:|
| Icons | 17,216 → 44,484 | 0.207 → 0.271 | +31 % | 0.641 → 0.502 | −22 % |
| Map | 52,225 → 128,858 | 0.525 → 0.705 | +34 % | 0.916 → 0.944 | +3 % |
| Dashboard | 6,086 → 13,541 | 0.228 → 0.240 | +5 % | 0.426 → 0.370 | −13 % |
| Moving shapes | 6,571 → 17,969 | 0.343 → 0.342 | 0 % | 0.444 → 0.418 | −6 % |
| Web article | 3,248 → 8,398 | 0.151 → 0.149 | −1 % | 0.206 → 0.203 | −1 % |
| Mean of 11 scenes | | | +4.7 % | | −3.2 % |

- **When nothing changes**, the coverage comes from the atlas and no edge is read. Two to three times as many tiles are only more quads. `Cut pictures` is the one scene that gains (−17 %).
- **When all changes**, the shader reads about a third of the edges for each pixel. Small shapes gain, but the CPU makes more tiles: in the benchmark `coverage`, 63 % more time for stars of 48 pixels, and 8 % for stars of 24.
- **The renderer without a GPU** makes its tables for text by drawing 256 values into one cell, which fits 16 × 16.
- **Not measured:** the time of the CPU for whole scenes, and other GPUs. Some tests still failed with 8 × 8, among them a clip that a second frame has to finish.

So the tiles stay at 16 × 16.

### Blending

| Target | Linear light (the default) | Numbers of sRGB |
|---|---|---|
| Formats with sRGB | direct | through a working target |
| `R8_G8_B8_A8_UNorm`, `B8_G8_R8_A8_UNorm`, `R10_G10_B10_A2_UNorm`, `R16_G16_B16_A16_UNorm`, `R5_G6_B5_UNorm` | through a working target | direct |
| Formats with floats | direct | through a working target |

- **The working target** has 16-bit floats and a depth of its own. It is cleared, drawn and converted in each recording, so all recordings share it, also late ones. `RenderOptions.IsPrecise` takes this way for every target with 8 bits.
- **It costs** 0.15 to 0.3 ms of the GPU for 3072 × 2048 pixels, and 12 bytes per pixel.
- **What is below the picture** is mixed with the finished picture, by the GPU, in the numbers that the target has. In a target without sRGB, only that is not linear.
- **32 black layers** with an opacity of 1/255 over white: 255 in a target with 8 bits, 240 in one with 16-bit floats, and 241 with 32 bits, which is exact. The half floats of this GPU round down.
- A color outside of sRGB stays in a target with floats. For all others it is clipped before it is multiplied by the share of the pixel.
- There is one pass, and the one that converts. A list of passes comes with plan 8, when there is something to put into it.

### The scenes

They are code in `src/XenoAtom.Drawing.Benchmarks/Scenes/`, 3072 × 2048 pixels each, and draw the same with our recorder and with Skia: `Dashboard` (twelve cards with charts), `List` (2,000 rows that scroll behind a rounded clip, each a picture), `Icons` (5,000 icons in three sizes, from 120 paths), `Map` (6,000 houses, 300 areas with 200 points each, and 900 streets, of which a quarter is visible) and `Moving shapes` (10,000 shapes that turn and move, a fifth of them paths). `dotnet run -c Release -- scenes` compares, `scenes --gpu` measures the shaders, `scenes --cpu` the tiles and the threads, and `scenes --tiles` counts.

| | Tiles | that may overlap | Edges per tile |
|---|--:|--:|--:|
| Dashboard | 6,083 | 44 % | 6.8 |
| List | 787 | 72 % | 8.8 |
| Icons | 17,216 | 74 % | 7.9 |
| Map | 52,210 | 38 % | 3.2 |
| Moving shapes | 6,571 | 77 % | 4.8 |

### The comparison with Skia

Milliseconds per frame on an Apple M4 Pro: the CPU until the frame is submitted, with the upload / until both processors are done, as the median of 8 blocks of 20 frames, and the range of the blocks. For the first frames, all paths are new objects, in 5 blocks of 6 frames.

| Scene | Renderer | First | Unchanged | Scroll | All changed |
|---|---|--:|--:|--:|--:|
| Dashboard | **XenoAtom** | 0.34 / **0.59** (0.57-0.61) | 0.06 / **0.33** (0.33-0.48) | 0.06 / **0.34** (0.33-0.35) | 0.28 / **0.57** (0.56-0.58) |
| Dashboard | XenoAtom, no depth target | 0.33 / 0.82 (0.81-0.84) | 0.06 / 0.57 (0.56-0.70) | 0.05 / 0.56 (0.56-0.57) | 0.25 / 0.79 (0.77-0.80) |
| Dashboard | Skia Ganesh, 4 samples | 7.97 / 8.16 (8.11-8.22) | 0.71 / 0.73 (0.72-0.76) | 0.71 / 0.73 (0.73-0.76) | 8.27 / 8.32 (8.20-8.51) |
| Dashboard | Skia Graphite, 4 samples | 0.30 / 0.36 (0.35-0.37) | 0.31 / 0.33 (0.31-0.35) | 0.31 / 0.33 (0.32-0.34) | 0.31 / 0.33 (0.32-0.34) |
| Dashboard | Skia Graphite, 256 levels | 8.16 / 8.36 (8.34-8.51) | 8.24 / 8.29 (8.21-8.93) | 8.27 / 8.32 (8.28-8.37) | 8.46 / 8.55 (8.35-8.61) |
| List | **XenoAtom** | 0.09 / **0.33** (0.33-0.34) | 0.07 / **0.27** (0.27-0.28) | 0.07 / **0.27** (0.27-0.27) | 0.14 / **0.35** (0.35-0.36) |
| List | XenoAtom, no depth target | 0.09 / 0.77 (0.75-0.79) | 0.07 / 0.70 (0.70-0.71) | 0.07 / 0.70 (0.70-0.71) | 0.14 / 0.81 (0.80-0.83) |
| List | Skia Ganesh, 4 samples | 0.29 / 0.34 (0.34-0.35) | 0.32 / 0.34 (0.30-0.37) | 0.36 / 0.38 (0.34-0.39) | 0.38 / 0.40 (0.37-0.46) |
| List | Skia Graphite, 4 samples | 0.29 / 0.35 (0.34-0.35) | 0.32 / 0.34 (0.30-0.36) | 0.36 / 0.38 (0.35-0.41) | 0.32 / 0.34 (0.32-0.39) |
| List | Skia Graphite, 256 levels | 0.36 / 0.41 (0.40-0.43) | 0.37 / 0.39 (0.36-0.40) | 0.39 / 0.41 (0.39-0.43) | 0.85 / 0.87 (0.83-0.89) |
| Icons | **XenoAtom** | 0.33 / **1.01** (0.86-1.10) | 0.23 / **0.47** (0.31-0.50) | 0.23 / **0.47** (0.42-0.50) | 0.97 / **1.01** (0.94-3.93) |
| Icons | XenoAtom, no depth target | 0.34 / 0.92 (0.85-1.02) | 0.24 / 0.48 (0.43-0.51) | 0.24 / 0.47 (0.45-0.49) | 1.00 / 1.11 (0.97-7.63) |
| Icons | Skia Ganesh, 4 samples | 1.59 / 1.68 (1.65-1.91) | 1.49 / 1.51 (1.50-1.53) | 1.49 / 1.52 (1.47-1.61) | 1.55 / 1.59 (1.56-2.46) |
| Icons | Skia Graphite, 4 samples | 2.07 / 2.16 (2.04-2.26) | 1.98 / 2.01 (1.98-2.02) | 1.96 / 1.99 (1.98-2.11) | 2.30 / 2.33 (2.07-3.27) |
| Icons | Skia Graphite, 256 levels | 2.47 / 2.57 (2.54-2.61) | 2.33 / 2.36 (2.34-2.41) | 2.46 / 2.50 (2.46-2.74) | 13.71 / 13.78 (12.74-30.24) |
| Map | **XenoAtom** | 1.94 / **2.21** (1.81-2.46) | 0.31 / **0.76** (0.65-1.07) | 0.36 / **0.78** (0.68-0.82) | 1.37 / **1.43** (1.37-1.97) |
| Map | XenoAtom, no depth target | 1.78 / 2.05 (1.71-2.26) | 0.33 / 0.96 (0.95-0.99) | 0.34 / 0.96 (0.96-1.00) | 1.30 / 1.40 (1.38-1.46) |
| Map | Skia Ganesh, 4 samples | 45.53 / 47.64 (46.61-48.59) | 7.34 / 7.45 (7.05-7.96) | 7.24 / 7.33 (7.23-7.67) | 43.40 / 43.88 (42.57-44.28) |
| Map | Skia Graphite, 4 samples | 1.42 / 1.74 (1.55-2.64) | 1.21 / 1.23 (1.22-1.28) | 1.27 / 1.30 (1.28-1.35) | 1.30 / 1.36 (1.30-1.52) |
| Map | Skia Graphite, 256 levels | 37.06 / 38.16 (37.17-39.53) | 14.59 / 14.79 (14.56-15.60) | 37.44 / 37.82 (37.60-37.94) | 45.23 / 45.60 (44.65-45.99) |
| Moving shapes | **XenoAtom** | 0.96 / **1.10** (1.07-1.16) | 0.54 / **0.62** (0.61-0.63) | 0.71 / **0.75** (0.73-0.80) | 1.05 / **1.11** (1.05-1.16) |
| Moving shapes | XenoAtom, no depth target | 0.95 / 1.10 (1.04-1.23) | 0.53 / 0.59 (0.59-0.60) | 0.71 / 0.75 (0.73-0.82) | 1.04 / 1.08 (1.01-1.16) |
| Moving shapes | Skia Ganesh, 4 samples | 4.48 / 4.65 (4.65-4.81) | 4.48 / 4.53 (4.48-4.57) | 4.87 / 4.92 (4.86-4.99) | 16.11 / 16.25 (15.63-16.50) |
| Moving shapes | Skia Graphite, 4 samples | 3.97 / 4.37 (4.23-4.61) | 3.98 / 4.10 (4.04-4.17) | 4.27 / 4.43 (4.36-4.58) | 5.25 / 5.41 (5.19-5.53) |
| Moving shapes | Skia Graphite, 256 levels | 7.75 / 8.18 (8.03-8.47) | 7.54 / 7.67 (7.58-7.70) | 7.91 / 8.04 (7.84-8.16) | 9.43 / 9.58 (9.32-10.23) |

- **When.** This is the second of two runs at `b765896`, after the merge of `main` at `6f7a2dc`. The other one, and the one before the merge, give nearly the same ratios to Skia: against 4 samples, a cell of the table differs by at most 0.11 between the runs. The first frame of `Map` is the least certain number: 1.70, 1.89 and 2.21 ms in the three runs.
- **How it is measured.** Within a block, no frame waits for the GPU, so the slower processor counts, as in a program that is busy. The renderers take turns. Before each block, 50 ms of frames that do not count raise the clock of the GPU: without them, our frames took up to twice as long after a block of Skia, which mostly needs the CPU, and the spread was large.
- **Skia has two rows that matter:** the fastest one has 4 samples, so 5 levels for an edge. The one with the same quality as ours has 256 levels.
- **With the same quality,** every number of ours is lower in all runs: 1.2 to 2.5 times for the list, and 2.4 to 53 times for the others.
- **Against the fastest Skia,** data that is reused is on the same level in `Dashboard` (1.00 to 1.09 times its time in the three runs), and 1.1 to 7 times faster in the others. Frames where all is new or changed are faster or within 1.28 times, except in `Dashboard`: 1.6 times for the first frame, and 1.7 where all changed.
- Our CPU needs 0.06 ms where nothing changed in `Dashboard`, and Skia 0.31.

**Where the time goes in `Dashboard`.** A frame where all changed takes 0.57 ms. The CPU is done after 0.28 and the GPU works on the frame for the whole 0.57. Parts of the work left out, one after the other, in a copy of the code:

| What is left out | Unchanged, atlas | Unchanged, edges instead of the atlas | All changed |
|---|--:|--:|--:|
| Nothing | 0.33 | 0.50 | 0.57 |
| The 16 samples where contours can overlap | 0.34 | 0.41 | 0.46 |
| All edges: a tile has a constant coverage | 0.31 | 0.31 | 0.36 |
| The tiles | 0.28 | 0.29 | 0.32 |
| The formula shapes | 0.28 | 0.45 | 0.52 |

- 0.32 ms are for everything that is not a tile: the target with its 6 million pixels, rectangles, formula shapes, and the upload. That alone is what Skia needs for the whole frame with 4 samples.
- **0.21 ms are for the edges,** and half of that for the samples. The scene has 6,083 tiles with 6.7 edges on average, and 44 % of them are marked for overlaps: the outlines of the lines in the charts. Each pixel of a tile looks at all its edges.
- 1.3 times Skia is 0.43 ms, so two thirds of the time for the edges would have to go.

Two ideas. The first one was tried in plan 6, and the second one is an estimate that is not planned.

1. **Bands:** the CPU sorts the edges of a tile into four bands of four rows, and a pixel reads only its own band, for the area and for the samples. The hope was half of the 0.21 ms. The better of two versions made the frame 7 to 8 % faster, but an unchanged `Map` 6 % slower, and text not faster. So they are [not kept](2026-12-25-drawing-06-text.md#results-the-bands-of-edges).
2. **The compute shader for new tiles too,** which visits each edge once for each row that it crosses, and not once for each pixel. Perhaps 0.42 to 0.46. It needs a counter for each of the 16 samples, or another rule for overlaps, so it is much more work.

### What is built in another way than planned

- **There is no list of passes.** One pass and the conversion did not need it. Plan 8 adds it with the layers, and the working target is the place to start from.
- **Flattened lines are not kept** for other scales, because the threads make new tiles fast enough (see "Threads").
- **The atlas** holds single tiles, not whole small paths. The bytes of a tile with more than 255 edges are in the buffer of the edges.
- **Pipelines** are created at the first frame that has their format, because the renderer does not know the framebuffers before.
- **More draws than the depth has values** are drawn without depth. The pass is not split.

### The review

A second model reviewed the code in a worktree of its own. It wrote a failing test for each fault that it found, and I checked each change before I took it. None of the faults was in the design:

- **Tiles:** a triangle with a horizontal side lost pixels at the right border of a tile. 65,536 equal rectangles gave a winding number that did not fit into its 16 bits. 64 strips of 1/64 pixel each, one on the other, filled a pixel that they only touch. A path could have a few more edges than the limit. With threads, it depended on their timing which shapes a frame with too many edges left out.
- **Clips:** two clips that hide the two halves of the same pixels left up to a half of them visible. A flat clip showed its bounds.
- **Formula shapes:** a corner that reaches beyond the middle of the shape was cut there. A radius became a `float` before its scale, so a circle of $10^{50}$ units was wrong.
- **Limits:** pictures that draw each other twice, 64 levels deep, never ended if nobody saw their shapes. A matrix of the frame with `NaN` could fill the view.
- **Colors:** a color outside of the range of the target was clipped before the clip shape with a direct target, and after it with a working target.
- **Memory:** the search for a working target allocated 88 bytes in each frame.

What I changed in its solutions:

- **Large corners.** Its shader searched all four corners for each pixel of such a shape. Now the CPU gives each shape the point where its corners meet, and the shader compares with that instead of the middle. Two opposite corners that reach beside each other have no such point: such a shape is a path, and such a clip takes two formulas.
- **The limit of edges** was checked for each run, which made paths of many small lines up to 7 % slower. It is now checked once at the end of the path.
- **Pipelines** are only kept when their creation succeeded. The review had named this as open.

The orchestrator read the code too, which gave three more changes:

- **Clips in each other.** The shader looks at all of them for each pixel: 0.2 ms for each clip over 3072 × 2048 pixels, so 13 ms for 64 of them, and 405 ms for 2,048. More than 64 hide what is in them. A clip that hides nothing is left out, and so are the ones around a clip that lies between their corners.
- **Working targets** are freed when 120 calls of `Render` in a row did not use them.
- **`Render` after `Dispose`** throws an `ObjectDisposedException`.

**Speed.** With all these fixes, the scenes take the same time as before within 0.02 ms, in three runs of the old and the new version in turns. `Moving shapes` takes 0.53 ms instead of 0.57 when nothing changes, because the radii of a shape are computed with vectors.

## The gate

The architecture stands when frames that reuse data are at least as fast as Skia, a frame where all changed is not slower than 1.3 times Skia, the edges in the shader beat the bytes of the CPU in frames that change, and the pictures match the reference. If not, write down where the time goes, and stop: the orchestrator decides.

| Condition | Result |
|---|---|
| Frames that reuse data are at least as fast as Skia | Yes: with the same quality 1.3 to 53 times faster. Against 4 samples level in `Dashboard` (1.00 to 1.09), and faster in the others |
| A frame where all changed is not slower than 1.3 times Skia | Yes with the same quality (faster in each scene). Against 4 samples: `Dashboard` 1.7, `Map` 1.05, `List` 1.0, others 0.2 to 0.7 |
| Edges in the shader beat the bytes of the CPU in frames that change | Yes, by 10 times and more. The atlas that Skia fills with the CPU is tuned, and is still 3 to 10 times slower |
| The pictures match the reference | Yes, within the errors given above |

## Not in this plan

Gradients, images, text, layers, clips by a path, blend modes, partial redraws.
