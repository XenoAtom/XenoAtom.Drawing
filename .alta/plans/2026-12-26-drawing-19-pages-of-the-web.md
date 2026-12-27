---
title: "Drawing 19: whole pages of the web"
status: in-progress
created: 2026-12-26
summary: The proof that the library can carry a web engine - benchmarks with real pages, limits against hostile ones, pictures that can be read and sent to another process, and a guide.
---

# Drawing 19: whole pages of the web

Read [the overview](2026-12-25-drawing-00-overview.md) first, with its [rules for the plans of the web](2026-12-25-drawing-00-overview.md#rules-for-the-plans-of-the-web). **Step 1 comes first and early**, because its scenes judge all other plans. The rest comes at the end.

## 1. Pages as scenes

Our 17 scenes look like user interfaces, maps and pictures. A page of the web is longer, has more text in more fonts, clips in clips, many images of all sizes, and parts that scroll and move.

- [x] **Six scenes, made by hand** after typical pages, without content of others: an article, a shop with many images, a dashboard with tables, a social feed with a blurred bar over it, a page with animations, and a canvas with a game. They are `Web article` to `Web game` in the benchmarks. A test finds each allocation in their frames, with both renderers.
- [ ] Each one is measured for the first frame, a still frame, a frame that scrolls by whole pixels and by parts of a pixel, and a frame that moves, with a GPU and without, next to Skia. The time, the instructions, the memory and the allocated bytes.
- [ ] **Scrolling in two ways:** all visible pictures drawn again, and pixels that an engine keeps in tiles (first with `ToBitmap` or a texture, later with the surfaces of plan 17). This says when an engine needs such tiles at all, for the guide.
- [x] **One rare thing among 10,000 common shapes:** a clip by a path, a tiled image, a cubic filter. The common ones do not get slower. The scenes are `Mixed shapes`, without a rare thing, and three more with some: `Mixed, repeated ground`, `Mixed, clip by a path` and `Mixed, often a rare thing`.
- [ ] What is slow in them becomes work of the plan that it belongs to. Known today: small text without a GPU is drawn again for each cell of 16 × 16 pixels that it touches, and takes 4.5 ms for a page on one thread, and 2.2 ms with SkiaSharp.

A tool takes the painted boxes, texts and images of a page in a browser and writes them as calls of our API. Compared with a picture of the browser, it finds what we draw differently on pages that nobody chose. It runs only on test pages of our own.

- [ ] This tool, if a trial of a day shows that it works. It is not part of a package.

## 2. Pages that want to harm

A program that shows a page of a stranger cannot check the picture first. The numbers of commands, layers and clips are limited, but they do not bound the time. So a picture can be drawn with a limit for its work:

```csharp
public void Draw(Picture picture, in Matrix3x2F64 transform, long maxWork) // PictureRecorder
RenderLimitKinds.Work                                                      // in OmittedBy
```

- **The limit belongs to a picture, not to the frame.** With a limit for the frame, a page that uses it up would take the toolbar after it with it. Who does not trust the whole frame draws it as one such picture.
- **One number.** The unit is a pixel that is filled once with one color, and everything has a price in it: `WorkPrices.cs`. Covered pixels alone do not say enough, because one pixel of a large convolution is a thousand reads, and a tiny shape can have a million edges. Commands have a price too, so there is no second limit for them. The memory of a frame is bounded with it.
- **Cut before a renderer sees it.** `WorkLimiter` makes a shorter picture for both renderers, for the whole target. So the same commands are missing with a GPU, without one, for each `Area` and on any number of threads, and the loops of the renderers have nothing to count.
- **The first command that does not fit and all after it are left out,** at each depth. A layer pays for its pixels and its filter first, then it is cut inside. A picture that is used as a source of pixels is complete or missing. So is a layer with a mode that changes what is around it, because a part of a mask would erase something else, and a space, whose planes hide each other.
- **The cut never depends on what is known.** A finished picture keeps its price as three sums (what stays the same, what grows with a length, what grows with an area), and a long page keeps them for each 64 commands. They only say that everything surely fits. If they do not, the commands decide one by one, in the same order in each frame. Only 64 commands that nobody sees are paid together, because their price is exact.
- **Prices are for the worst case,** with nothing kept from the last frame, so a picture has the same price in each frame. `WorkPricesTests` goes through all commands, paints, filter steps and options, and fails for one without a price. So each new kind of the plans 12 to 18 needs one.
- **Prices know how both renderers work.** One without a GPU works on cells of 16 × 16 pixels, so a width and a height have a price beside the area. It also draws again what is below a backdrop, so a backdrop pays for that.
- **Room for what comes after.** A picture with a limit leaves an eighth of what is left of each budget of a frame (`PictureReserve`), so that it cannot take the last layer or the last gradient. The memory of images has no such rule.

**The slowest pictures.** 72 pictures at 1920 × 1080 on the M4 Pro, each with a limit of 4,000 units for each pixel of the window:

| | Goal | The slowest ones | In the middle |
| :--- | ---: | :--- | ---: |
| With a GPU | 750 ms | 605 ms (tiny gain maps), 602 (small spaces), 595 (tiny picture images) | 144 ms |
| Without, 14 threads | 2,550 ms | 2,632 ms (pile of planes), 1,918 (tiny blurs), 1,769 (planes) | 276 ms |
| Without, one thread | 4,050 ms | 3,513 ms (thin columns in 32 clips), 3,213 (spaces), 2,756 (planes) | 531 ms |

Only the pile of planes with 14 threads is over its goal, because its frame is divided 64 times: see the box about planes below.

**What the limit costs,** in instructions of `FrameBuilder.Build`:

- Nothing without such a picture: the five scenes have at most 0.1 % more in both renderers.
- At most 0.3 % for a finished picture that fits as a whole and has no backdrop or plane.
- 20 to 76 % for a picture of one screen whose price is near the limit or above it, because its commands then decide one by one. The map takes 116 % if half of it is cut.
- 2 to 10 % for a page of 100 screens that scrolls, and 2 to 16 % with a glass bar over it. For a page of one screen with a glass bar it is 19 to 39 %, because all of its commands are looked at in each frame.
- 19 % (Moving shapes) and 27 % (Board) for a picture that is recorded again in each frame. For a page of 100 screens it is up to 67 %. An engine keeps such a page as a `Picture`. In milliseconds:

| Page of 100 screens | Recording | Its prices | `Build` |
| :--- | ---: | ---: | ---: |
| Page, 53,000 commands | 0.85 | 0.25 | 1.43 |
| Editor, 61,700 | 0.99 | 0.30 | 1.51 |
| List, 68,300 | 1.31 | 0.33 | 4.15 |
| Dashboard, 71,300 | 1.36 | 0.33 | 5.46 |

- [x] The limit in both renderers, reported in `RenderResult`, with a price for each kind of work.
- [ ] A `CancellationToken` for the renderer without a GPU, in a new overload. It is asked while a frame is prepared, and for each row of cells. What code of the caller does, such as a glyph source of its own, is not covered.
- [ ] Planes without a GPU, and a frame that is divided for nothing. Each part of a divided frame draws the whole page of each plane again: 8 planes over the whole window take 62 ms, and 12 take 2.2 s. A part that needs a surface as large as the one before it must not be divided again. For backdrops, `CellFrame.HelpsToDivide` decides this before anything is drawn. But a frame that is divided because of its shapes still draws a pile of backdrops again in each part: a page with more than a million shapes and a pile in one place.
- [ ] The things in a row of cells without a GPU (`CellLimits.RowItems`). Each frame has one number for all of them, and a picture with a limit leaves nothing of it. On a very large target, a page can use it up and take the toolbar with it.
- [ ] The budgets of the caches as options of a renderer. A phone needs less, a browser on two large screens more.
- [ ] A lost device: all tabs lose it together. The docs and a test show how to go on with a new one.
- [x] Pictures made to be expensive: 10,000 layers over the full screen, pictures that double 60 times, a stroke with a million dashes, and 69 more (`ExpensivePictures.cs`). A test draws each of them with a small limit in both renderers. `expensive` in the benchmarks measures them with the limit of the docs, and ends after ten minutes at most.

## 3. Pictures that can be read

```csharp
public ref struct PictureReader // from Picture.Read()
{
    public bool MoveNext();
    public PictureItemKind Kind { get; }
    public bool CanSkip { get; }
    // the shape, paint, matrix, clips and options of what is there
}
```

- **What is drawn comes back, not what was called.** A path that is a rectangle comes back as a rectangle.
- **New kinds can appear.** A reader says whether an unknown thing can be skipped, such as a mark, or not, such as a layer or a clip, which would change all that is in it.

- [x] The [reader](../../doc/reading.md). Each item maps to one recorder call. The [sample](../../samples/ReadPicture/PictureReplay.cs) uses only public API. A replay with the same draws, layers and clips gives identical pixels on each renderer. When the recorder can leave something out, an edge can be cut once instead of twice. The limits of `FeaturePairTests` apply then. The next replay must be exact.
  - The tests read every Gallery page, every benchmark scene including Board, 100 random pictures, all feature pairs and 969 triples. Each pair checks the CPU on every seed and Vulkan on one. Every eighth triple also checks pixels. On the M4 Pro, `FeaturePairTests` went from 35.62 to 35.32 s with SIMD and from 108.41 to 127.09 s without it (+17.2%). `PictureReplayTests` took 13.53 and 26.04 s respectively.
  - When the layers have the same bounds, reach and command structure, comparing the original and the replay gives the same damage as comparing each with itself. This always holds between the first and second replay.
  - A filter whose reach exceeds the comparison window compares live images and recorded commands, including nested layers and planes, within the visit budget. With an unchanged unbounded tile, damage went from the entire frame to none. A changed input, a change below its backdrop or a comparison that hits a limit redraws the layer.
  - Planes use the same command comparison and check live images in that walk. The target decides their page scale. A write beside a crop at scale 1/64 and a clip enlarged a billion times both change pixels. Each redraws the projected plane. At scales 0.5, 1 and 2, another card with the same drawing recorded again stays clean.
  - Clips, layers, sharp edges and planes have explicit ends. Nested pictures and image slots stay references. Shared filter steps give one change per region and one per set of parameters.
  - Only a blurred inner shadow needs more data to replay, three doubles for the offset and spread. A command has the same size as before.
  - Instructions of `FrameBenchmarks.Build` against `9afd479a` on an Apple M4 Pro, for Dashboard, Moving shapes, Map, Board and Icons. Without PGO the changes were +0.0108%, +0.0068%, +0.0007%, -0.0053% and -0.0094%. With PGO they were -0.2102%, -0.0199%, +0.0128%, -0.0372% and -0.3097%. Moving shapes with PGO first gave +0.2363%. Five alternating pairs gave medians of 34,308,556 and 34,301,743 instructions.
  - `PictureReaderTests.DeepScopes`, Apple M4 Pro, Release, .NET 11. Means of 50 reads for 10,000 nested clips, nested layers and draws alternating between clips under 10,000 others were 0.440, 3.576 and 1.634 ms. Reading 10,000 sibling layers at depth 20 took 0.662 ms. A side clip with a draw at each of 10,000 levels took 0.468 ms. With empty side clips, keeping 16 runs reduced 92.138 ms to 5.643 ms (three reads). Each read allocated 0 B.
- [x] **Where a glyph comes from.** In the text package, `Font.TryGetFont` finds a font whose face, size and options give the same glyph source. `FontFace` gives the file bytes and face index. The size of the run stays on the run. A foreign source supplies outlines. Eight tests cover all ten test fonts, repeated axis tags, palette overrides, tracking, collections and unpacked WOFF and WOFF2.
- [x] [`RecordingScope Mark(int id)`](../../doc/reading.md#marks) for links, tags and tools. `Mark` and `EndMark` give the same identifier. Both can be skipped. Empty marks disappear, even inside discarded layers.
  - A separate table keeps the boundaries. A layer that folds records how its commands and clips move. `Finish` applies the moves in opening order, once per layer and boundary. Neither renderer nor redraw history sees the marks.
  - The allocation test records and reads 2,048 marks per frame for 100 frames with 0 B allocated after warmup. The replay sample keeps marks in their scopes, including inside planes and sharp edges.
- [ ] **`XenoAtom.Drawing.Processes`**: a writer and a loader for a picture between two processes of the same build. A resource that the other side has is only an id, and the same id gives the same object in the next frame. Otherwise all caches would miss. Everything is checked before it is used. A fuzzer changes the bytes: they are refused, or they draw within the limits.
  - `GlyphRotation.FromDirection` keeps the sine and cosine of a unit direction. The test compares the bits for a million random angles, a million directions and angles near the axes.

The package uses only public API, as the sample does. That proves that the reader is complete. Pictures as PDF are [postponed](../../doc/known-issues.md#what-can-be-added).

## 4. The guide

- [ ] `doc/web-engine.md`: what an engine does, what the library does, how a page becomes pictures, how to scroll and animate without recording again, threads and processes, limits. Its table names each feature of CSS, SVG and the canvas, and the call for it.
- [ ] The table of `doc/skia.md` is read again after all plans.

**Zero allocations:** each scene of step 1 in its still, scrolling and moving frames.
