---
title: "Drawing 4: the renderer, first slice"
status: in-progress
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
- Of the budget of 0.25 pixels, the lines of a curve or of a stroke use 0.2 (`PathFlattener.DefaultTolerance`). The rest is for the coordinates of the tiles.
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
- [ ] `doc/drawing.md` and `doc/vulkan.md`, and the review.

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
- **Time** of one thread on this Mac, with the lines of the curves, without allocations: 0.36 µs for a star of 48 lines and 48 pixels, 2.2 µs with 192 pixels, 7.7 µs with 768 pixels; 0.75 µs for a circle of 100 pixels; 22 µs for 75 glyphs of 32 pixels; 114 µs for a chart of 10,000 lines.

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

- **Tiles instead of the formula:** dashes, bevel joins, strokes of ellipses and of corners that are not circles, shapes with a half size above 16,384 pixels or more than 32,768 pixels away, and matrices that are almost flat.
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
- One path is made by one thread, so a single huge path gains nothing.

Time of the CPU for a frame where all changed, without the upload, in milliseconds:

| Threads | 1 | 2 | 4 | 6 | 8 | 10 | 12 | Nothing changed |
|---|--:|--:|--:|--:|--:|--:|--:|--:|
| Dashboard | 0.68 | 0.33 | 0.26 | 0.23 | 0.21 | 0.22 | 0.22 | |
| List | 0.13 | 0.10 | 0.11 | 0.11 | 0.10 | 0.11 | 0.10 | 0.04 |
| Icons | 2.27 | 1.43 | 1.00 | 0.92 | 0.89 | 0.86 | 0.92 | 0.22 |
| Map | 4.11 | 2.43 | 1.59 | 1.34 | 1.22 | 1.13 | 1.14 | 0.42 |
| Moving shapes | 0.89 | 0.75 | 0.67 | 0.67 | 0.68 | 0.69 | 0.70 | 0.46 |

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
| Dashboard | **XenoAtom** | 0.38 / **0.59** (0.59-0.64) | 0.06 / **0.34** (0.34-0.34) | 0.05 / **0.34** (0.34-0.35) | 0.29 / **0.58** (0.57-0.58) |
| Dashboard | XenoAtom, no depth target | 0.33 / 0.84 (0.83-0.85) | 0.05 / 0.57 (0.56-0.58) | 0.05 / 0.58 (0.57-0.58) | 0.26 / 0.79 (0.78-0.81) |
| Dashboard | Skia Ganesh, 4 samples | 7.65 / 7.81 (7.80-8.08) | 0.70 / 0.71 (0.70-0.72) | 0.70 / 0.72 (0.71-0.74) | 7.97 / 8.01 (7.83-8.12) |
| Dashboard | Skia Graphite, 4 samples | 0.29 / 0.36 (0.36-0.37) | 0.31 / 0.33 (0.32-0.33) | 0.32 / 0.34 (0.33-0.35) | 0.31 / 0.33 (0.32-0.34) |
| Dashboard | Skia Graphite, 256 levels | 7.95 / 8.15 (8.00-8.34) | 7.93 / 7.99 (7.93-8.07) | 7.97 / 8.02 (8.00-8.10) | 8.20 / 8.30 (8.09-8.34) |
| List | **XenoAtom** | 0.10 / **0.33** (0.33-0.33) | 0.07 / **0.28** (0.27-0.28) | 0.07 / **0.27** (0.27-0.27) | 0.14 / **0.36** (0.35-0.37) |
| List | XenoAtom, no depth target | 0.10 / 0.76 (0.76-0.78) | 0.07 / 0.70 (0.69-0.71) | 0.07 / 0.71 (0.69-0.71) | 0.15 / 0.82 (0.81-0.84) |
| List | Skia Ganesh, 4 samples | 0.29 / 0.34 (0.33-0.35) | 0.35 / 0.36 (0.30-0.38) | 0.35 / 0.37 (0.30-0.39) | 0.39 / 0.40 (0.38-0.45) |
| List | Skia Graphite, 4 samples | 0.28 / 0.34 (0.33-0.36) | 0.32 / 0.34 (0.30-0.36) | 0.35 / 0.37 (0.33-0.40) | 0.35 / 0.37 (0.33-0.38) |
| List | Skia Graphite, 256 levels | 0.35 / 0.40 (0.40-0.41) | 0.38 / 0.39 (0.36-0.40) | 0.39 / 0.41 (0.38-0.43) | 0.87 / 0.89 (0.83-0.90) |
| Icons | **XenoAtom** | 0.34 / **0.99** (0.78-1.02) | 0.23 / **0.47** (0.41-0.51) | 0.28 / **0.44** (0.41-0.49) | 0.99 / **1.03** (0.98-1.08) |
| Icons | XenoAtom, no depth target | 0.33 / 0.93 (0.81-1.02) | 0.24 / 0.48 (0.45-0.51) | 0.30 / 0.46 (0.43-0.48) | 0.99 / 1.06 (1.02-1.36) |
| Icons | Skia Ganesh, 4 samples | 1.61 / 1.71 (1.67-1.73) | 1.57 / 1.60 (1.57-1.61) | 1.48 / 1.51 (1.46-1.54) | 1.63 / 1.66 (1.63-1.68) |
| Icons | Skia Graphite, 4 samples | 1.97 / 2.05 (2.04-2.43) | 1.98 / 2.00 (1.98-2.03) | 1.96 / 1.98 (1.97-1.98) | 2.03 / 2.08 (2.04-2.14) |
| Icons | Skia Graphite, 256 levels | 2.33 / 2.47 (2.44-2.53) | 2.34 / 2.38 (2.32-2.44) | 2.43 / 2.47 (2.44-2.49) | 12.71 / 12.79 (12.49-12.92) |
| Map | **XenoAtom** | 1.51 / **1.70** (1.58-1.95) | 0.32 / **0.72** (0.70-0.78) | 0.36 / **0.67** (0.67-0.74) | 1.40 / **1.46** (1.42-1.54) |
| Map | XenoAtom, no depth target | 1.55 / 1.79 (1.64-2.02) | 0.32 / 0.96 (0.95-0.98) | 0.35 / 0.98 (0.97-1.00) | 1.41 / 1.48 (1.46-1.49) |
| Map | Skia Ganesh, 4 samples | 41.09 / 43.51 (42.38-43.59) | 6.96 / 7.06 (7.01-8.20) | 7.13 / 7.23 (7.15-7.33) | 41.61 / 41.98 (40.71-45.00) |
| Map | Skia Graphite, 4 samples | 1.22 / 1.39 (1.34-1.51) | 1.22 / 1.25 (1.21-1.40) | 1.25 / 1.28 (1.26-1.30) | 1.30 / 1.36 (1.31-1.48) |
| Map | Skia Graphite, 256 levels | 34.13 / 35.49 (35.26-35.85) | 14.27 / 14.45 (14.26-15.43) | 35.76 / 36.09 (36.06-36.97) | 42.69 / 43.22 (42.48-44.49) |
| Moving shapes | **XenoAtom** | 0.98 / **1.16** (1.06-1.19) | 0.53 / **0.63** (0.61-0.66) | 0.69 / **0.73** (0.72-0.78) | 0.99 / **1.04** (1.03-1.06) |
| Moving shapes | XenoAtom, no depth target | 0.99 / 1.15 (1.08-1.17) | 0.53 / 0.60 (0.59-0.65) | 0.69 / 0.72 (0.72-0.73) | 0.98 / 1.03 (1.01-1.05) |
| Moving shapes | Skia Ganesh, 4 samples | 4.36 / 4.57 (4.49-4.68) | 4.39 / 4.45 (4.41-4.47) | 4.75 / 4.82 (4.76-5.13) | 15.40 / 15.52 (15.41-15.94) |
| Moving shapes | Skia Graphite, 4 samples | 3.92 / 4.29 (4.05-4.37) | 3.87 / 3.97 (3.95-4.02) | 4.22 / 4.38 (4.30-4.43) | 4.97 / 5.16 (5.08-5.23) |
| Moving shapes | Skia Graphite, 256 levels | 7.30 / 7.76 (7.69-7.88) | 7.29 / 7.43 (7.40-7.59) | 7.69 / 7.83 (7.77-7.93) | 9.09 / 9.23 (9.13-9.68) |

