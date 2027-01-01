---
title: "Drawing 10: ready to use"
status: in-progress
created: 2026-12-25
summary: Partial redraws, a last comparison with Skia, a sample gallery, NativeAOT, complete documentation, and a public API that has been read once as a whole.
---

# Drawing 10: ready to use

Read [the overview](2026-12-25-drawing-00-overview.md) first. It needs all other plans.

## Steps

- [x] **Partial redraws.** A `RedrawHistory` compares each frame with the one before, and gives the area that an image of the window lacks. `Render` takes this area and only changes its pixels, to those of a full redraw. [Steps and decisions](#partial-redraws).
- [ ] **The last comparison with Skia** over all scenes: CPU time, GPU time, memory, first frame. The numbers go into the readme and the page of the design, with the machine and the versions. What is slower than Skia gets a reason or a fix. [The Mac](#the-last-run-on-the-mac) and [Windows](#the-third-run) are done with the code of 29 December.
- [ ] **The GPU on Windows.** One command, `gpu`, measures our renderer and Skia, and writes one file ([how to run and read it](../../doc/benchmarks.md)). On Windows and Linux, both draw on the same Vulkan device. On a Mac, our renderer goes through a driver that translates Vulkan to Metal, and Skia uses Metal itself. Three runs on Windows are done. The second one, with the code of all plans, says that our shaders are no longer the limit there, and found what was left to repair. The third one has the numbers after that: [all of them, and what is still open](#the-gpu-on-windows).
- [x] **Speed without a profile.** NativeAOT has no profile of the JIT, so small methods stayed calls in hot loops: with `DOTNET_TieredPGO=0`, text took 1.8 times as long to flatten and dashes 1.2 to 1.6 times. Paths, tiles and colors now take about as long without a profile and with NativeAOT as before with one: 0.94 and 0.92 times on ARM64 in the geometric mean. A test reads the machine code and finds calls of small methods that come back. Bitmaps, the rows of colors and the codecs were measured too and need nothing. The numbers for ARM64 and x64, what is still slower, and the way to measure are in [plan 2](2026-12-25-drawing-02-paths.md).
- [ ] **The shader as a whole.** When all features are in it, measure once, on the Mac and on Windows, what each of them costs a frame that does not use it: the weight of text (1 to 5 %, plan 6), clips, images and layers. Then arrange the shader anew as a whole, and not for one of them. Gradients and images come first, because transparent ones took 3 to 9 times as long as with Skia Ganesh on the Mac, and up to 10.6 times on an RX 7600 XT. [The study](#the-paints-in-the-shader) says why, and what is built in which order.
  - [x] Large areas push the color of their draw. [What it gives](#the-pushed-color-in-the-renderer): 7 to 22 % less time for a layer with a gradient, and 31 to 48 % less for one with an image.
  - [x] Gradients as pieces, as code of `XenoAtom.Drawing` with its tests. The CPU renderer takes them later.
  - [x] The shaders draw the pieces, with the shorter pattern against bands, and each large area has the pipeline for its own paint. [What it gives](#the-pieces-in-the-renderer): up to 45 % less time for a layer with a gradient.
  - [x] What is rare has pipelines of its own, because its code costs time even when it does not run. [What it gives](#what-is-rare-in-the-renderer): 40 to 44 % less time for a layer with an image, and 10 to 14 % less for one with a gradient.
  - [x] A rare shape does not make the others slower. [Runs of rare shapes](#runs-of-rare-shapes) have draw calls of their own: 11 to 17 % less time for frames with many images and one clip by a path, or one repeated image.
  - [x] The sampler reads images, but [not at their edges](#what-we-did-not-take). The seamless layers, which call the paint once for each shape near a pixel, take as long as before.
  - [x] The CPU renderer has taken the pieces, and the old way is gone.
  - [x] A picture that begins with its background does not run a shader for it. [The clear](#a-background-as-a-clear) takes 2 to 8 % off a still frame in six of ten scenes.
  - [x] Clips with a shape have a pipeline of their own. [What it gives](#clips-with-a-shape): 3 to 13 % less time for still frames with many small shapes.
  - [x] [A shorter formula](#a-shorter-formula-for-rounded-rectangles) for rounded rectangles that are not turned.
  - [x] No study of the variants for NVIDIA and AMD. On both, a transparent gradient with two colors takes 1.0 to 1.2 times as long as one color, so another shader has nothing to gain there. What is slow on AMD [is not the shader](#the-gpu-on-windows).
- [x] **Many small paths.** `Icons` takes 6 to 8 % more cycles than before the clips with a profile of the JIT, and 21 to 22 % more without one. The loop waits more for values, in many places at once, so there is no single line to repair. [Where the cycles go](#many-small-paths).
- [x] **Memory and start.** [The first frame](#the-first-frame) is measured. [One page](../../site/docs/performance.md) has the budgets of all caches. Both renderers give memory back after a huge frame, and `Trim` frees what a hidden window does not need. A `BitmapRenderer` then makes everything again: the next frame takes as long as the first one of a new renderer, up to 5 ms longer than usual in seven scenes of the benchmarks. With small areas only, what the last complete frame needed stays, and so does what the last area of at least a quarter of the target after it needed: a window shows a spinner for some seconds and then scrolls, and this must not allocate everything again. Before, a window with 40,000 ellipses allocated 27 MB without a GPU and 19 MB with one each time, which took 2 to 6 ms.
- [x] **One pool of memory.** Buffers of types without references come from `ArrayPool<byte>.Shared` through `PooledBuffer<T>`. .NET has a pool for each type, and never uses an array of one for another type: 64 KB for each of eight types, one after the other, allocated 581 KB, and now 66 KB. To decode eleven files and draw one frame, the first allocations go from 58,962 to 58,681 KB. `ImageShrinker.Halve` needs 6 to 9 % fewer instructions, because the loop over its columns is a method of its own. WebP is a little slower with NativeAOT, alone on the Mac, in the middle of 24 pairs: a photo without loss takes 0.15 % more instructions and 0.8 % more cycles, a window 0.19 % and 1.7 %, a small picture 0.22 % and 0.6 %, one with alpha 0.15 % and 0.9 %, and a photo with loss 0.42 % and 0.8 %. The cause was not separated: it can be the buffers, or only the new place of the hot loop in the machine code. `Span` needs the attribute for inlining: without it, NativeAOT made a call, and WebP without loss took up to 1.3 % more instructions. The text library follows with [plan 15](2026-12-26-drawing-15-web-text.md).
- [x] **Long run.** `LongRunTests` draws windows that always change, with everything that a picture can have, with a GPU and without, for 20 seconds, or as many as the variable `XENOATOM_DRAWING_LONG_RUN` says. It checks that no memory grows, that there is no validation message, that frames without a snapshot allocate nothing, and that all objects are freed. In two minutes on an Apple M4 Pro, the memory of the process, with the validation layer, stayed between 653 and 662 MB after the first ten seconds. It can also change by 64 MB at once, because the device reserves its memory in blocks of this size. The test does not count these blocks as growth of the process. A lost device gives one error, and a new renderer draws the same ([how](../../site/docs/vulkan.md#when-the-device-is-lost)). Ten minutes on the same Mac, on 1 January 2027, with the validation of each: 609 rounds with Metal, where the process grew by 2 MB, and 351 with Vulkan on KosmicKrisp, where it grew by 20 MB. The run found two faults of the test itself: it called the renderer without an autorelease pool, and its limit for the GPU did not know that the buffer with the edges can double. Not done on Windows and Linux.
- [x] **Samples.** `samples/HelloDrawing` is the quick start in one file. `samples/Gallery` shows each feature on a page of its own and draws PNG files without a window. Only `Gallery window` uses SDL3, on Windows, macOS and Linux (X11 or Wayland). The title and cursor show that a page is loading until its first frame. The page fits the pixels of the screen, also during a resize. A still page sleeps until the next event. On Linux the CI publishes the Gallery with NativeAOT, draws all pages and checks on a headless surface that frames allocate nothing once a page has drawn its largest one.
  - On macOS with KosmicKrisp, a window of 320 × 200 points drew 640 × 400 pixels. It changed page, switched to Display P3, resized to 720 × 450 pixels, drew nothing while idle or minimized and drew again on restore. The window code around `PagePresenter.Show` allocated 0 bytes in 90 frames of the animation. All 42 pages passed `frames --texture` with NativeAOT and no SDL library. A [trial on Linux](https://github.com/XenoAtom/XenoAtom.Drawing/actions/runs/52119099650) with NativeAOT and Lavapipe passed on X11 and Wayland in 15 seconds together. The window still needs a run on Windows.
- [x] **The SVG test.** A small SVG reader in the test helpers draws 1,311 files of resvg and compares the pictures. 1,135 agree, 145 differ and have [a line with the reason](../../src/XenoAtom.Drawing.Testing/Svg/Suite/differences.txt), and 31 need something that the reader or the library does not have. It is not a product. What it changed in the library: an ellipse starts on the right, the lines of a curve are the same from both ends and for each view, their default tolerance is 0.1 pixels, and letter spacing is as in CSS.
- [x] **The API as a whole.** Two sessions read every public name of the four packages, each one alone: same words for same things, no type that only one internal caller needs, no optional parameter that will hurt later. The changes are made. [What was decided](#the-review-of-the-api).
- [x] **Documentation.** The readme has a picture and a quick start, which is the code of `samples/HelloDrawing`. `XenoAtom.Drawing.Docs.Tests` compiles all code in the readme, in `doc/` and in the examples of the XML docs, and checks the links. A push that changes only the docs runs it in a workflow of its own. There is one page for each topic, and [the first one](../../site/docs/readme.md) says what to read first. A session that only had the docs and the packages wrote three programs with them: a drawing from `System.Drawing`, a card on the GPU, and a line of an editor. All of them built and drew the right picture at the first try, and the docs were corrected where it had to guess. The text for the day of the release is written with 1.0.0. The local commit `refs/release/docs-0.1.0` is a draft of it.
- [x] **The Gallery in the docs.** `doc/gallery.md` shows a picture of each page, and the readme the best ones. Whole designs show what the library can do, and a page for each feature shows how. A check fails when a page has no picture, or looks different from it.
- [ ] **No task is left open.** The tasks that sessions proposed while they built these plans are done, in this repository and in XenoAtom.Interop.
- [ ] **Ready for x64.** The primitives are measured and optimized on an AMD Ryzen 9 9950X ([plan 1](2026-12-25-drawing-01-values.md), [plan 2](2026-12-25-drawing-02-paths.md)). Most other numbers in the plans are from an Apple M4 Pro. All benchmarks have run on the Ryzen with Windows ([the third run](#the-third-run)), and on the Mac after the changes that came out of the runs before. One command, `all`, runs all benchmarks, and all scenes on each GPU, and writes one file. It finds new benchmarks, scenes and renderers by itself. [One page](../../doc/benchmarks.md) says how to run it, how to read the file, and what to look at first. The tests of the renderer run on the GPU that the variable `XENOATOM_DRAWING_GPU` names. The processor and one graphics card take 67 minutes on the Ryzen and 49 on the Mac, and a second card 24 minutes. Still open: the scenes that are slower than with Skia on Windows.
  - [x] The same run tests what XenoAtom.Graphics got for Windows: textures of Direct3D 11, planes of a video, and the time when a frame is shown. It is in the package 1.4.0. A `VideoImage` shows the planes of such a texture, and two known issues are gone. The time of a visible window still needs somebody in front of the desktop.
- [x] **Two additions for text in an interface:** a step of the caret to the left or to the right on the screen, for lines with Arabic and English (`TextLayout.GetPositionLeftOf` and `GetPositionRightOf`), and `TextLayoutBuilder.Measure`, which gives only the size of a text and creates no lines.
- [x] **0.1.0**, which tests the packages and their release, and which XenoAtom.UI uses. Published by the tag `0.1.0` through `ci.yml`. A program outside of the repository uses all five packages from nuget.org, with the JIT and as a native program.
- [ ] **1.0.0**, after [all other plans](2026-12-25-drawing-00-overview.md#for-a-web-engine). Version 1.0.0 of all packages on nuget.org, published by the tag `1.0.0` through `ci.yml`, which NuGet trusts. Installed and used by a project outside of the repository.
  - [x] The public API of all packages is read once more as a whole, because no name can change after it. Since then, only budgets for caches were added: `CacheBudgets` for the renderers, and `cacheBudget` for shaped text.
  - [x] [The known issues](../../site/docs/known-issues.md) are read again on 1 January 2027. HarfBuzz 15.1 is not on NuGet yet, so all of them stay in the list.
  - [x] The public API is read a last time before no name can change: four changes. `GpuFrameTime` is in `XenoAtom.Drawing` for both renderers, `ShapedText.GetGlyphs` is `GetGlyphRange`, `TextureImage.NativeTexture` of Metal is `Texture`, and `FailureCount` counts each command buffer once.
  - [x] The packages bring [skills for coding agents](../../site/docs/agents.md), and their XML docs have no internal members.
  - [ ] All benchmarks [have run on Windows](#the-third-run) with the code of all plans, and it is optimized there ("Ready for x64"). Then the last comparison with Skia uses the final code. The owner decided on 1 January 2027 that 1.0.0 does not wait for this, nor for the other open steps with Windows and other graphics cards: none of them changes the API.
  - [x] The comparison gives Skia the bounds of its layers in all scenes that have small ones. They used `SaveLayer` without bounds. On the Mac, our lead fell from 51 to 7 times in `Small groups` and from 89 to 23 times in `Soft icons`, and `Blended cards` was slower than with Skia until its cards [shared their passes](2026-12-25-drawing-08-paints.md). [The benchmarks](../../site/docs/benchmarks.md) are corrected.
  - [x] Tried with packages of a local folder, on this Mac: `HelloDrawing` draws the same picture with the JIT and as a native program of 6.4 MB, without a warning. A package needs exactly its own version of the others, because they use internals of each other. A program that mixes versions gets the warning NU1608.

## The review of the API

The rules for numbers and structs that came out of it are in [the overview](2026-12-25-drawing-00-overview.md#numbers), and what can come later is in [the known issues](../../site/docs/known-issues.md).

- **A name says what a mistake would hide.** `BitmapAlpha.PremultipliedLinear`, because `Premultiplied` means multiplied after encoding to Skia, WPF and Cairo, and nobody sees the difference in the bytes. `LockWrite` and `LockRead`, because without a `Dispose` other threads wait forever.
- **The place to draw comes first,** in `BitmapRenderer.Render`, `VulkanRenderer.Render` and `TextLayout.Draw`.
- **`Finish` does not throw for a clip or a layer that is open.** It would refuse `using var clip = …` in a method that returns the picture, and would not see a forgotten scope that ends with the one around it.
- **`Shadow` has no constructor.** `new Shadow(color, 0, 2, 6, 0)` cannot be read.
- **`TextRun.Glyphs` is null for a tab.** An empty run would be one more object for each font, and one more call that draws nothing.
- **`ColorMatrix` on `LayerOptions` takes the numbers that the frame mixes,** as the blend modes do, while `ColorMatrixFilter.BlendSpace` (like every `LayerFilter`) can choose the space for each step.
- **No pairs of overloads that only differ in a `CancellationToken`.** A cancellable method takes `CancellationToken cancellationToken = default` as its last parameter, as in .NET. `IBitmapCodec` keeps its tokens without a default because only the library calls it.
- **Angles are in radians unless the caller-visible name says `Degrees`,** and units that could be misread are in the name (`Em`, `Percent`, `Stops`).
- **Gradient start/end vs arc start/sweep:** a gradient has a start and an end as in CSS and COLR; an arc has a start and a sweep as in path APIs.
- **`FontFace.Load(ReadOnlyMemory<byte>, ...)` keeps the memory without a copy,** matching .NET conventions for `ReadOnlyMemory<byte>` versus spans (`Load(Stream, ...)` copies).
- **Invalid colors and unknown enum values** may be replaced by what they count as (documented in the overview under "Structs").
- **`default` structs** that nobody filled have no source or font and add no custom exception of their own.
- **`DropShadowFilter(offset, blur, color)`** keeps the CSS parameter order.
- **`UnicodeScript : byte`** stays `byte` (78 values remain free, and Unicode adds about four scripts a year).
- **Operators of large structs do not use `in`.**
- **`TextLayoutOptions` sentinels, `BitmapOrientationExtensions`, and `Snapshot` beside `ToBitmap`** stay as they are.
- **Public limits are `static` properties**, not `const`, so callers do not bake old values into their assemblies.
- **`Picture.IsComplete`** is `false` when a nested picture deeper than `Picture.MaxDepth` is omitted; `PictureWriter` does not refuse it, so callers check `IsComplete` before sending.
- **Output structs (`TextHit`, `InlineBox`, `TextDecorationLine`, `VisibleImage`)** have `internal` constructors and get-only properties so callers cannot construct arbitrary results.
- **`TryRead`, `TryDecode`, and `TryLoad`** return `false` for bad or oversized files (even if catching internally) and still throw for caller errors and cancellation.

## The first frame

The picture of `HelloDrawing` at 1280 × 720 pixels, on an Apple M4 Pro, each time in a new process. Medians of 12 starts, in ms:

| Until the first frame | JIT | ReadyToRun | NativeAOT | Process with NativeAOT |
|---|---:|---:|---:|---:|
| `VulkanRenderer` | 408 | 327 | 267 | 295 MB |
| Skia with Metal | 66 | 58 | 43 | 231 MB |
| `BitmapRenderer` | 270 | 177 | 73 | 30 MB |
| Skia without a GPU | 47 | 41 | 26 | 11 MB |

Three steps have nearly all of the time with NativeAOT:

- **The `GraphicsManager`, 114 ms:** the system loads KosmicKrisp, the driver that translates Vulkan to Metal. A second one takes 1 ms. Creating it on another thread, while the program reads the fonts, saved only 17 ms, so the docs do not name it.
- **Two pipelines, 91 ms.** With the data of an earlier run it is about 5 ms, and [the docs](../../site/docs/vulkan.md#a-faster-start) show how. Creating both at the same time would save less, and change more code.
- **The fonts of the system, 47 ms.** They take 36 ms since all fonts of a file share one mapping. Skia only asks for one family. [Plan 6](2026-12-25-drawing-06-text.md) says why there are no threads.

The very first start of a newly built program took 2.5 to 3 s, twice, and every later one was fast.

## Partial redraws

- [x] A pixel gets the same number when its coverage comes from the edges of its tile, from its bytes or from the atlas. All three go through `GetCoverageOfByte`: a whole number times a constant, for which Vulkan wants the nearest float. Before, a division, `unpackUnorm4x8` and the texture gave the same step of 255 with another last bit. On Lavapipe, this was so for 32 to 49 % of the pixels on edges, and 2 of 5.3 million pixels then rounded to another step of 8 bits. The RX 7600 XT had such a pixel in a part of a frame. With the function, no bit differs on Lavapipe in seven formats, 32-bit floats included, and the tests compare all pixels exactly. It costs at most 2 % of the GPU time in still frames of `Page`, `Map` and `Icons`, and nothing in changed ones. Reading the atlas without a sampler, or as whole numbers, gives the same pixels, and is less than 1 % faster.
- [x] `RenderOptions.Background`. A frame that draws only an area must replace its pixels, so the renderer needs to know with what.
- [x] `PixelArea`, `RedrawHistory` and the comparison of two pictures, without a renderer.
- [x] `RenderOptions.Area` in the renderer for Vulkan.
- [x] A render pass that only loads and stores the box around the area, with `SetRenderArea` of XenoAtom.Graphics 1.2.0, if this box has at most a quarter of the pixels of the target. In a trial that always did it, a caret and a clock in two corners, or half of the window, took up to 37 % longer.
- [x] A path that is drawn in parts has the edges of the whole one. The start and the slopes of a whole line decide where it crosses its tiles, also if the view cuts it. And the stroker makes one hidden piece on each side where the path leaves the view, because a join decides where the edges of both of its segments end. A tile also has to know the same about overlaps in a part, or it gets samples instead of the exact area: so the rounded point decides whether a line is in the view, and the first and the last run of a contour are one. In 24,000 random parts of fills and of strokes, no pixel differs any more, and neither do the tiles of 4 million polygons. What is left is a point of a curve or of a stroke that lies between two units up to the last bits of a `double`: it can go to the other one in a part, which is 1/2048 of a pixel. In 600,000 paths with points at the borders of tiles, 31 had one, and none in 600,000 with random points.
- [x] The area in the renderer for the CPU. It draws the cells of 16 × 16 pixels that a rectangle touches, as it does for a part of a frame, and writes only the pixels of the rectangle.

**What was decided**

- **The history is a class of its own**, not a part of a renderer. So both renderers and a program with its own drawing can use it, and a program can skip a frame that changes nothing.
- **It has the last 8 frames.** For an older image, or one whose content is undefined, the area is everything.
- **An area has at most 4 rectangles.** Two become one if this adds at most 16,384 pixels.
- **What is the same must be the same object:** paths, glyph runs, gradients, images and pictures. Everything else is compared by its value.
- **An area without a background is an error,** because the old pixels would show through.
- **A part of a frame is built like the whole frame.** The same tiles, formulas and layers in the same order, or a pixel could get another color. What touches no rectangle of the area is left out, and the GPU cuts the rest at each rectangle. So one walk over the picture is enough for all rectangles.
- **Nothing depends on where a layer or an image lies in its texture.** This place can be another one in a frame that draws only a part. So a gradient or an image in a layer gets the place of the pixel in the target, and the shader rounds the place in an image to 1/256 of a pixel before the texture unit does it.
- **What an area does not touch keeps its tiles.** They are still on the screen, and the next full frame needs them. Only what the last full frame has drawn stays this way, without the images of small glyphs, which leave with the atlas they are in. A program that never draws a full frame again keeps nothing else for long.
- **Each pair of features is tested alone.** Random scenes with everything had seamless layers and filters together in two rows only, and nobody saw that a small target lost its layers. The part had fewer, so it was right and the complete frame was wrong. `FeaturePairTests` draws six scenes for each pair of what a picture can have. Both renderers must give the same picture, a part must have the pixels of the complete frame, and no limit may be reached.
- **In a few pixels, the two renderers still differ.** 42 of the 546 scenes have such pixels, at most 8 each. The scenes with the largest differences were followed to their cause, not all 42. Where shapes overlap in a pixel, up to 3 of its 16 samples can go to the other side: most differences of a few steps come from there. Three things make a small difference larger, and none of them is a fault:
  - The modes `Hue`, `Saturation` and `Color` have a jump at gray. Colors below them that differ by 0.0004 gave colors that differ by 14 steps of 255.
  - A color matrix can make the alpha from the color. A small difference at an edge became 22 steps.
  - A backdrop with more saturation makes the colors at an edge below it differ more. One step became 15.

What it gives, in ms of the GPU on an Apple M4 Pro for 3072 × 2048 pixels, as the mean of two runs that differ by at most 3 %:

| | Complete frame | Area, whole render pass | Area, small render pass |
| :--- | --: | --: | --: |
| `Editor`, a caret | 0.24 | 0.174 | 0.121 |
| `List`, a row | 0.33 | 0.186 | 0.128 |
| `Dashboard`, a card | 0.36 | 0.187 | 0.131 |
| `Editor`, half of the window (never a small pass) | 0.24 | 0.226 | 0.224 |

The processor needs 0.02 to 0.03 ms for a caret, and 0.05 to 0.07 ms for a complete frame. The comparison with the frame before takes 0.001 ms. `scenes --redraw` measures it.

## The GPU on Windows

The first run used an NVIDIA GeForce RTX 4070 and an AMD Radeon RX 7600 XT, with commit `8060aa2`. Its files are in the branch `gpu-windows-results`.

**What it has shown**

| Time of the GPU | RTX 4070 | RX 7600 XT |
| :--- | --: | --: |
| One transparent color, each further layer: ours, times the least that is possible | 1.0 | 1.0 |
| Transparent gradients and images, each further layer: ours, times Skia Ganesh | 1.3 to 5.0 | 2.8 to 10.6 |
| `Nested layers`, nothing changed: ours, times Skia Ganesh | 2.7 | 3.6 |
| `Fading rows`, nothing changed: Skia Ganesh, times ours | 3.1 | 3.5 |
| `Small groups`, nothing changed: Skia Ganesh, times ours | 18 | 18 |

- **The shader for gradients and images is slow on each GPU**, and not only through the translation to Metal. So it can be arranged anew with the numbers of any of them.
- **One color says little on the RTX 4070.** There, the least itself takes 0.0117 ns for each pixel, and one color of Skia 0.0059. The likely reason is the target: ours converts to sRGB, and the one of Skia does not. This can hide what our shader costs.
- **`Seamless map` cannot be compared**, because Skia draws it with seams.
- **Light scenes were not measured well**, because the clock of the GPU was not steady: the RTX 4070 went from 795 to 2790 MHz during `Moving shapes`. `Icons`, `Map`, `Editor` and `Page` have wide ranges there too. The layers over the whole target have narrow ranges, and count.

**The Mac shows the same.** A little later, with commit `6e9ebf8`, transparent gradients and images take 2.9 to 9.4 times as long as with Ganesh there, and one color 1.4 times the least. Since then, large areas have a pipeline of their own, and one color takes 1.1 times the least ([plan 8](2026-12-25-drawing-08-paints.md#the-time-per-pixel)).

**A GPU lowers its clock when it has little to do.** The command now lets it work right before each measured frame, and checks whether this was enough. `scenes --gpu` and `scenes --glyphs` do the same. Do not compare new numbers of light scenes with older ones of these commands: on the Mac, `Icons` took 0.30 to 1.03 ms before, and 0.25 ms now.

### The second run

Commit `c1ede483`, with all plans, on 27 December 2026. The clock of both GPUs was steady: four times as much work before a frame changed a layer by 0.0 % and 0.3 %. The reports are [the processor and the RTX 4070](https://github.com/XenoAtom/XenoAtom.Drawing/blob/340aabe4/doc/benchmarks/amd-ryzen-9-9950x.md) and [the RX 7600 XT](https://github.com/XenoAtom/XenoAtom.Drawing/blob/340aabe4/doc/benchmarks/amd-ryzen-9-9950x-rx-7600-xt.md). The small Radeon in the processor was not measured.

**Transparent layers**, each further one, in ns for each pixel:

| Alpha 0.5 | RTX 4070, ours | Ganesh | RX 7600 XT, ours | Ganesh |
| :--- | --: | --: | --: | --: |
| One color | 0.0117 | 0.0059 | 0.0107 | 0.0107 |
| One color, sRGB numbers | 0.0059 | 0.0059 | 0.0107 | 0.0107 |
| Two colors, linear light | 0.0117 | 0.0059 | 0.0107 | 0.0105 |
| Two colors, sRGB | 0.0124 | 0.0059 | 0.0125 | 0.0105 |
| Radial, 8 stops | 0.0137 | 0.0059 | 0.0155 | 0.0108 |
| Sweep, 8 stops | 0.0143 | 0.0085 | 0.0180 | 0.0110 |
| Linear, 256 stops | 0.0130 | 0.0155 | 0.0134 | 0.0236 |
| Image, enlarged 3 times | 0.0118 | 0.0059 | 0.0108 | 0.0108 |
| Image, with its own size | 0.0118 | 0.0059 | 0.0229 | 0.0101 |
| Image, reduced to 2/3 | 0.0164 | 0.0219 | 0.0527 | 0.0092 |

- **The RTX 4070 blends into a target with sRGB at half speed.** One color takes 0.0117 ns there, and gradients and images take hardly longer. So the price is linear light, as [the docs say](../../site/docs/vulkan.md), and not our shader.
- **The RX 7600 XT reads images slowly,** and only when it reads many pixels of them. [What was measured](#images-on-the-rx-7600-xt).

**The scenes.** The sum of the processor and the GPU for a still frame, in ms, and the fastest of the three Skia renderers:

| Scene | RTX 4070, ours | Skia | RX 7600 XT, ours | Skia |
| :--- | --: | --: | --: | --: |
| Dashboard | 0.20 | 0.84 | 0.25 | 1.24 |
| Icons | 0.28 | 2.58 | 0.35 | 3.04 |
| Map | 0.48 | 2.73 | 0.70 | 3.24 |
| Moving shapes | 0.62 | 6.24 | 0.85 | 7.89 |
| Page | 0.15 | 0.38 | 0.22 | 0.55 |
| Small groups | 0.32 | 7.89 | 0.43 | 11.69 |
| Blended cards | 1.30 | 5.34 | 1.32 | 7.35 |
| Soft icons | 0.92 | 55.26 | 1.10 | 80.43 |
| Web tables | 0.22 | 1.29 | 0.33 | 1.46 |
| Web feed | 0.33 | 0.36 | 0.53 | 0.42 |
| Web animations | 0.50 | 0.50 | 0.90 | 0.68 |
| Slanted blur | 1.90 | 1.76 | 3.31 | 2.67 |
| Shadows | 0.47 | 0.26 | 0.70 | 0.43 |
| Nested layers | 0.78 | 0.36 | 0.85 | 0.52 |

- **`Small groups`, `Blended cards`, `Soft icons`, `Web animations` and `Fading rows` count for nothing here.** Skia did not get the bounds of its layers, which made it up to 30 times slower on the Mac. The benchmark gives them now, and [the third run](#the-third-run) has the five again.
- Of 24 scenes with nothing changed, ours take less time in 21 on the RTX 4070 and in 17 on the RX 7600 XT. `Seamless map` counts among them, although Skia draws it with seams.
- `Slanted blur`, `Shadows` and `Nested layers` are slower on both. Their time is in the GPU.
- The first frame of a page with images takes longer than with Skia: `Web shop` 1.51 ms against 0.56 ms on the RTX 4070. Skia has its images in the GPU before the clock starts, and we copy them in this frame.
- Without a GPU, 15 of the 18 other scenes are faster than SkiaSharp with one thread. `Shadows`, `Blurred window` and `Seamless map` are not.

**What the run had to confirm**

| What | Result |
| :--- | :--- |
| Failures of the first run in `SharedEdge_StaysTheSame`, `TilesOfTheAtlas_HaveTheCoverageOfTheirEdges`, `Pictures_AreTheSameAsInAFloatTarget`, `Area_IsAsInACompleteFrame`, `Render_DrawsThePixelsOfABitmap`, `RenderToBitmap_IsTheBitmapOfTheCpu`, `ManyLayersThatAreAlmostTransparent` and `TargetsWithFewBits_HaveAPatternAgainstBands` | All pass |
| `Images_HaveTheirColors` and `NineParts_HaveTheirColors` on the RTX 4070 | They still fail. The shares of its sampler are off by at most 0.5 of 1/256, so these are not the reason |
| Light scenes | The clock was steady, and the ranges are narrow |
| The least for a target with sRGB numbers | 0.0059 ns on the RTX 4070, the same as one color of Skia, and as one color of ours |
| `Small groups` and `Blurred window` | They did not become slower |
| What other programs used of the GPU | The file names them: nothing else than Windows itself, with 6.4 % on the RTX 4070 that shows the desktop |
| 55 failures on the small Radeon in the processor, and its numbers | Not run yet |

**What failed.** 29 tests of the renderer: 19 on the RTX 4070 and 10 on the RX 7600 XT. All other projects pass. 22 were repaired on the Mac, and a run on Windows with `340aabe4` confirmed all of them:

| Why | What changed |
| :--- | :--- |
| A small number beside a huge one was lost, or another pipeline gave another last bit: the compiler may calculate in another order than the shader says. In a table of a curve and in a gain map, this showed wrong pictures, also without a GPU | The two products of a mix are separate, equal colors stay exactly equal, and `precise` keeps the order |
| Six on the RX 7600 XT differed by one step between a part and the complete frame. We think that its blend unit leaves out what is below when less than half a step of it stays. The public code of AMD's driver has such a rule for 8 and 10 bits without sRGB. Nobody has seen it on this card yet | The shader decides it, the same for each GPU: `SourceOver.glsl` |
| For a number exactly between two steps, such as 127.5, Vulkan lets a GPU store either of both | The tests allow both, only for a GPU and only there |
| The RTX 4070 reads sRGB with a table that is a bit coarse | The tests take what the same GPU reads from a texture |

That run found more, and `69f321ca` from the Windows computer repairs it:

| Why | What changed |
| :--- | :--- |
| Both cards divide by multiplying with a rounded reciprocal. A sample exactly on a circle was lost, and a hard stop of a sweep gradient changed its color along one ray | `CorrectQuotient` in `Rounding.glsl` corrects the quotient with what is left of the division. With a reciprocal that is up to 3 units in the last place off, it is the exact quotient for all pairs of half pixels up to 2,048, and for all but 26 of 20 million random pairs. The tests of the sweep pass on both cards |
| The texture unit of the RTX 4070 loses the light of a pixel with a small share, up to 0.0080 | On a GPU of NVIDIA, the shader reads the four pixels and mixes them (`VulkanRenderer.FiltersInShader`). In `69f321ca` it did so on each GPU, for some of the images |
| The RTX 4070 stores 4.529 steps as 4, which Vulkan allows | The test takes what the same GPU stores for a plain gray |

**What a texture unit loses.** The largest error of a mix of four pixels in linear light, with `sampler`:

| Pixels | RTX 4070 | RX 7600 XT | M4 Pro |
| :--- | --: | --: | --: |
| Bytes in sRGB | 0.0080 | 0.0005 | 0.0001 |
| Bytes with light | 0.0010 | 0.0000 | 0.0001 |
| Half floats | 0.0012 | 0.0004 | 0.0003 |

- **Only NVIDIA mixes in the shader.** On the RTX 4070, this takes 8 to 30 % more time for a pixel of an image that is reduced or enlarged. On the RX 7600 XT, it would take up to 32 % more for one that is enlarged 3 times, and on the M4 Pro twice as long for 5 times.
- **It repairs three of the four tests that were open on the RTX 4070:** `RandomImages_LookTheSame` (2) and `AtExactHalves_OneLevelIsAsGoodAsTwo`. They pass there with `5f237478`.
- **The fourth had another reason.** In `Image_IsTheSameWithoutAGpu`, half a step of 255 of a white ground stays below a dark color. In a target with bytes in sRGB, the RTX 4070 leaves such a rest out when it blends: at 0.55 of a step too, but not at 0.9. The RX 7600 XT keeps it at 0.25. The test now compares floats. The renderer itself leaves out less than half a step in a target with sRGB numbers, the same on each GPU.

**What the exact order costs.** The first repair made a frame of `Shadows` 58 % slower on an M4 Pro, and none of the five scenes that we count showed it. A change of a shader is now measured with all paints and all scenes. Only the calculations that decide something still keep their order, and a product and a sum that belong together are one `fma`. The time of the GPU for a frame that stays the same, against the renderer before the repair:

| What | Change |
| :--- | :--- |
| One color | None in linear light, −1 % in encoded sRGB |
| Gradients | −4 to −25 %. Each large rectangle has a pipeline for its kind of gradient |
| Sweep gradients | None. Two points on one ray must be on the same side of a stop, so the quotient is exact. The division of the GPU cost 10 %, and the corrected reciprocal nothing |
| Images | −17 to 0 % |
| `Shadows` | None |
| `Cut pictures`, `Seamless map` | −4 to −5 % |
| Three of the four `Mixed` scenes, `Web shop`, `Web feed`, `Soft icons` | +3 to +7 %, and up to +9 % when all of it changes: for the exact edge of a circle, the exact scale of a smaller level and a mix that keeps equal colors equal |

These did not help, and are not in the code: a branch around the correction of almost opaque colors, a reciprocal in place of a quotient without a correction (it moves a stop, and loses a sample on the edge of a circle), and bits from the processor that say when the scale of a level is a power of two (0.5 % at most in the `Mixed` scenes without depth).

- [x] The 29 tests are repaired, and pass on the RTX 4070 and the RX 7600 XT. With `cab9e5d9`, 2,564 of 2,565 tests of the renderer pass on each.
- [x] `TwelveChangingPictureImages_150Frames_AllocatesNothingAndKeepsLayerTargets` is the one that failed on both, because the computer had hardly any free memory and a collection came in between. With enough memory, it passes on both.
- [ ] Images on the RX 7600 XT: the reason is found, and repaired if it is ours.
- [ ] The tests and the numbers of the small Radeon.

#### Images on the RX 7600 XT

Photos with their own size over each other, with alpha 0.5. Each further layer takes 0.020 to 0.027 ns for each pixel with our renderer, and at most 0.010 with Skia Ganesh. The first layer takes as long with both. It looks as if the hardware draws the layers of Skia tile by tile, with the image in its cache, and reads the image from the memory again for each of ours. What in our draws prevents it is open.

| Not the reason | How we know |
| :--- | :--- |
| The usage flags and formats of our textures | A texture that can only be read is as slow |
| One draw for all layers | A draw for each layer takes the same time |
| The depth | Without one, the time is the same |

In a target of 768 × 512 pixels, where all fits into the cache of 32 MiB, a layer of a photo takes only 0.010 to 0.014 ns. A frame with a single layer of images takes about as long as with Skia.

### The third run

Commit `5f237478`, on 30 December 2026, with the same computer and drivers. All 2,586 tests of the renderer pass on each card. [The benchmark page](../../site/docs/benchmarks.md) has all scenes, and the branch [`benchmark-reports`](https://github.com/XenoAtom/XenoAtom.Drawing/tree/benchmark-reports) the full reports.

| Against | RTX 4070, still frame | RX 7600 XT, still frame | RTX 4070, all changes | RX 7600 XT, all changes |
| :--- | --: | --: | --: | --: |
| The fastest Skia: faster in | 19 of 23 | 18 of 23 | 20 of 23 | 19 of 23 |
| The fastest Skia: median | 2.13 times | 1.77 times | 1.50 times | 1.46 times |
| Skia Graphite, exact edges: faster in | 21 of 23 | 21 of 23 | 21 of 23 | 22 of 23 |
| Skia Graphite, exact edges: median | 5.35 times | 4.84 times | 4.35 times | 3.71 times |

- **Against the second run,** a still frame takes 5 % less time on the processor with the RTX 4070 and 12 % less with the RX 7600 XT, and 3 % less on both GPUs. These are geometric means of the 19 scenes that both runs have.
- **`Shadows` has fewer draw calls:** 0.185 → 0.032 ms of the processor with the RTX 4070, and 0.195 → 0.059 ms with the RX 7600 XT. Against Skia, it went from 0.55 to 0.88 times and from 0.61 to 0.83 times.
- **The five scenes with fair layers:** `Fading rows`, `Small groups`, `Blended cards` and `Soft icons` are 1.27 to 14.89 times as fast as the fastest Skia.
- **Slower than the fastest Skia** in a still frame on both: `Nested layers` (0.45 and 0.61 times), `Web animations` (0.88 and 0.76), `Shadows` (0.88 and 0.83) and `Slanted blur` (0.93 and 0.82). On the RX 7600 XT also `Web feed` (0.84). With exact edges, Skia is only faster for `Nested layers` and `Shadows`.
- **The first frame of a page with images** still takes longer than with Skia, which has its images in the GPU before: `Web shop` 1.86 against 0.66 ms on the RTX 4070, and 3.66 against 0.97 ms on the RX 7600 XT.
- **Without a GPU,** 18 of 23 scenes are faster than SkiaSharp with one thread, and all with 16. `Shadows`, `Soft icons`, `Blended cards` and `Blurred window` are slower with one thread, and `Seamless map` takes the same time.
- **Another program built and tested on the computer during a part of the run.** What it disturbed was measured again.

### The last run on the Mac

Commit `010a7ced`, on 29 December 2026, with an Apple M4 Pro. Other programs used 0.5 cores and 0.2 % of the GPU. [The benchmark page](../../site/docs/benchmarks.md) has all scenes, and the branch [`benchmark-reports`](https://github.com/XenoAtom/XenoAtom.Drawing/tree/benchmark-reports) the full reports.

| Against | Faster, still frame | Median | Faster, all changes | Median |
| :--- | --: | --: | --: | --: |
| The fastest Skia | 15 of 23 | 1.62 times | 13 of 23 | 1.14 times |
| Skia Graphite, exact edges | 19 of 23 | 2.36 times | 20 of 23 | 2.79 times |
| SkiaSharp without a GPU, one thread | 10 of 23 | | 11 of 23 | |
| SkiaSharp without a GPU, ours with 14 threads | 23 of 23 | | 23 of 23 | |

- **Against the run of 27 December,** our scenes take 6 % less time on the GPU and 13 % less on the processor, as geometric means.
- **`Blended cards` is 1.79 times as fast as Skia,** after 0.46 times, because its cards share their passes. `Shadows` went from 0.45 to 0.57 times.
- **The first frame takes a little longer** on the processor for `Page` (0.57 → 0.64 ms) and `Small groups` (0.17 → 0.20 ms).
- **Slower than the fastest Skia** in a still frame: `Slanted blur` (0.37 times), `Web animations` (0.54), `Shadows` (0.57), `Web feed` (0.70), `Web shop` (0.78), `Nested layers` (0.85), `Blurred window` (0.88) and `Web game` (0.92). With exact edges, Skia is only faster for `Shadows`, `Web animations`, `Nested layers` and `Web feed`.

## The paints in the shader

About 250 variants of the fragment shader drew transparent layers over 3072 × 2048 pixels on an Apple M4 Pro, all in turns, with the steady clock of `gpu Layers`. The blocks of a variant differ by at most 0.0001 ns. The numbers are ns for each pixel of a further layer.

**Two colors in Oklab, taken apart:**

| Step | ns | Saves |
| :--- | --: | --: |
| The renderer before the study | 0.0430 | |
| All pixels of the draw call have the same paint | 0.0317 | 0.0113 |
| The kind of the paint and its flags are known in the pipeline | 0.0218 | 0.0099 |
| A polynomial in place of Oklab and the division by the alpha | 0.0170 | 0.0048 |
| The size of a step of the pattern is a polynomial too (this one also has an opacity) | 0.0155 | 0.0015 |
| The least that is possible | 0.0075 | |

So the largest part was no formula. For each pixel, the shader read its paint again and decided again what kind of paint it is.

**What the new shader gives.** Ganesh has its own pattern against bands here, because ours has one too. It adds 0.0035 ns to each gradient. The goal is 1.5 times Ganesh:

| Large area | Before | New, all known | New, two pipelines | Ganesh |
| :--- | --: | --: | --: | --: |
| Two colors | 0.0430 | 0.0155 | 0.0180 | 0.0108 |
| 8 stops | 0.0555 | 0.0228 | 0.0255 | 0.0145 |
| Radial, 8 stops | 0.0713 | 0.0236 | 0.0271 | 0.0172 |
| Sweep, 8 stops | 0.0718 | 0.0258 | 0.0297 | 0.0224 |
| Image with its own size | 0.0450 | 0.0123 | 0.0128 | 0.0094 |
| Image enlarged 3 times | 0.0555 | 0.0110 | 0.0127 | 0.0095 |
| Image reduced to 2/3 | 0.0767 | 0.0096 to 0.0131 | 0.0163 | 0.0083 |

*Two pipelines* means that a pipeline only knows whether a gradient has one piece or several, and the paint says the rest. For images it is one pipeline. Small shapes take 0.031 to 0.036 with the pieces, and images 0.022 to 0.049 with the sampler.

### The pushed color in the renderer

The first step is in the renderer: a large area pushes the color of its draw. Same Mac, ns for each pixel of a further transparent layer, both versions in one turn:

| Layer | Before | Pushed color | Less |
| :--- | --: | --: | --: |
| One color | 0.0082 | 0.0073 | 11 % |
| Two colors, linear light | 0.0411 | 0.0322 | 22 % |
| Two colors, Oklab | 0.0444 | 0.0358 | 19 % |
| Two colors, sRGB | 0.0474 | 0.0388 | 18 % |
| 8 stops | 0.0566 | 0.0511 | 10 % |
| 256 stops | 0.0766 | 0.0712 | 7 % |
| Radial, 8 stops | 0.0724 | 0.0657 | 9 % |
| Sweep, 8 stops | 0.0729 | 0.0667 | 9 % |
| Image with its own size | 0.0439 | 0.0303 | 31 % |
| Image enlarged 3 times | 0.0559 | 0.0325 | 42 % |
| Image reduced to 2/3 | 0.0784 | 0.0405 | 48 % |

A frame with 100 large areas takes 21 to 23 % less time of the GPU and 0.5 % more instructions, about 200 for each area. `Nested layers` takes 15 to 17 % less. `Dashboard`, `List`, `Icons`, `Map` and `Moving shapes` have no large area and do not change. If only a caret or a button is drawn again on a dimmed window, the time of the GPU stays the same. The processor needs 2 % more instructions for the button, because the dimmed part has its own draw call.

**The study had promised more for images**, 0.0240 in place of 0.0405 for the reduced one. Its shader had only what one image needs. The one of the renderer can also draw gradients and the nine parts of an image, and this code costs time even when it does not run. The nine parts even cost the whole gain at first: the index of a part was in the same variable as the index of any image, so the compiler of the GPU no longer knew that all pixels read the same record. With a variable of its own, it knows. Since then, the study measures the shader files of the renderer. In the renderer, their gradients and images still take 0.002 to 0.005 ns more than in the study, and the reason is not known.

### The pieces in the renderer

The second step: the shaders draw the pieces, and each large area has the pipeline for its own paint. Before, the whole pass decided this. Same Mac, ns for each pixel of a further transparent layer, all four in one turn. *Shapes* are the pipelines that can draw every shape:

| Layer | Area, before | Area, pieces | Shapes, before | Shapes, pieces |
| :--- | --: | --: | --: | --: |
| One color | 0.0073 | 0.0073 | 0.0109 | 0.0108 |
| Two colors, linear light | 0.0322 | 0.0253 | 0.0404 | 0.0349 |
| Two colors, Oklab | 0.0359 | 0.0253 | 0.0437 | 0.0349 |
| Two colors, sRGB | 0.0388 | 0.0382 | 0.0462 | 0.0430 |
| 2 stops | 0.0423 | 0.0232 | 0.0476 | 0.0328 |
| 8 stops | 0.0511 | 0.0337 | 0.0563 | 0.0405 |
| 256 stops | 0.0712 | 0.0398 | 0.0762 | 0.0445 |
| Radial, 8 stops | 0.0658 | 0.0390 | 0.0722 | 0.0456 |
| Sweep, 8 stops | 0.0668 | 0.0429 | 0.0718 | 0.0493 |
| Two circles, 8 stops | 0.0278 | 0.0250 | 0.0330 | 0.0307 |
| Image with its own size | 0.0304 | 0.0301 | 0.0466 | 0.0459 |
| Image enlarged 3 times | 0.0325 | 0.0339 | 0.0577 | 0.0572 |
| Image reduced to 2/3 | 0.0406 | 0.0422 | 0.0801 | 0.0790 |

- **A pipeline for large areas** takes 11 to 29 % less time than the one for shapes with a gradient, and 34 to 47 % less with an image. The one for a color took 32 % less on this Mac, and is [gone](#large-areas-of-one-color).
- **Two colors in sRGB gain little.** In linear light, red to blue needs 10 pieces this way, and more than 8 are searched in a table. In Oklab or linear light it is one piece.
- **The study had promised 0.0180 to 0.0297 for the gradients.** Its shader had no gradients between two different circles, and the size of a step was a polynomial there.
- **13 of 18 scenes have the same pixels as before.** In the others, up to 1.9 % of the pixels differ, nearly all by one step of 255, because the size of a step has another formula. In the three of them that were checked, the mean of a block of 8 × 8 pixels changes by less than 0.1 steps.

### What is rare in the renderer

The third step: [`GpuPaint.IsRare`](../../src/XenoAtom.Drawing/Rendering/GpuPaint.cs) says which paints are rare: gradients that repeat or reflect, or lie between two different circles, and images with tiles, nine parts, a cubic filter, or numbers beyond those of a color. A kind that this method does not know is rare too, so a new one cannot get a shader that draws it wrong. The other shaders do not have this code. Same Mac, ns for each pixel of a further transparent layer, all four in one turn:

| Layer | Area, before | Area, now | Shapes, before | Shapes, now |
| :--- | --: | --: | --: | --: |
| One color | 0.0073 | 0.0073 | 0.0108 | 0.0108 |
| Two colors, linear light | 0.0253 | 0.0227 | 0.0349 | 0.0336 |
| Two colors, Oklab | 0.0253 | 0.0228 | 0.0352 | 0.0338 |
| Two colors, sRGB | 0.0382 | 0.0339 | 0.0431 | 0.0411 |
| 2 stops | 0.0232 | 0.0206 | 0.0328 | 0.0317 |
| 8 stops | 0.0338 | 0.0297 | 0.0405 | 0.0390 |
| 256 stops | 0.0398 | 0.0356 | 0.0446 | 0.0427 |
| Radial, 8 stops | 0.0390 | 0.0350 | 0.0472 | 0.0443 |
| Sweep, 8 stops | 0.0429 | 0.0371 | 0.0495 | 0.0464 |
| Two circles, 8 stops (rare) | 0.0250 | 0.0242 | 0.0308 | 0.0330 |
| Image with its own size | 0.0301 | 0.0169 | 0.0463 | 0.0336 |
| Image enlarged 3 times | 0.0339 | 0.0195 | 0.0657 | 0.0485 |
| Image reduced to 2/3 | 0.0423 | 0.0252 | 0.0947 | 0.0781 |

- **Large areas have five pipelines:** one piece, several pieces, an image, a finished layer, and all paints. An area only takes the last one if its own paint is rare.
- **Small shapes share the pipeline of their pass,** and the rare ones have [draw calls of their own](#runs-of-rare-shapes). A shape is also rare in a clip that is a path or hides its inside, because the shader for that reads the tiles of the clip. In the shader for all paints, a gradient takes about 10 % longer, and an image 40 %.
- **The pipeline knows what the numbers of its target are,** linear light or sRGB.
- **Frames:** with many images or gradients, they take 10 to 18 % less time of the GPU and up to 1.1 % more instructions, and `Nested layers` takes 8 % less. The other scenes, `Seamless map` too, stay the same within 1 %. No pixel of 23 scenes has changed.
- **The first frame of a new process** takes 56 ms with an image, before 72 ms, with NativeAOT and without saved pipelines. The process then needs 270 MB, before 276 MB. With colors and gradients, it stays at 40 and 44 ms. With a rare image it takes 78 ms, before 71 ms. These are the medians of 11 starts, after an earlier process had used the same shaders.

#### Large areas of one color

They had a pipeline of their own too, and now they are drawn with the other shapes. On the three GPUs of the Windows computer, this is what their own draw call saved the GPU, and what it cost the processor, in µs for each area:

| Area | RTX 4070 | Radeon in the Ryzen 9 9950X | RX 7600 XT |
| :--- | --: | --: | --: |
| 1024 × 1024, GPU | 0.03 | 0.32 | 0.21 |
| 1024 × 1024, processor | 0.14 | 0.41 | 0.35 |
| 2048 × 2048, GPU | 0.14 | 4.55 more | 0.60 |
| 2048 × 2048, processor | 0.19 | 0.41 | 0.40 |

Only the RX 7600 XT saved more than it cost, with the larger ones. The Mac saved 3.7 µs for each million pixels. With this pipeline, a constant went that was only there because Lavapipe for x64 draws a pass with nothing but plain colors in a fast way, and took another push constant for the color. All tests pass there without it.

#### Runs of rare shapes

With the steps so far, one repeated image or one clip by a path gave the shader for all paints to every small shape of its frame. Now a rare shape ends the run of common ones before it, and the next common one starts another. The order of drawing stays, so each run is a draw call. Times of the GPU for a frame in ms, on the same Mac:

| Frame | Before | Now | |
| :--- | --: | --: | --: |
| 240 images, and one clip by a path | 3.29 | 2.75 | -17 % |
| 240 images, and one repeated image | 3.37 | 2.82 | -16 % |
| 240 images and gradients, and one clip by a path | 3.00 | 2.67 | -11 % |
| 240 images and gradients, and one repeated image | 3.08 | 2.75 | -11 % |
| Only repeated images | 1.60 | 1.60 | |
| `Cut pictures`, with 160 small clips by a path | 0.83 | 0.83 | |
| A page with text, 12 photos, one clip by a path and repeated stripes | 0.42 | 0.42 | |

- **A change of the pipeline** takes about 0.2 µs of the GPU and 1 µs of the processor. So a run of common shapes between two rare ones only pays with many pixels: about 500 × 500 of images, 900 × 900 of gradients, and never of a color.
- **Two limits follow from that,** both in [`InstanceRuns`](../../src/XenoAtom.Drawing.Vulkan/InstanceRuns.cs). Up to 16 groups of rare shapes in a frame, each one has its draw calls: together they take less than 0.05 ms, and the shader of a shape does not depend on the area that is drawn. With more groups, common shapes between two rare ones need 512 × 512 pixels, or they are drawn with these. Then a part of a frame can draw a shape with another shader than the whole frame.
- **The page gains nothing here,** probably because most of its pixels are text and plain color, which gain the least from the faster shader. But it needs 10 changes of the pipeline, 0.17 million instructions more (15 %), and up to 10 µs of the processor. Nothing that a frame already knows tells this case apart, because a draw does not know its size. So the rule stays simple until there are numbers from NVIDIA and AMD.
- **In a clip,** the parts of a shape that the clip does not cut are common if the clip has at least 512 × 512 pixels, such as a card with a photo. In a small one, they stay with the rare parts: `Cut pictures` took 0.4 ms more of the processor when every shape was divided.
- **What it costs the others:** nothing that shows. In still frames, `Dashboard`, `Moving shapes`, `Map`, `Board` and `Icons` need at most 0.1 % more instructions, counted without the profile of the JIT. In changed frames the count differs by up to 4 % between two runs of the same code, so it only shows that nothing large was added. The times of the GPU are the same, also for `Nested layers` and `Seamless map`, and 30 pictures have the same pixels. A frame with a rare paint looks at each of its draws once.
- **A seamless layer** still has one pipeline, because a pixel there looks at all shapes at once. It takes the one for all paints only if this layer has a rare shape.
- **A pipeline of its own for clips by a path** would come on top of this. It is not needed: what the clip does not cut has the fast shader already.

#### How many draw calls a frame has

Counted on 2026-12-28 for a still frame of each scene with a depth. With the change below, 15 of 28 scenes have 1 to 3 calls, such as `Map` with 55,064 instances in 2. The web pages have 14 to 45. `Blended cards` had 218 in 73 passes, because its modes read what is below them. Since cards beside each other share their passes, it has 149 in 4 passes, and all other scenes have the same calls as before.

`Shadows` and `Soft icons` had many more than they need. The rule for small shapes between two rare ones did not count for shadows and layers with a filter (`BlendWay.Effect`), so they took turns with the shapes between them. Now it counts for them too, with the same limits: more than 16 effects in a pass, and fewer than 512 × 512 pixels between two. Times in ms on the Apple M4 Pro, for a still frame with a depth. The ones of the processor are the median of 1,000 frames, and the ones of the GPU the median of 3 runs in turns:

| Scene | Calls | Processor | GPU | GPU, no depth |
| :--- | --: | --: | --: | --: |
| `Shadows` | 195 → 3 | 0.271 → 0.097 | 0.817 → 0.792 | 1.645 → 1.657 |
| `Soft icons` | 406 → 8 | 0.877 → 0.506 | 0.569 → 0.489 | 0.566 → 0.490 |

- **All other scenes** have as many calls as before. The GPU takes the same time for `Dashboard`, `Blurred window`, `Web shop` and `Web feed`.
- **`Shadows` is still slower than Skia,** which takes 0.23 to 0.25 ms for the whole frame. Our time is in the GPU, for the exact edges.
- **On Windows,** `Shadows` takes 70 to 83 % less time of the processor than in the run before the change ([the third run](#the-third-run)).

#### Clips with a shape

A rounded rectangle or an ellipse as a clip is a formula in the shader. Every small shape paid for this code, also in a frame without such a clip. Now only the shapes in these clips have a pipeline with it. They have draw calls of their own, with the runs of the rare shapes. Times of the GPU for a still frame in ms, on the same Mac:

| Scene | Before | Now | |
| :--- | --: | --: | --: |
| `Map` | 0.694 | 0.606 | -13 % |
| `Icons` | 0.306 | 0.285 | -7 % |
| `Moving shapes` | 0.470 | 0.445 | -5 % |
| `Dashboard` | 0.327 | 0.311 | -5 % |
| `Board` | 0.323 | 0.308 | -4 % |
| `Page` | 0.292 | 0.282 | -3 % |
| `List`, which lies in a rounded clip as a whole | 0.293 | 0.294 | |

- **GPUs of AMD should gain more.** For them, the compiler of Mesa makes 1,000 instructions and 40 registers from the shader without clips, and 4,481 instructions and 96 registers with them. So 24 groups of pixels fit on the GPU at once, and not 10. This was only compiled, and not measured.
- **Draw calls:** a still frame of these scenes has as many as before. When everything changes, `List` has 4 changes of the pipeline in place of 2, and the others have no more than before.
- **Up to 16 groups** of rare shapes and shapes in clips are divided, as above. With more of them, all common shapes take the pipeline with the clips, as before.
- **Instructions:** the renderer looks once more at the draws of a frame with such a clip. A still frame of `Dashboard` takes about 0.1 % more instructions than before the three changes here, and `Moving shapes`, `Map`, `Icons` and `Board` take a little less. `List` takes 2.4 to 3 % more, which are about 40,000. To skip all draws in the same clip at once still left 1.6 %, so the code stays without it.
- **The start:** a new `VulkanRenderer` takes 6 ms, as before. The first frame of a new process takes about 10 ms less if it has only colors, gradients or images. With a rounded clip it takes 65 ms in place of 47, because the shader for clips also knows gradients and images, and the process has 8 MB more.
- **A seamless layer** keeps this code in all its shaders.

**What stays above 1.5 times Ganesh,** in the study, with large areas:

| Large area | Times Ganesh | Without our pattern |
| :--- | --: | --: |
| Two colors | 1.97 | 1.38 |
| Two colors, sRGB | 3.00 | 2.45 |
| 8 stops | 1.94 | 1.54 |
| Radial, 8 stops | 1.95 | 1.38 |
| Sweep, 8 stops | 1.59 | 1.15 |
| Image with its own size | 1.71 | |
| Image enlarged 3 times | 1.99 | |
| Image reduced to 2/3 | 2.94 | |

For gradients the reason is our pattern against bands, and this is accepted. Two colors in sRGB also need up to 10 pieces in linear light. A reduced image needs two reads, because each level in a shared texture has edges of its own. The shader reads the edges of all images itself. With the sampler there, they would be at 1.56, 1.61 and 2.22.

### A shorter formula for rounded rectangles

When a side is parallel to a side of the pixel, the shader only needs the distance along one axis. It keeps the general formula for the corners and for turned shapes. The inside of a stroke uses the same code as the outside. Quarter turns keep the general formula because they are rare and one more check would cost every shape.

Before clips had a pipeline of their own, this saved no time on the Apple M4 Pro. Now two runs of four pairs each gave these GPU times for a still frame, in ms. The two builds took turns. The change is the middle of the four changes, with their range.

| Scene | Before | Now | Change |
| :--- | --: | --: | --: |
| `Moving shapes`, first run | 0.487 | 0.436 | -10.5 % (-10.9 to -4.1) |
| Second run | 0.482 | 0.455 | -6.8 % (-7.3 to -3.8) |
| `List`, first run | 0.304 | 0.285 | -6.1 % (-7.7 to -5.7) |
| Second run | 0.302 | 0.288 | -5.0 % (-6.3 to -4.6) |

All 29 pictures had the same pixels. The clock was steady, but other programs used 1.4 and 1.6 cores and 8.0 and 8.4 % of the GPU. Only these two scenes were faster in every pair. In `Dashboard`, `Mixed shapes`, `Board`, `Map`, `Icons` and `Cut pictures` the difference went both ways.

### A background as a clear

Many pictures begin with a rectangle that fills the target. [`PictureBackground`](../../src/XenoAtom.Drawing.Vulkan/PictureBackground.cs) finds it, and the render pass clears the target with its color. So no shader runs for these pixels. Times of the GPU for a still frame in ms, on the Apple M4 Pro:

| Scene | Before | Now | |
| :--- | --: | --: | --: |
| `Icons` | 0.333 | 0.306 | -8 % |
| `Page` | 0.321 | 0.298 | -7 % |
| `Editor` | 0.217 | 0.203 | -6 % |
| `Moving shapes` | 0.500 | 0.471 | -6 % |
| `Dashboard` | 0.333 | 0.325 | -2 % |
| `Map` | 0.708 | 0.692 | -2 % |

- **`List`, `Board`, `Cut pictures` and the web page** stay the same within 2 %. 41 pictures have the same pixels. The five scenes need no more instructions than before.
- **It must be certain:** the first shape of the picture, or of a picture in it, is a rectangle with an opaque color. It covers the whole target, is not turned, and lies in no layer and in no clip that cuts it. In all other cases it stays a shape.
- **Every GPU must give the same number for both ways.** Vulkan lets a GPU round a color to either neighbor, and the clear can round in another way than the shader. The M4 Pro did so for 2 of 1,024 random colors, by one step. So the color has to be a step of the target, or at most 1/64 of a step beside it. Colors in bytes in a target with 8 bits always are. Most others stay a rectangle, for example with 10 bits.

### The design

- **A large area has a draw call of its own**, so it pushes the color of its draw (16 bytes): a color, or the index and the opacity of a paint. This is as fast as a push of the whole paint, or as a uniform buffer.
- **A gradient becomes pieces**, in which each number of the target is a polynomial of degree 3 of the place. The processor computes them once, for both renderers, and the gradient keeps them. Most gradients need one piece between two stops, the others 2 to 7 on average, and at most 64. The error is at most an eighth of a step of 10 bits, as the number that the target stores.
- **The search:** none for one piece, 8 comparisons for up to 8 pieces, and above that a table with 256 cells and a search inside of one cell.
- **The pattern against bands** keeps its numbers, with a shorter formula. The size of a step comes from the color itself, with a square root and a line, and is less than 2 % wrong.
- **Images** are read with the sampler. Their place is rounded to 1/256 of a pixel first, so that it does not matter where they lie in a texture. An image in a shared texture needs two reads if it is reduced, because each level has edges of its own.
- **The place always comes from the pixel**, never from the corners of the area. So a part of a frame has the same pixels as the whole one.

### What we did not take

- **The whole paint as push constants:** it does not fit into the 128 bytes that Vulkan guarantees, and is not faster than its index.
- **A place that the GPU interpolates between the corners:** it depends on the area that is drawn, and saves little.
- **A ramp of colors in a texture:** 0.0156 with the pattern, so it is not faster, and it needs a cache and is not exact at hard changes.
- **A polynomial of degree 2 in each piece for the size of the step:** it saves another 0.0015 ns. But it was up to 3.5 times too large where a color is cut off, it does not know the opacity of the draw, and a piece had 112 bytes in place of 64.
- **Numbers with 16 bits, optimized SPIR-V, textures that no shader writes:** no difference.
- **A linear function for the size of the step:** in Oklab, 18 % of the places would have a pattern that is more than 25 % wrong.
- **The paint from the vertex shader, for small shapes:** a gradient takes 5 to 14 % longer than now, and an image with its own size 21 %.
- **The sampler at the edges of images:** 4 to 7 % less time for frames with small images, and 17 % for a large reduced one. But then the sampler also reads what is beside the image in its texture, and it depends on the driver how much of that gets in. The place was kept inside by 2⁻²² of the size of the texture. The Mac rounds a place to 1/256 of a pixel, so nothing was seen there. Lavapipe does not round: 1/4096 of the neighbor got in, an image looked different at another place of its texture, and NaN beside an image made its pixel NaN. The last one would also happen with a share of 0. That nothing beside an image has a share in it is a promise, so the shader reads the edges itself.
- **Repeated images in the shader for common images:** 2 to 5 % more time for frames with plain images. What is common does not pay for what is rare.
- **A pipeline for each kind of gradient:** 0.002 to 0.004 ns. This can come later, if it matters on another GPU.

### Decisions

- Gradients are compared with Ganesh and its pattern. The report shows both columns, and says which one a factor uses.
- The pushed color goes to `main` first, as a change of its own. The rest of the shaders follows after plan 8.
- Large areas with a gradient have two pipelines, for one piece and for several, and no more.
- The gradient keeps its pieces. They are made when they are first needed, also by several threads, and separately for linear light and for the numbers of sRGB. Their memory is limited.
- A program that makes its gradients again in each frame mostly uses the same colors again. So a new gradient first looks for its stops in a small cache of the renderer. For 1,000 new gradients of two stops, the pieces then add 0.015 ms to a frame. With other colors in every frame, they add 0.138 ms in linear light, and 1.83 ms with the numbers of sRGB. This slow case needs three things at once: a target with the numbers of sRGB, a gradient that mixes in Oklab or linear light, and new colors in every frame.
- A part of a frame chooses the same pipeline as the whole frame, also when the part cuts an area below the limit. Two shaders can round differently on another GPU.
- NVIDIA and AMD are measured by the user, with the pushed color and a uniform buffer as two rows of the study.

## Many small paths

`Icons` draws 5,000 small paths that can all be seen. The cycles of a frame in which nothing changed, against the version before the clips by a path (`36687b0`), on an Apple M4 Pro. Each number is the mean over the four places that the stack can have in a cache line, of 3 or 4 processes. Today was measured in two runs:

| `Icons` | With a profile | Without a profile |
| :--- | ---: | ---: |
| Before the loop skipped what cannot be seen (`5b30ffb`) | +0.9 % | +0.9 % |
| After it (`a83041c`) | +19.4 % | +15.6 % |
| Today (`d844ada`) | +6.1 %, +8.0 % | +20.6 %, +21.7 % |
| Today, the slowest place of the stack against the fastest, in one process | 24 to 27 % | 1 to 2 % |

- **Skipping stays.** Each path is first asked whether it can be seen. A map that is mostly outside of the window needs 13 to 17 % fewer instructions with it. In `Icons`, it saves nothing. The same commit (`facd60f`) also arranged the loop anew, so its share cannot be told apart.
- **The place of the stack decides more than most changes.** A folder with a longer name is enough to move it. So `Icons` at one place says nothing about a build. The means over the four places differ by at most 2.3 % between processes of the same build. `FrameBenchmarks` draws its frames at all four places.
- **The time is spent waiting.** The counters of the processor compare the loop just before the first step (`1a962e2`) with today's, which had the smaller `Stroke` of the trial below, without a profile and with one process for each: of 121,000 more cycles, 119,000 are waits for values inside of the core. Wrong branches cost the same as before. The lookup in the tile cache takes 49,000 more, adding the draw 31,000, and the rest is spread over the other methods.
- **A smaller `Stroke` was tried and left out.** With 40 instead of 48 bytes, the frame takes 5 % fewer cycles without a profile, but 9 % more with one. Writing each draw directly into its place in the list, on top of that, gained nothing.
- **x64 is not measured.**

Since the tolerance is 0.1 pixels, a frame of `Icons` where everything changes takes 9 % more instructions and 9 % more time of the GPU (0.591 → 0.646 ms, [plan 2](2026-12-25-drawing-02-paths.md)).

## The tiles after the profile on x64

A profile on the AMD Ryzen 9 9950X shows where the processor waits while it prepares frames for the GPU. It is in the branch `windows-results`: `doc/benchmarks/results/notes.md`, "The work of the processor for the GPU". These changes came out of it. The numbers are instructions and cycles on an Apple M4 Pro with NativeAOT, each against the code before the change. Each is calculated from the medians of three runs:

| Change | Where it helps most |
| :--- | :--- |
| Runs of text that share a place no longer push each other out (`be38e794`) | `Page` scrolled: -57 % and -57 %, `Editor` scrolled: -9 % and -14 % |
| `GpuInstance.CreateTile` is always inlined (`f8730d7e`) | `Map` with new shapes: -1.5 % instructions, and 5 to 7 % less time on x64 |
| One number for each run of large glyphs (`8f7aed9c`) | `Page` turned: -34 % and -48 %, `Editor` turned: -22 % and -35 % |
| Each key knows the next one, and the dictionary only has hash codes (`998ca03d`) | `Icons` scrolled: -13 % and -34 %, `Map` scrolled: -7.5 % and -22 % |
| Random keys for the images of glyphs (`ef6d4993`) | `Page` with new images: -1.1 % instructions |
| The methods that find and add tiles no longer clear their stack | `Page` turned: -2.2 % and -3.9 %, `Icons` scrolled: -1.1 % and -3.2 % |
| New tiles and their work are written in their place in the lists | `Moving shapes`: -1.1 % and -2.1 %, `Icons` with new shapes: -0.7 % and -1.2 % (five pairs) |

- **The gain of the first change is different in each process.** Hash codes decide which runs share a place, and with NativeAOT they are random. In the three runs, `Page` needed 43 to 61 % fewer instructions, and `Editor` 6 to 15 %. After the change, the number is the same in each process.
- **The table that knows the next key has a price** when nothing comes back: up to 0.4 % more instructions, and 5.8 % in `Page` if the atlas has no room. With the JIT, in a single run, these were 0.9 % and 6.7 %.
- **Only the second change is measured on x64.** The others wait for the next run there.
- **The 36 % for `AddGlyph` in `Page` are not those of a real zoom.** That program drew each frame with another scale, and probably never started the atlas again as the renderer does. Without this rule, the atlas is full here too. Then each glyph is made of tiles, `AddGlyph` takes 27 %, and a frame needs 50.6 million instructions. With the rule it needs 14.5 million, and `AddGlyph` takes less than 1.2 %.

## Not in this plan

The GUI, animation, input, layout.
