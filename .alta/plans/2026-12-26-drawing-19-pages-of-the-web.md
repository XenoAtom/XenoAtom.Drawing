---
title: "Drawing 19: whole pages of the web"
status: done
created: 2026-12-26
summary: The proof that the library can carry a web engine - benchmarks with real pages, limits against hostile ones, pictures that can be read and sent to another process, and a guide.
---

# Drawing 19: whole pages of the web

Read [the overview](2026-12-25-drawing-00-overview.md) first, with its [rules for the plans of the web](2026-12-25-drawing-00-overview.md#rules-for-the-plans-of-the-web). **Step 1 comes first and early**, because its scenes judge all other plans. The rest comes at the end.

## 1. Pages as scenes

Our 17 scenes look like user interfaces, maps and pictures. A page of the web is longer, has more text in more fonts, clips in clips, many images of all sizes, and parts that scroll and move.

- [x] **Six scenes, made by hand** after typical pages, without content of others: an article, a shop with many images, a dashboard with tables, a social feed with a blurred bar over it, a page with animations, and a canvas with a game. They are `Web article` to `Web game` in the benchmarks. A test finds each allocation in their frames, with both renderers.
- [x] Each one is measured for the first frame, a still frame, a frame that scrolls by whole pixels and by parts of a pixel, and a frame that moves, with a GPU and without, next to Skia. The time and the instructions are [below](#the-pages-next-to-skia), and so are [the memory and the allocated bytes](#memory-and-allocated-bytes-of-the-pages).
- [x] **Scrolling in two ways:** all visible pictures drawn again, and rows of pixels that an engine keeps. [The result](#when-to-keep-pixels-of-a-page) says when an engine needs them at all, and is in the guide.
- [x] **One rare thing among 10,000 common shapes:** a clip by a path, a tiled image, a cubic filter. The common ones do not get slower. The scenes are `Mixed shapes`, without a rare thing, and three more with some: `Mixed, repeated ground`, `Mixed, clip by a path` and `Mixed, often a rare thing`.
- [x] What is slow in them became work of the plan that it belongs to. Each glyph is drawn once now, and not for each cell of 16 × 16 pixels: a page of small text without a GPU takes 3.8 ms on one thread instead of 4.5, and 2.0 ms with SkiaSharp. What is still slower than with Skia is [below](#the-pages-next-to-skia), with the plan that it belongs to.

- [x] **Browser trial.** A local tool read boxes, text runs, images, computed styles and paint order from headless Edge 159 on macOS. It replayed ten feature pages, an article and a dashboard at 640 × 360 with `BlendSpace.EncodedSrgb`. All pages, images and fonts were local. The tool stays outside the repository. Reconstructing CSS from layout would duplicate part of a web engine.
  - Nine blends agreed byte for byte. Away from edges the largest differences on the filter and shadow pages were 2 and 4 steps of 8 bits. A pixel counted as away from an edge if neither picture changed by more than 12 in any channel two pixels to either side or above or below it.
  - At 2.5 pixels along a 168-pixel gradient with a quarter hint, CSS gives 31 and Edge gave 13. A black-to-white repeat every quarter pixel gives 128 and Edge gave black. The Oklch mix of `#1a1` and `#23f` gave `#0097ba` with clipping in both programs. `Gradient.Gamut` fits it to sRGB and gives `#008996`. `GradientRenderingTests` checks the three cases without a browser.
  - Of 10,000 random pairs of sRGB colors, 179 left sRGB on an Oklab path sampled at 256 points. The bound on the cubic sent 251 to the fitting code, including all 179. In 16,385 samples of the Oklch strip, the largest error against `Color.Lerp` followed by `FitTo` was 0.158 of an 8-bit step with 69 pieces in linear light and 0.157 with 70 pieces in encoded sRGB.
  - Apple M4 Pro, Release .NET 11, tiered compilation off. Medians for a new two-stop gradient and its pieces in encoded sRGB, before, with the default and with `Gamut` set. A legacy sRGB mix took 132.6, 132.0 and 134.8 ns. Oklab inside sRGB took 2076, 2077 and 2075 ns. The Oklch strip took 37.89, 37.69 and 323.66 µs. A gradient that stays reuses its pieces.
  - Instructions of `FrameBenchmarks.Build` on the same Mac, `8fa00730` against `68c00505`, two rounds without PGO in opposite orders. Dashboard +0.0427% and +0.0478%, Moving shapes +0.0031% and +0.0058%, Map +0.0073% both times, Board −0.1597% and −0.1393%, Icons +0.0076% and +0.0063%.
  - With the test font Inter at 24 pixels, a stem covered 2.35 pixels in Edge, 2.11 with `-webkit-font-smoothing: antialiased` and 2.11 here.

### The pages next to Skia

3072 × 2048 pixels on an Apple M4 Pro with commit `c1ede483`, in ms for a frame, while nothing else ran. Ours mixes linear light. For a page that scrolls, 95 % of the frames stay below the time in brackets.

**With a GPU**, the time of the processor and of the GPU, from the [report of all scenes](https://github.com/XenoAtom/XenoAtom.Drawing/blob/340aabe4/doc/benchmarks/apple-m4-pro.md). The fastest Skia is the mode with the smallest sum, mostly Ganesh.

| Page | Renderer | First | Still | Scrolls by whole pixels | By parts of a pixel | Moves |
| :--- | :--- | ---: | ---: | ---: | ---: | ---: |
| `Web article` | XenoAtom | 0.28 + 0.34 | 0.04 + 0.25 | 0.04 + 0.22 (0.06 + 0.24) | 0.07 + 0.23 (0.09 + 0.25) | 0.04 + 0.32 |
| `Web article` | Fastest Skia | 0.16 + 0.25 | 0.10 + 0.24 | 0.11 + 0.23 (0.12 + 0.25) | 0.17 + 0.24 (0.26 + 0.26) | 0.12 + 0.26 |
| `Web shop` | XenoAtom | 0.70 + 0.93 | 0.10 + 0.68 | 0.17 + 0.58 (0.27 + 0.67) | 0.23 + 0.92 (0.29 + 1.09) | 0.13 + 0.70 |
| `Web shop` | Fastest Skia | 0.35 + 0.37 | 0.26 + 0.36 | 0.36 + 0.37 (0.42 + 0.39) | 0.63 + 0.39 (0.85 + 0.42) | 0.34 + 0.36 |
| `Web tables` | XenoAtom | 0.23 + 0.38 | 0.08 + 0.34 | 0.09 + 0.35 (0.15 + 0.38) | 0.16 + 0.40 (0.19 + 0.42) | 0.14 + 0.39 |
| `Web tables` | Fastest Skia | 0.85 + 0.42 | 0.66 + 0.42 | 0.71 + 0.42 (0.74 + 0.44) | 0.87 + 0.46 (0.92 + 0.48) | 0.67 + 0.41 |
| `Web feed` | XenoAtom | 0.34 + 0.74 | 0.12 + 0.64 | 0.12 + 0.64 (0.17 + 0.65) | 0.13 + 0.65 (0.17 + 0.68) | 0.14 + 0.66 |
| `Web feed` | Fastest Skia | 0.30 + 0.32 | 0.24 + 0.31 | 0.21 + 0.30 (0.24 + 0.33) | 0.25 + 0.30 (0.30 + 0.32) | 0.28 + 0.33 |
| `Web animations` | XenoAtom | 0.20 + 1.39 | 0.13 + 1.34 | 0.14 + 1.24 (0.22 + 1.35) | 0.23 + 1.74 (0.28 + 1.96) | 0.39 + 1.47 |
| `Web animations` | Fastest Skia | 0.29 + 0.66 | 0.25 + 0.66 | 0.27 + 0.68 (0.48 + 0.71) | 0.35 + 0.69 (0.75 + 0.72) | 1.98 + 0.63 |
| `Web game` | XenoAtom | 0.39 + 1.00 | 0.13 + 0.88 | 0.15 + 0.73 (0.20 + 0.89) | 0.21 + 0.79 (0.28 + 0.95) | 0.15 + 0.88 |
| `Web game` | Fastest Skia | 0.57 + 0.70 | 0.40 + 0.47 | 0.45 + 0.47 (0.67 + 0.50) | 0.47 + 0.66 (1.44 + 0.75) | 0.51 + 0.49 |

- **Still, scrolling and moving pages** take 0.27 to 1.97 ms. The processor needs less time than with Skia in all of them, and the GPU often more.
- **`Web tables` and `Web article` are faster than with Skia.** The other four have images, shadows, blurs or gradients that take our GPU up to 2.5 times as long. This belongs to the comparison on Windows in [plan 10](2026-12-25-drawing-10-ready.md), because a Mac translates our Vulkan to Metal.
- **The first frame** takes longer than with Skia, except for `Web tables`. Skia has all images on the GPU before it begins, and ours brings them there in this frame.

**Without a GPU**, medians of two rounds in turns, each renderer in a process of its own:

| Page | Renderer | First | Still | Scrolls by whole pixels | By parts of a pixel | Moves |
| :--- | :--- | ---: | ---: | ---: | ---: | ---: |
| `Web article` | XenoAtom, 1 thread | 2.47 | 2.36 | 2.03 (2.56) | 1.96 (6.69) | 3.03 |
| `Web article` | XenoAtom, 8 threads | 0.47 | 0.39 | 0.36 (0.40) | 0.38 (0.89) | 0.46 |
| `Web article` | SkiaSharp, 1 thread | 2.08 | 1.89 | 1.36 (1.90) | 1.34 (6.43) | 2.36 |
| `Web shop` | XenoAtom, 1 thread | 27.1 | 27.1 | 25.9 (26.9) | 32.5 (33.5) | 27.4 |
| `Web shop` | XenoAtom, 8 threads | 3.69 | 3.66 | 3.57 (3.81) | 3.97 (5.34) | 3.79 |
| `Web shop` | SkiaSharp, 1 thread | 29.8 | 29.5 | 28.3 (29.7) | 52.5 (53.0) | 29.4 |
| `Web tables` | XenoAtom, 1 thread | 9.05 | 8.61 | 9.18 (9.43) | 9.25 (9.52) | 8.81 |
| `Web tables` | XenoAtom, 8 threads | 1.59 | 1.49 | 1.56 (1.70) | 1.58 (1.70) | 1.51 |
| `Web tables` | SkiaSharp, 1 thread | 7.55 | 7.12 | 7.10 (7.27) | 7.38 (7.59) | 7.41 |
| `Web feed` | XenoAtom, 1 thread | 13.2 | 12.8 | 12.9 (13.5) | 13.1 (13.6) | 14.1 |
| `Web feed` | XenoAtom, 8 threads | 3.80 | 2.09 | 2.20 (2.40) | 2.23 (2.47) | 2.25 |
| `Web feed` | SkiaSharp, 1 thread | 28.4 | 27.9 | 28.0 (29.0) | 28.1 (29.1) | 28.5 |
| `Web animations` | XenoAtom, 1 thread | 53.7 | 52.7 | 50.7 (51.3) | 58.5 (59.0) | 47.9 |
| `Web animations` | XenoAtom, 8 threads | 7.76 | 7.53 | 6.50 (7.06) | 7.25 (7.64) | 8.09 |
| `Web animations` | SkiaSharp, 1 thread | 186.1 | 185.0 | 184.3 (185.0) | 204.8 (206.2) | 178.5 |
| `Web game` | XenoAtom, 1 thread | 24.2 | 22.9 | 22.3 (23.7) | 25.1 (26.0) | 23.2 |
| `Web game` | XenoAtom, 8 threads | 3.22 | 3.15 | 1.70 (3.40) | 2.60 (3.75) | 3.28 |
| `Web game` | SkiaSharp, 1 thread | 16.7 | 16.3 | 15.7 (16.5) | 18.1 (19.4) | 16.7 |

- **SkiaSharp and `Web animations`:** its numbers here are too high, because it did not get the bounds of the blurred layer. With them, a still frame takes 90 ms in place of 180.
- **With one thread**, `Web feed` takes less than half of the time of SkiaSharp, `Web animations` 0.6 times, and `Web shop` about the same. `Web article`, `Web tables` and `Web game` take 1.2 to 1.5 times as long, for the reasons in [plan 9](2026-12-25-drawing-09-cpu.md#speed-next-to-skiasharp): more exact edges, and the work for each cell.
- **With 8 threads**, every page is at least 3.5 times as fast as SkiaSharp, which draws a bitmap with one.

**Millions of instructions of the processor**, still / whole pixels / parts of a pixel / moves:

| Page | Without a GPU | SkiaSharp | With a GPU | Skia Ganesh | Skia Graphite, exact edges |
| :--- | ---: | ---: | ---: | ---: | ---: |
| `Web article` | 59.2 / 45.0 / 70.0 / 70.5 | 38.5 / 26.1 / 54.6 / 48.5 | 0.9 / 0.7 / 1.0 / 0.7 | 1.4 / 1.5 / 2.9 / 1.6 | 3.8 / 4.1 / 5.4 / 4.0 |
| `Web shop` | 854.8 / 703.0 / 851.1 / 770.9 | 672.3 / 640.0 / 1223.1 / 673.3 | 2.9 / 2.6 / 3.2 / 2.1 | 4.1 / 5.2 / 7.9 / 4.5 | 7.3 / 8.0 / 10.5 / 7.8 |
| `Web tables` | 232.8 / 217.3 / 217.4 / 211.2 | 110.5 / 110.8 / 114.6 / 114.7 | 1.9 / 1.7 / 2.6 / 2.7 | 13.4 / 13.7 / 16.8 / 15.2 | 18.5 / 18.7 / 22.0 / 19.1 |
| `Web feed` | 351.1 / 326.7 / 323.0 / 341.5 | 351.5 / 363.1 / 360.6 / 361.4 | 2.9 / 1.9 / 2.1 / 2.1 | 3.6 / 3.1 / 4.6 / 3.9 | 6.3 / 5.9 / 7.4 / 6.5 |
| `Web animations` | 1801.5 / 1410.1 / 1667.7 / 1448.6 | 1890.6 / 1936.9 / 2454.3 / 1871.8 | 3.2 / 2.0 / 4.1 / 12.1 | 3.9 / 3.8 / 5.5 / 23.7 | 8.0 / 8.2 / 9.8 / 22.8 |
| `Web game` | 700.9 / 617.8 / 686.9 / 628.6 | 290.8 / 274.8 / 339.1 / 293.9 | 4.3 / 2.9 / 3.9 / 3.0 | 7.0 / 5.6 / 9.5 / 7.6 | 8.7 / 8.1 / 10.1 / 13.6 |

### Memory and allocated bytes of the pages

MB that the process takes on the same Mac beside the images and fonts of the page, still / whole pixels / parts of a pixel / moves. With a GPU, this includes the driver and its programs:

| Page | With a GPU | Without a GPU, 1 thread | Without a GPU, 8 threads |
| :--- | ---: | ---: | ---: |
| `Web article` | 424 / 425 / 431 / 423 | 14 / 14 / 12 / 12 | 15 / 17 / 18 / 16 |
| `Web shop` | 441 / 480 / 486 / 495 | 14 / 15 / 15 / 15 | 16 / 17 / 17 / 17 |
| `Web tables` | 434 / 447 / 467 / 490 | 16 / 17 / 17 / 16 | 23 / 24 / 24 / 24 |
| `Web feed` | 467 / 474 / 578 / 540 | 45 / 46 / 46 / 47 | 49 / 48 / 49 / 49 |
| `Web animations` | 437 / 519 / 557 / 817 | 81 / 83 / 83 / 209 | 86 / 87 / 88 / 218 |
| `Web game` | 472 / 485 / 529 / 477 | 14 / 15 / 20 / 15 | 17 / 18 / 18 / 18 |

- **Managed memory that all threads allocate for a frame**, once the lists have grown: 0 or 1 byte with a GPU, at most 22 with one thread and at most 89 with 8 threads. The few bytes are averages over seconds, from a list that still grows once.
- **`Web animations` needs 666 frames until then**, when its content moves without a GPU. Moving text has a new size or place in each frame, so it needs new images of its glyphs, up to the 64 MB of their cache. After that, 100 seconds with one thread allocated 24 bytes per frame.
- The array of this cache doubled without a look at the limit, and could take 128 MB. It stops at 64 MB now, and `SmallGlyphsOfManySizesStayWithinTheirLimit` checks it.

### Memory while a view zooms

A picture of 3072 × 2048 pixels grows from 10 % to 100 % over 250 frames and goes back over another 250, eight times. MB of managed memory that all threads allocated in cycles 3 to 8 together, before and after the renderers kept what a zoom needs again:

| Scene | With a GPU | Without a GPU, 1 thread | Without a GPU, 14 threads |
| :--- | ---: | ---: | ---: |
| `Blurred window` | 134.2 → 25.0 | 2,277.7 → 0 | 2,278.4 → 0.3 |
| `Dashboard` | 133.5 → 25.3 | 0 → 0 | < 0.1 → 0.1 |
| `Page` | 0.3 → 0.2 | 0 → 0 | 0 → 0 |
| `Map` | 394.4 → 18.2 | 0 → 0 | 2.0 → 1.4 |
| `Web article` | 7.0 → 7.1 | 623.7 → < 0.1 | 645.8 → 0 |

- What remains are mostly first times: a list grows when a cycle needs more than all before it. In 60 cycles of 100 frames, `Page` allocated for the last time in cycle 14 and `Web article` in cycle 41.
- No list, table of tiles or memory for blurs was given back during these cycles. They go after 600 frames in a row that need much less, and the memory for blurs after 120 frames without any.
- The price is memory after one huge frame, which stays for ten seconds instead of two at 60 frames per second.
- Instructions of still frames changed by 0.006 % at most, and no pixel changed.

### When to keep pixels of a page

Two ways to scroll, by 7 pixels in each frame: all visible pictures are drawn again, or an engine keeps rows of finished pixels and moves them. The kept rows need 30 MiB. Median and 95 % in ms:

| Page | Way | With a GPU: the processor | With a GPU: the GPU | Without a GPU, 1 thread | Without a GPU, 8 threads |
| :--- | :--- | ---: | ---: | ---: | ---: |
| `Web article` | Drawn again | 0.18 / 0.24 | 0.36 / 0.60 | 2.01 / 2.49 | 0.37 / 0.50 |
| `Web article` | Kept rows | 0.05 / 0.06 | 0.34 / 0.36 | 5.16 / 5.52 | 0.88 / 0.93 |
| `Web shop` | Drawn again | 0.23 / 0.31 | 0.58 / 0.63 | 25.2 / 27.5 | 3.52 / 3.78 |
| `Web shop` | Kept rows | 0.02 / 0.03 | 0.33 / 0.35 | 3.71 / 3.91 | 0.65 / 0.73 |
| `Web feed` | Drawn again | 0.19 / 0.25 | 0.57 / 0.59 | 12.4 / 15.0 | 2.05 / 2.41 |
| `Web feed` | Kept rows | 0.09 / 0.14 | 0.62 / 0.68 | 13.8 / 14.0 | 2.31 / 2.42 |

- **With a GPU, no page needs kept pixels.** They save half a millisecond at most.
- **Without a GPU, they only help a page with many scaled images.** `Web shop` is then almost seven times as fast. `Web article` takes more than twice as long, probably because it is mostly empty paper, which costs less to draw than to copy. `Web feed` gains nothing, because its glass bar is drawn again either way.
- Both ways give the same pixels, to one step of 8 bits.

## 2. Pages that want to harm

A program that shows a page of a stranger cannot check the picture first. The numbers of commands, layers and clips are limited, but they do not bound the time. So a picture can be drawn with a limit for its work:

```csharp
public void Draw(Picture picture, long maxWork, in Matrix3x2F64 transform) // PictureRecorder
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
| With a GPU | 750 ms | 642 ms (tiny picture images), 575 (tiny writable images), 573 (small spaces) | 151 ms |
| Without, 14 threads | 2,550 ms | 1,553 ms (new images), 1,547 (tiny blurs), 1,026 (pile of backdrops in layers) | 301 ms |
| Without, one thread | 4,050 ms | 3,516 ms (thin columns in 32 clips), 2,681 (thin columns in clips), 2,519 (noise) | 532 ms |

All of them are within their goals.

On a Ryzen 9 9950X with Windows, they are too without a GPU: at most 1,739 ms with all threads and 3,986 ms with one. With a GPU, a few first frames take longer than the goal, and the next frames of these pictures at most 153 ms:

| | Over 750 ms | The slowest ones |
| :--- | ---: | :--- |
| GeForce RTX 4070 | 4 of 72 | 907 ms (tiny writable images), 837 (headrooms of a tiny photo), 792 (clips by 64 shapes), 770 (tiny gain maps) |
| Radeon RX 7600 XT | 3 of 72 | 983 ms (tiny picture images), 831 (tiny writable images), 774 (headrooms of a tiny photo) |

At most 67 ms of each are on the GPU, the rest is the processor. The prices stay as they are: they say how much work a picture is, and not how long a computer needs for it.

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
- [x] [Cancel a bitmap frame](../../site/docs/cpu.md) with a token after the options. Preparation checks at each part and every 4,096 commands or glyphs. Workers check every chunk and finish before the exception reaches the caller. A surface keeps its indivisible draw. Code supplied by the caller can run to completion.
  - On an Apple M4 Pro, .NET 11, 1920 × 1080, the median and maximum times from cancellation to the exception were 0.248 and 13.935 ms on one thread (428 stops), 0.306 and 12.589 ms on 14 threads (413 stops). The probe used the cases of `ExpensivePictures`, including a million edges and a million dashes. These times depend on the machine and its load.
  - One thread, three rounds of still bitmap frames against `e148b65a` in linear light and encoded sRGB. Across Dashboard, Moving shapes, Map, Icons, Page, Glass cards and Shadows the largest instruction increases without a token were 0.028% with tiering off and 0.018% with PGO. With tiering off, adding a live token cost at most 0.230%, including a separate run of Board. With PGO, Dashboard took 1.28% more in linear light and 1.48% more in encoded sRGB with the token.
  - A sort checks once up to 131,072 numbers, then every 4,096 comparisons for larger sorts. With tiering off, adding a token cost −0.08%, +0.22% and +12.60% at 5,000, 100,000 and 1,000,000 random numbers. A check at every comparison cost +81.95%, +35.46% and +32.06%.
  - Tests stop at every check and at 100 random checks with one renderer, on one and four threads. Retried pixels match a fresh renderer byte for byte. Three steady frames allocate 0 bytes on the calling thread.
  - Instructions of `FrameBenchmarks.Build` with PGO against `ea126e81`, medians of three alternating pairs (seven for Map). Dashboard +0.0003%, Moving shapes −0.2256%, Map −0.0138%, Board −0.0119%, Icons −0.2990%.
- [x] Planes without a GPU, and a frame that is divided for nothing:
  - A part of a frame only draws the part of a page that its pixels read (`PlaneMath.GetPageRegion`). 12 planes over the whole window take 53 ms instead of 1,939 with 14 threads, and 307 instead of 3,003 with one: 12 times as long as one plane.
  - One rule for all kinds of memory (`CellFrame.HelpsToDivide`): a part is only divided if its halves have room, or together need less than 7/4 of what it needs. For surfaces, a walk counts what each half needs, without drawing anything. For shapes, the renderer looks if nearly all of them cover the whole part. A frame with a plane, and each part of a divided frame, is counted before anything is drawn. For a page of 50,000 commands with one card as a plane, this takes 3.5 million instructions, or 0.1 ms: 4 % of the frame if one screen of the page is seen, and 0.6 % if all of it is. A page without a plane has no such walk.
  - A pass of a filter never has more pixels than one surface can have. A wide shadow on an 8K target (a deviation of 800 pixels) was missing before, and is now drawn with half as many pixels in each direction.
  - The margins of large blurs need no change: with a deviation of 400 pixels, a blur over an 8K target takes less than twice as long as one with 100.
  - Backdrops are only drawn when all shapes of a part have a place, so a pile of them is not drawn again because of too many shapes.
  - **What stays:** layers with a blur are drawn while the shapes are added. Below more than about 900,000 shapes in one place, each attempt draws them again. In a picture with a limit, such a frame takes 1.5 s at most (4,000 layers over 32 × 32 pixels, 12 divisions).
- [x] A picture with a limit also leaves an eighth of the places in the rows of cells (`CellLimits.RowItems`). They are known before the rows are filled. As long as there are too few items to fill them, nobody counts, so a page of text costs nothing more.
- [x] The budgets of the caches as options of a renderer. A phone needs less, a browser on two large screens more. `CacheBudgets` has one for images, one for shapes and one for layers, and `TextLayoutBuilder` takes the one of its shaper. They count what stays after a frame, so they never change the pixels of a complete frame.
- [x] A lost device: all tabs lose it together. The docs and a test with two windows show how to go on with a new one.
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

- [x] The [reader](../../site/docs/reading.md). Each item maps to one recorder call. The [sample](../../samples/ReadPicture/PictureReplay.cs) uses only public API. A replay with the same draws, layers, clips and plane bounds gives identical pixels on each renderer. When the recorder can leave something out, an edge can be cut once instead of twice. The limits of `FeaturePairTests` apply then. If the bounds of a plane change, its page grid can move, so the test compares the recorded commands, matrices and options. The next replay must be exact.
  - The tests read every Gallery page, every benchmark scene including Board, 100 random pictures, all feature pairs and 969 triples. Each pair checks the CPU on every seed and Vulkan on one. Every eighth triple also checks pixels. On the M4 Pro, `FeaturePairTests` went from 35.62 to 35.32 s with SIMD and from 108.41 to 127.09 s without it (+17.2%). `PictureReplayTests` took 13.53 and 26.04 s respectively.
  - When the layers have the same bounds, reach and command structure, comparing the original and the replay gives the same damage as comparing each with itself. This always holds between the first and second replay.
  - A filter whose reach exceeds the comparison window compares live images and recorded commands, including nested layers and planes, within the visit budget. With an unchanged unbounded tile, damage went from the entire frame to none. A changed input, a change below its backdrop or a comparison that hits a limit redraws the layer.
  - Planes use the same command comparison and check live images in that walk. The target decides their page scale. A write beside a crop at scale 1/64 and a clip enlarged a billion times both change pixels. Each redraws the projected plane. At scales 0.5, 1 and 2, another card with the same drawing recorded again stays clean.
  - Clips, layers, sharp edges, planes and spaces have explicit ends. A space gives its children in recording order, each with its own clips. Nested pictures and image slots stay references. Shared filter steps give one change per region and one per set of parameters.
  - Reading a space with clips, flat runs and a plane, and reading 32 nested spaces with marks, each allocated 0 B. The replay tests cover crossing planes, spaces inside filters and planes, a folded layer around a plane, and two flat runs separated by a discarded plane.
  - Only a blurred inner shadow needs more data to replay, three doubles for the offset and spread. A command has the same size as before.
  - Instructions of `FrameBenchmarks.Build` against `9afd479a` on an Apple M4 Pro, for Dashboard, Moving shapes, Map, Board and Icons. Without PGO the changes were +0.0108%, +0.0068%, +0.0007%, -0.0053% and -0.0094%. With PGO they were -0.2102%, -0.0199%, +0.0128%, -0.0372% and -0.3097%. Moving shapes with PGO first gave +0.2363%. Five alternating pairs gave medians of 34,308,556 and 34,301,743 instructions.
  - `PictureReaderTests.DeepScopes`, Apple M4 Pro, Release, .NET 11. Means of 50 reads for 10,000 nested clips, nested layers and draws alternating between clips under 10,000 others were 0.440, 3.576 and 1.634 ms. Reading 10,000 sibling layers at depth 20 took 0.662 ms. A side clip with a draw at each of 10,000 levels took 0.468 ms. With empty side clips, keeping 16 runs reduced 92.138 ms to 5.643 ms (three reads). Each read allocated 0 B.
- [x] **Where a glyph comes from.** In the text package, `Font.TryGetFont` finds a font whose face, size and options give the same glyph source. `FontFace` gives the file bytes and face index. The size of the run stays on the run. A foreign source supplies outlines. Eight tests cover all ten test fonts, repeated axis tags, palette overrides, tracking, collections and unpacked WOFF and WOFF2.
- [x] [`RecordingScope Mark(int id)`](../../site/docs/reading.md#marks) for links, tags and tools. `Mark` and `EndMark` give the same identifier. Both can be skipped. Empty marks disappear, even inside discarded layers.
  - A separate table keeps the boundaries. A layer that folds records how its commands and clips move. `Finish` applies the moves in opening order, once per layer and boundary. Neither renderer nor redraw history sees the marks.
  - The allocation test records and reads 2,048 marks per frame for 100 frames with 0 B allocated after warmup. The replay sample keeps marks in their scopes, including inside planes and sharp edges.
- [x] **[`PictureWriter` and `PictureLoader`](../../site/docs/reading.md#send-a-picture-to-another-process)** send pictures between processes of the same build. They are in `XenoAtom.Drawing`: a package of its own for two classes was one too many. A resource that the other side has is only an id, and the same id gives the same object in the next frame.
  - [TwoProcesses](../../samples/TwoProcesses/Program.cs) moves a train, lights the windows and repeats a message to show refusal and recovery. The JIT and NativeAOT runs produced identical PNG files.
  - All three gradient kinds keep `Gamut`. An Oklch gradient between two sRGB colors changes pixels without it. The replay test compares both renderers, and `PropertyTests` checks the list of public properties to carry.
  - `GlyphRotation.FromDirection` keeps the sine and cosine of a unit direction. The test compares the bits for a million random angles, a million directions and angles near the axes.
  - The writer sends glyphs as outlines and painting calls, without fonts. The loader owns one object for each id. The two tables keep unused entries for 120 messages or 64 MiB, oldest out first. The default loader budget is 512 MiB. HDR bitmaps carry their peak and both kinds of image draw keep their headroom cap.
  - `ResourceTablesAgreeAfterEveryMessage` compares id, kind, byte charge and age for active and idle resources after each of 3,000 frames. A refusal drops the tables. The loader checks room for a layer that folds around many clips before closing the layer, including the matrices of a union.
  - The path builder needs room only while building a path. Hiragino Sans GB and STHeiti Light, each in a fresh process, gave 20,992 and 20,923 distinct glyphs for the supported characters in U+4E00 to U+9FFF. Loading one run kept 72,049,344 and 96,112,432 managed bytes. At the observed mean outline size plus 1,024 bytes per glyph, 512 MiB holds about 129,000 and 101,000 such glyphs before other resources. Charging the full builder per glyph would have allowed only 27,100 and 20,100.
  - Six runs of `ChangedMessagesAreRefusedOrDraw`, 10 seconds each with seeds 319, 211, 7823, 10151, 12713 and 3671. Of 4,515,686 messages, 960,182 drew and 3,555,504 were refused. The longest case including earlier messages and a draw took 358.271 ms. Sampling the whole process every 128 cases gave at most 197,296,128 bytes resident and 99,254,272 bytes of growth.
  - The 8 MiB test allocated 5,804,376 bytes across the initial load, an accepted image change and a refused change. On the Web article, 216,000 still frames allocated 0 B on each side. The managed heap at frames 1,000 and 216,000 was 83,890,112 and 83,880,528 bytes. Changing one pixel every 250 frames gave 864 updates, 0 B allocated on each side and 83,946,432 and 83,914,656 bytes. Only message numbers age entries.
  - The replay tests compare the pixels of a loaded frame with a replay on CPU and Vulkan, then load it again. A scroll keeps the same picture and textures and produces no new edges. An osx-arm64 NativeAOT program loaded and drew ten frames without a build warning.
  - On an M4 Pro, Release, .NET 11 without tiering. Medians of 31 trials after two warmups, fresh pair and tile cache, reused buffer. Record covers the root after setup. Build covers CPU preparation for Vulkan. Transport excluded. Each cell gives **bytes · write / load / record / build** in microseconds. The scroll is seven pixels. The six still frames each allocated 0 B over 1,000 calls.

  | Scene | First | Still | Scroll |
  |---|---|---|---|
  | Article | 23,502,359 · 992 / 2288 / 1 / 300 | 29 · 0.024 / 0.018 / 0 / 61.1 | 1,451 · 10 / 6.33 / 1.83 / 5.71 |
  | Shop | 31,599,676 · 1053 / 1487 / 12.1 / 311 | 29 · 0.022 / 0.017 / 0 / 74.7 | 39,099 · 51.5 / 32.9 / 15.1 / 29.3 |
  | Tables | 483,125 · 351 / 209 / 2.79 / 388 | 29 · 0.023 / 0.017 / 0 / 127 | 16,712 · 16.6 / 16.1 / 3.04 / 51.5 |
  | Feed | 42,489,600 · 1293 / 3164 / 1.58 / 306 | 29 · 0.023 / 0.018 / 0 / 62.5 | 2,879 · 16.5 / 8.79 / 4.08 / 25 |
  | Animations | 9,765,585 · 335 / 444 / 5.58 / 240 | 29 · 0.024 / 0.018 / 0 / 52 | 14,669 · 18.8 / 12.9 / 5.88 / 18.4 |
  | Game | 6,178,053 · 309 / 353 / 24.6 / 268 | 29 · 0.022 / 0.017 / 0 / 90.4 | 81,425 · 81.6 / 47.2 / 25.8 / 50.1 |

  - Milliseconds to load per decimal MB, median of 11 trials after two warmups. Repeated picture draws took 5.19, marks 3.84, nested layers 3.18, small definitions 1.54, nested clips 1.20, folding layers 0.54 and one long gradient 0.51. Each used 10,000 items except the gradient with 40,000 stops.

The package uses only public API, as the sample does. That proves that the reader is complete. Pictures as PDF are [postponed](../../site/docs/known-issues.md).

## 4. The guide

- [x] [Drawing a web page](../../site/docs/web-engine.md) covers the division of work, pictures and redraws, threads, untrusted input and the calls for CSS, SVG and HTML canvas.
  - One Apple M4 Pro thread at 1600 × 1000 in encoded sRGB, medians of 15 warm draws in ms. A shared table grid 2.61, 10,000 cell borders 7.86 solid and 17.78 dashed. Fifty waves 9.56. Fifty lines of gradient text 4.30 with glyph paint and 15.60 with outline clips. Fifty border strips 3.53 with patterns and 5.71 with separate tiles. Fifty flat or isolated rows 0.30, with a multiply in each 4.13.
  - In ten rounds of 50 frames with outline clips, only the second allocated, 184 B. The last 400 frames allocated 0 B.
- [x] [The Skia table](../../site/docs/migration.md) covers surfaces and snapshots, perspective, the picture reader, shaping and sharp edges.

**Zero allocations:** each scene of step 1 in its still, scrolling and moving frames, [measured](#memory-and-allocated-bytes-of-the-pages) and checked by a test.