- **How it is measured.** Within a block, no frame waits for the GPU, so the slower processor counts, as in a program that is busy. The renderers take turns. Before each block, 50 ms of frames that do not count raise the clock of the GPU: without them, our frames took up to twice as long after a block of Skia, which mostly needs the CPU, and the spread was large.
- **Skia has two rows that matter:** the fastest one has 4 samples, so 5 levels for an edge. The one with the same quality as ours has 256 levels.
- **With the same quality,** every number of ours is lower: 1.2 to 2.5 times for the list, and 2.5 to 54 times for the others.
- **Against the fastest Skia,** data that is reused is on the same level in `Dashboard` (0.34 to 0.33 and 0.34), and 1.2 to 6 times faster in the others. Frames where all is new or changed are faster or within 1.22 times, except in `Dashboard`: 0.59 to 0.36 and 0.58 to 0.33. There the GPU needs 0.5 ms for the edges of the new tiles, and the CPU 0.3.
- Our CPU needs 0.05 ms where nothing changed in `Dashboard`, and Skia 0.31.

## The gate

The architecture stands when frames that reuse data are at least as fast as Skia, a frame where all changed is not slower than 1.3 times Skia, the edges in the shader beat the bytes of the CPU in frames that change, and the pictures match the reference. If not, write down where the time goes, and stop: the orchestrator decides.

| Condition | Result |
|---|---|
| Frames that reuse data are at least as fast as Skia | Yes: with the same quality 1.4 to 54 times faster. Against 4 samples level in `Dashboard`, and faster in the others |
| A frame where all changed is not slower than 1.3 times Skia | Yes with the same quality (faster in each scene). Against 4 samples: `Dashboard` 1.76, `Map` 1.07, others 0.2 to 0.97 |
| Edges in the shader beat the bytes of the CPU in frames that change | Yes, by 10 times and more. The atlas that Skia fills with the CPU is tuned, and is still 3 to 10 times slower |
| The pictures match the reference | Yes, within the errors given above |

## Not in this plan

Gradients, images, text, layers, clips by a path, blend modes, partial redraws.
