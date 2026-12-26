---
title: "Drawing 10: ready to use"
status: in-progress
created: 2026-12-25
summary: Partial redraws, a last comparison with Skia, a sample gallery, NativeAOT, complete documentation, and a public API that has been read once as a whole.
---

# Drawing 10: ready to use

Read [the overview](2026-12-25-drawing-00-overview.md) first. It needs all other plans.

## Steps

- [ ] **Partial redraws.** A `RedrawHistory` compares each frame with the one before, and gives the area that an image of the window lacks. `Render` takes this area and only changes its pixels, to those of a full redraw. [Steps and decisions](#partial-redraws).
- [ ] **The last comparison with Skia** over all scenes: CPU time, GPU time, memory, first frame. The numbers go into the readme and the page of the design, with the machine and the versions. What is slower than Skia gets a reason or a fix.
- [ ] **The GPU on Windows.** One command, `gpu`, measures our renderer and Skia, and writes one file ([how to run and read it](../../doc/benchmarks/readme.md)). On Windows and Linux, both draw on the same Vulkan device. On a Mac, our renderer goes through a driver that translates Vulkan to Metal, and Skia uses Metal itself. The first run on Windows says that this translation is not why gradients and images are slower than with Skia: [what it has shown, and what the next run must confirm](#the-gpu-on-windows).
- [x] **Speed without a profile.** NativeAOT has no profile of the JIT, so small methods stayed calls in hot loops: with `DOTNET_TieredPGO=0`, text took 1.8 times as long to flatten and dashes 1.2 to 1.6 times. Paths, tiles and colors now take about as long without a profile and with NativeAOT as before with one: 0.94 and 0.92 times on ARM64 in the geometric mean. A test reads the machine code and finds calls of small methods that come back. Bitmaps, the rows of colors and the codecs were measured too and need nothing. The numbers for ARM64 and x64, what is still slower, and the way to measure are in [plan 2](2026-12-25-drawing-02-paths.md).
- [ ] **The shader as a whole.** When all features are in it, measure once, on the Mac and on Windows, what each of them costs a frame that does not use it: the weight of text (1 to 5 %, plan 6), clips, images and layers. Then arrange the shader anew as a whole, and not for one of them. The reason is the first run [on Windows](#the-gpu-on-windows): transparent gradients and images take up to 5 times as long as with Skia Ganesh on an RTX 4070, and up to 10.6 times on an RX 7600 XT, without any translation to Metal. A pipeline without the code for shapes does not make them faster ([plan 8](2026-12-25-drawing-08-paints.md#the-time-per-pixel)), so the code of the paints comes first.
- [ ] **Many small paths.** `Icons` draws 5,000 small paths that can all be seen. An unchanged frame takes 10 to 16 % longer than before the clips with a profile, and 11 to 12 % without one, with only 3 % more instructions (plan 7). But one program with the same code took 229 µs in one process and 271 µs in the next. So one run says little: compare at least ten processes for each build, and look first at what differs between two processes, such as where the buffers lie in memory. When plan 8 no longer changes the loop, find where the cycles go, on ARM64 and x64. Fix it if the cause is in the source. Since the tolerance is 0.1 pixels, a frame where everything changes takes 9 % more instructions and 9 % more time of the GPU (0.591 → 0.646 ms, [plan 2](2026-12-25-drawing-02-paths.md)).
- [ ] **Memory and start.** Time and memory of a small program until its first frame. Budgets of all caches are documented in one place.
- [ ] **Long run.** Ten minutes of a changing scene: no growth of memory, no validation message, and no allocation in any thread for frames that are drawn without a snapshot. A lost device is reported as one error and can be recovered from.
- [x] **Samples.** `samples/HelloDrawing` is the quick start in one file. `samples/Gallery` shows each feature on a page of its own and draws PNG files without a window. The CI publishes it with NativeAOT on Linux and draws all pages. It has a window on Windows only, because the library for it, `NWindows` 0.1.0, supports no other system. Its frame loop only draws what has changed. On Linux, the CI runs the same loop with a surface that nothing shows, and checks that its frames allocate nothing, once a page has drawn its largest one. Nobody has tried the window itself yet.
- [x] **The SVG test.** A small SVG reader in the test helpers draws 1,311 files of resvg and compares the pictures. 983 agree, 72 differ and have [a line with the reason](../../src/XenoAtom.Drawing.Testing/Svg/Suite/differences.txt), and 256 need something that the reader or the library does not have, mostly other filters. It is not a product. What it changed in the library: an ellipse starts on the right, the lines of a curve are the same from both ends and for each view, their default tolerance is 0.1 pixels, and letter spacing is as in CSS.
- [ ] **The API as a whole.** Read every public name once, across all four packages: same words for same things, no type that only one internal caller needs, no optional parameter that will hurt later. List of changes, then make them before the first release. [What to decide](#questions-for-the-api).
- [ ] **Documentation.** The readme has a picture and a quick start, which is the code of `samples/HelloDrawing`. `XenoAtom.Drawing.Docs.Tests` compiles all code in the readme, in `doc/` and in the examples of the XML docs, and checks the links. A push that changes only the docs runs it in a workflow of its own. Still open: one page for each topic, when all plans are done.
- [ ] **No task is left open.** The tasks that sessions proposed while they built these plans are done, in this repository and in XenoAtom.Interop.
- [ ] **Ready for x64.** The primitives are measured and optimized on an AMD Ryzen 9 9950X ([plan 1](2026-12-25-drawing-01-values.md), [plan 2](2026-12-25-drawing-02-paths.md)). The tiles, `Color.ToOklab`, `Color.Lerp` and the dashes of long paths in a view have changed since, only measured on ARM64. All other numbers in the plans are from an Apple M4 Pro, and the CI only shows that the tests pass on x64. After this plan, the user runs everything on an x64 machine and optimizes there if needed. One command, `all`, runs all benchmarks, and all scenes on each GPU, and writes one file. It finds new benchmarks, scenes and renderers by itself. [One page](../../doc/benchmarks/readme.md) says how to run it, how to read the file, and what to look at first. The tests of the renderer run on the GPU that the variable `XENOATOM_DRAWING_GPU` names. Still open: the numbers of this Mac beside the page, and how long the whole run takes.
- [ ] **First packages.** Version 0.1.0 of all four on nuget.org, published by the tag `0.1.0` through `ci.yml`, which NuGet trusts. Installed and used by a project outside of the repository.

## Questions for the API

- **`ColorMatrix` has no color space of its own.** It takes the numbers that the frame mixes, as [the docs](../../doc/effects.md#other-colors) say. So the same picture has other colors when only `RenderOptions.BlendSpace` changes. The [Filter Effects](https://www.w3.org/TR/filter-effects-1/) of the W3C define theirs in a fixed space: sRGB for the functions of CSS, such as `saturate(0.2)`, and linear light for the filters of SVG, unless a file says otherwise. In the files of resvg, 156 of the 382 with a filter need no more than blur, color matrix, shadow, offset, flood and merge. Up to 19 of these depend on the space, 16 of them because of a matrix. To decide: a property for the space, as gradients have, or the sentence in the docs.
- **The last row of a `ColorMatrix` multiplies the alpha.** In SVG, it gives the new alpha, and each row can read the old one. No file of resvg uses the alpha for a color. Two of them (`feColorMatrix/without-a-type` and `invalid-type`, with the same matrix) subtract the brightness from twice the alpha. We can draw this where a pixel is opaque, but not at smooth edges.

## Partial redraws

- [x] A pixel gets the same number when its coverage comes from edges as when it comes from the atlas. Before, the second frame of a picture could differ from the first by one step. A GPU can still round differently in the two shaders: on Lavapipe, 1 to 12 pixels of 7 million do. So a test compares frames whose tiles all come from the atlas, or it accepts both.
- [x] `RenderOptions.Background`. A frame that draws only an area must replace its pixels, so the renderer needs to know with what.
- [x] `PixelArea`, `RedrawHistory` and the comparison of two pictures, without a renderer.
- [x] `RenderOptions.Area` in the renderer for Vulkan.
- [x] A render pass that only loads and stores the box around the area, with `SetRenderArea` of XenoAtom.Graphics 1.2.0, if this box has at most a quarter of the pixels of the target. In a trial that always did it, a caret and a clock in two corners, or half of the window, took up to 37 % longer.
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

**To be confirmed by the run of the user**

| What | What we expect |
| :--- | :--- |
| `SharedEdge_StaysTheSame` and `TilesOfTheAtlas_HaveTheCoverageOfTheirEdges` failed on the RTX 4070 | They pass with the limits they had. Vulkan lets a GPU store either of the two nearest steps of 8 bits, and this one was up to 0.54 steps off. Our shader now rounds by itself |
| `Pictures_AreTheSameAsInAFloatTarget` failed there | It passes. The GPU rounds the alpha to 8 bits before it mixes, or cuts it to 16 bits, and Vulkan allows both. The test measures this error, writes it into its output, and only allows that much more |
| `Images_HaveTheirColors` and `NineParts_HaveTheirColors` failed there | They pass. The weights between pixels are probably up to 2/256 off, which the conformance tests of Vulkan allow. The test measures this too. If they still fail, the reason is another one |
| Light scenes | The file says that the clock was steady, and their ranges are narrow |
| The column *XenoAtom, sRGB numbers* | On the RTX 4070, the least for such a target takes about as long as one color of Skia. Then ours, times this least, says what our shader costs |
| The small GPU in the processor, with `--adapter 1` | Nothing is known yet. It shows best what our shaders cost on weak hardware |
| What other programs used of the GPU | The file names them. The CI has shown that the counters of Windows are there, but it has no GPU, so no numbers were seen yet |

## Not in this plan

The GUI, animation, input, layout.
