---
title: "Drawing 0: the order of the plans, the design, and the rules for all of them"
status: in-progress
created: 2026-12-25
summary: Ten plans build the vector drawing stack of XenoAtom - primitives, paths, a Vulkan renderer, text, images, effects and a CPU renderer. Nine more add what a web engine needs. This one gives their order, the decisions they share, and the rules of work.
---

# Drawing 0: the order of the plans, the design, and the rules for all of them

When these plans are done, a .NET program can draw shapes, text and images on the GPU with the quality and the speed of the best libraries, through a small API. A GUI framework will be built on it later, and maybe a web engine.

The reasons behind the design are on one page: [A drawing stack for XenoAtom](../../artifacts/drawing-stack/index.html). **Read this overview before any of the plans.** Each plan then contains what is needed to build it.

## The order

```mermaid
flowchart LR
    P1["1 Values"] --> P2["2 Paths"] --> P4["4 Renderer,<br/>first slice"]
    P3["3 XenoAtom.Graphics<br/>1.1"] --> P4
    P5["5 HarfBuzz<br/>binding"] --> P6["6 Text"]
    P2 --> P6
    P1 --> P7["7 Images"]
    P4 --> P6
    P4 --> P7
    P4 --> P8["8 Paints, clips,<br/>layers, effects"]
    P7 & P8 -. "color glyphs" .-> P6
    P6 & P7 & P8 --> P9["9 CPU renderer"]
    P9 --> P10["10 Ready to use"]
```

**What can be built at the same time:** 1, 3 and 5. Then 2, and the codecs of 7. Then 4, beside the part of 6 that draws nothing. Then the rest of 6, 7 and 8, where the color glyphs of 6 come last, because they need gradients (8) and bitmaps (7). Then 9, then 10.

### For a web engine

```mermaid
flowchart LR
    P10["10 Ready to use"] --> R(["1.0.0"])
    P11["11 Contracts"] --> P12["12 Pages"] --> P13["13 Filters"]
    P13 --> P18["18 Planes in space"]
    P13 & P15 -. "canvas" .-> P17
    P10 -- "rare shapes" --> P14
    P11 --> P14["14 Shapes and paints"] --> P17["17 Surfaces<br/>and output"]
    P11 --> P15["15 Text"]
    P11 --> P16["16 Images"]
    S["19 Scenes"] -. "judge all plans" .-> P12
    P13 & P15 & P16 & P17 & P18 --> P19["19 Limits, reader,<br/>processes, guide"] --> R
```

- **1.0.0 comes with all plans**, decided with the owner of the project on 2026-12-26. Before it there is 0.1.0, decided on 2026-12-29: it tests the release, and XenoAtom.UI uses it. Until 1.0.0, a plan may still change the public API of an earlier one when the whole becomes simpler, and its report names each such change. From 1.0.0 on, programs still compile and run, and a picture keeps its look. Single pixels can change by a rounding, and text with a new version of HarfBuzz or Unicode.
- **What can be built at the same time:** 12, 15 and 16, and the scenes of 19. Then 13, and then 18, because a plane with a backdrop needs what 13 decides about its areas. Both start when the base of 12 has passed its tests. 14 comes when the rare shapes of plan 10 have draw calls of their own.
- **Three things are decided once, for all:** the contract of what changes and is kept ([plan 12](2026-12-26-drawing-12-pages.md#decisions), also for 16 and 17), the price of work ([plan 19](2026-12-26-drawing-19-pages-of-the-web.md#2-pages-that-want-to-harm)), and the space in which something is mixed ([plan 17](2026-12-26-drawing-17-surfaces.md#2-the-colors-of-the-screen), also for 13, 14 and 16).
- **At most three of these plans at once**, because all sessions share one Mac for their measurements.

## Steps

Each step is one plan. Tick it here when its own plan is `done`.

- [x] 1. [Values](2026-12-25-drawing-01-values.md): points, sizes, rectangles, matrices and colors that stay in registers.
- [x] 2. [Paths](2026-12-25-drawing-02-paths.md): paths, flattening, strokes, dashes, hit testing, and the exact reference that judges them.
- [x] 3. [XenoAtom.Graphics 1.1](2026-12-25-drawing-03-graphics.md): blending with two sources, arrays of textures, the age of a swapchain image, macOS as a place to develop.
- [x] 4. [Renderer, first slice](2026-12-25-drawing-04-renderer.md): recording, tiles, formula shapes, data that stays on the GPU. **It decides whether the architecture stands.**
- [x] 5. [HarfBuzz binding](2026-12-25-drawing-05-harfbuzz.md) in XenoAtom.Interop.
- [x] 6. [Text](2026-12-25-drawing-06-text.md): fonts, shaping, paragraphs, glyph atlas, LCD text, color glyphs.
- [x] 7. [Images](2026-12-25-drawing-07-images.md): bitmaps, PNG and JPEG, sampling, mipmaps.
- [x] 8. [Paints, clips, layers and effects](2026-12-25-drawing-08-paints.md).
- [x] 9. [CPU renderer](2026-12-25-drawing-09-cpu.md): the same pictures without a driver.
- [ ] 10. [Ready to use](2026-12-25-drawing-10-ready.md): partial redraws, comparison with Skia, samples, documentation.
- [x] 11. [Contracts](2026-12-26-drawing-11-contracts.md): what must be right before the first packages.
- [x] 12. [Pages](2026-12-26-drawing-12-pages.md): pictures that become pixels with a size and a matrix of their own.
- [x] 13. [Filters](2026-12-26-drawing-13-filters.md): graphs of filters, and backdrops as part of a layer.
- [x] 14. [Shapes and paints](2026-12-26-drawing-14-shapes.md) of CSS and SVG.
- [x] 15. [Text for a web engine](2026-12-26-drawing-15-web-text.md): the parts below `TextLayout`, web fonts, vertical text.
- [x] 16. [Images of the web](2026-12-26-drawing-16-web-images.md): files in parts, animations, more formats, video.
- [x] 17. [Surfaces and output](2026-12-26-drawing-17-surfaces.md): the canvas of HTML, wide gamut and HDR.
- [x] 18. [Planes in space](2026-12-26-drawing-18-planes.md): perspective.
- [x] 19. [Whole pages](2026-12-26-drawing-19-pages-of-the-web.md): scenes, limits, reading, processes, guide.
- [x] 20. [What a frame did](2026-12-30-drawing-20-statistics.md): counts, caches and the time of the GPU, for XenoAtom.UI.

## Decisions they share

Decided with the owner of the project on 2026-12-25, unless it says otherwise.

| Question | Decision |
| :--- | :--- |
| Packages | The [packages below](#packages) are all in this repository. |
| .NET | `net11.0` only |
| GPU | Vulkan 1.3 through XenoAtom.Graphics, on modern GPUs first, and Metal through Pomme on Apple silicon ([plan 21](2026-12-31-drawing-21-metal.md)). Both compile the same source of the renderer. With Vulkan on macOS, a driver translates to Metal, and there is no window support |
| Blending | **In linear light**, because it is accurate. Blending of encoded sRGB values is an option, for content made for the web |
| LCD text | Supported, with grayscale as the fallback |
| Internal collections | `XenoAtom.Collections`, which has no dependency itself. `AGENTS.md` says how to use it |
| Native libraries | HarfBuzz can be one. Bindings belong to XenoAtom.Interop. Decided on 2026-12-26: XenoAtom ships no native builds of its own, so a newer version waits until Alpine and the packages with the binaries have it |
| GUI | Later, not in these plans |
| Web engine | Decided on 2026-12-26: the library must have all that the rendering of web pages needs, and nearly no allocations in the steady state. The engine itself (HTML, CSS, layout, scripts, network) is not in these plans |

### Packages

| Package | Contains | Needs |
| :--- | :--- | :--- |
| `XenoAtom.Drawing.Primitives` | Values, colors, paths, strokes, hit testing, SVG path syntax, the `GlyphRun` contract | XenoAtom.Collections |
| `XenoAtom.Drawing` | Recording, paints, clips, layers, effects, bitmaps and their codecs, tiles, CPU renderer, pictures between processes of the same build | Primitives |
| `XenoAtom.Drawing.Vulkan` | The main renderer | Drawing, XenoAtom.Graphics |
| `XenoAtom.Drawing.Text` | Fonts, fallback, shaping, paragraphs | Primitives, XenoAtom.Interop.harfbuzz |
| `XenoAtom.Drawing.Text.Words` | Word boundaries for Thai, Lao, Khmer and Burmese | Text |
| `XenoAtom.Drawing.Svg` | SVG files as pictures | Drawing, Text |

The two foundations and the CPU renderer share the namespace `XenoAtom.Drawing`, as `System.Drawing.Primitives` shares `System.Drawing`. The others have the namespace of their package.

### Names

The vocabulary comes from the prototype XenoUI: `PointF64`, `PointF32` and `Point32` for `double`, `float` and `int`, and the same for `Size` and `Rect`. Two names must not come back, because they collide for every user: `Path` with `System.IO.Path`, so it is `GeometryPath`, and `Drawing` with the namespace, so what a recorder gives is a `Picture`.

Cancellable methods take `CancellationToken cancellationToken = default` as their last parameter, rather than pairs of overloads that differ only in the token. `IBitmapCodec` keeps its tokens without a default because only the library calls it.

### Numbers

- What a caller gives is `double`: layout, matrices, points of a path, and also alphas, opacities and amounts, so that `0.5` compiles everywhere. The renderer converts coordinates once to `float`, in a batch, after the matrix.
- `float` is what a `Color` and a `ColorMatrix` store and give back, what a `Vector4` has, and what has `F32` in its name.
- `Color` is four `float` in linear light with the primaries of sRGB, not premultiplied. Values outside of 0 to 1 are the colors of wider gamuts. Other color spaces are converted when a color is made, so there is no color space to carry around. A target with 16-bit floats keeps values outside of 0 to 1, negative ones too, until the last conversion. A normalized target cannot: there, each color is clipped to sRGB before it is blended.
- Left and top edges belong to a rectangle, right and bottom edges do not.
- Angles are in radians. One in degrees has `Degrees` in the name that the caller sees (the member name or the parameter name).

### Structs

- Zero bits have a documented meaning, and each property has its documented default there. So `default`, `new T()` and `new T { … }` agree. A constructor sets only what it takes.
- What is set reads back exactly, except that a color or an enum value that does not exist may be replaced by what it counts as. So a default that is not 0 is stored as "not set", such as a number that can be `null`, and never as a difference: `1 - (1 - 0.1)` is not 0.1.
- `Equals` and `GetHashCode` work for each value, also with `NaN`, and allocate nothing where a GUI compares the struct for each change.

`PublicStructTests` checks this for the public structs of the drawing stack.

### The renderer

1. **The GPU does all work per pixel, the CPU only what is irregular**: flattening, sorting edges into tiles, ordering draws. Vertex and fragment shaders only, in GLSL.
2. **What did not change stays on the GPU.** The data of a picture is in a buffer. A frame writes a small table of places, clips and colors. Scrolling by whole pixels computes no path. Tiles are valid for one scale and rotation; flattened lines may serve several, within a proven error.
3. **Three routes:** a formula for simple shapes, tiles for paths, an atlas for glyphs and small paths that stay.
4. **Coverage** is computed in the fragment shader, from the edges of a tile of 16×16 pixels, with two bytes per coordinate. It has two forms. The **area** is exact as long as the winding number in a tile takes only two neighboring values, which the CPU knows. Where contours overlap, and where the edges of a clip and of a shape meet, **masks of 16 samples** follow the fill rule. Both have an error budget of their own.
5. **The whole frame is known** before anything is drawn. It is a list of passes in order. What reads the pixels below (a blend mode, a blurred backdrop) separates the draws before it from those after it. Only between two such points may draws change their order: pixels that are opaque and fully covered go first, front to back, with depth. Nothing is read back to the CPU.
6. **Targets:** an 8-bit sRGB format blends in linear light in the hardware, and rounds after each draw. The precise way is a working target of `R16G16B16A16_SFloat` with one conversion at the end. The renderer also takes it when it has to read the target and cannot, or when no sRGB view exists. Layers have that format, premultiplied.
7. **A call carries everything**: shape, paint, transform. There is no current color and no matrix stack.

The measurements behind this: on an Apple M4 Pro, coverage in the shader leaves a quarter to a third of the CPU work, and the CPU time saved is at least 11 times the GPU time added. These numbers come from a small Metal program with two shapes and without the upload, so plan 4 measures again, in the real renderer. The bar is the fastest Skia that runs on the same machine.

## What waits

A plan does not stay open for something that we cannot do now, such as a version of a native library that is not out, or for a feature that is put off. It goes into [the known issues](../../site/docs/known-issues.md) with what to do until then, and the plan is done. The ideas that no plan has are [there too](../../site/docs/known-issues.md).

## Rules for the plans of the web

Four analyses, and one by Codex on its own, compared the library with the specifications, Chromium, WebRender and Skia. Their reports are in `tmp/web-engine/` of the main checkout (not in git). They have the tables of features, the use on real pages, more of the API, the sources and the licenses. **Read the report of your part before you start.** Where it differs from a plan, the plan counts.

1. **What is common does not pay for what is rare.** The five scenes `Dashboard`, `Moving shapes`, `Map`, `Board` and `Icons` need at most 0.1 % more instructions, and no more GPU time or memory. The shaders for shapes, text and images do not grow. A new feature has a pipeline of its own, which is made when a frame first needs it.
2. **No allocations in the steady state.** Each plan names the frames that a test checks with `GC.GetAllocatedBytesForCurrentThread()`, with threads and without. An object of a caller, such as a filter, is made once and kept.
3. **Both renderers draw the same.** Each feature works with a GPU and without. A slow and exact reference in `double` judges both.
4. **A feature is done when it works with the rest:** `Area` and `RedrawHistory`, `Picture.Bounds`, `Trim`, threads, a lost device, the long run, and a page of the Gallery.
5. **Nothing disappears without a word.** What a limit leaves out is in `RenderResult`. Endless, huge and empty numbers never hang or crash.
6. **The engine knows CSS, the library knows pixels.** Names, units, percentages, inheritance and layout stay outside. If an engine can compose a feature from what is there, exactly and without a loss of speed, it is not added.
7. **Tests of others:** the files of resvg that are left out today, and cases of web-platform-tests (3-clause BSD), written as calls of our API. Files of WebRender (MPL 2.0) are read and not copied.

## Rules for every plan

### 1. Who does what

- **The orchestrator** (the session that wrote these plans) starts the sessions, reviews, merges to `main`, pushes, and looks at the CI.
- **One session per plan** builds it, on `claude-code:opus@xhigh`, in a worktree of its own.
- **A reviewer** on `codex:gpt-6.3-astra@xhigh` can help each of these sessions, once the code works. Create it with `alta session create --worktree --model-ref codex:gpt-6.3-astra@xhigh`, from the branch with your commits. It hardens the code in its own worktree and commits nothing. The session of the plan reads its changes, takes what is right, and says in its report what it took and what not. Two rounds at most.

### 2. `main` always builds

- Commit each logical step on the branch of the worktree. Tell the orchestrator when a step is worth merging: a useful part that passes all tests. Do not wait for the end of the plan.
- Never push, never merge to `main`, never publish a package. That is the job of the orchestrator.
- When `main` moved, merge it into your branch before you report.
- Change another repository only when the plan says so.

### 3. When a step is done

- Build without warnings and all tests in `Release`, on this Mac. Tests that need a GPU run on KosmicKrisp here and on Lavapipe in the CI.
- The public API has XML docs, and the page of the library under `doc/` explains it with examples that compile.
- Speed is proven: a benchmark for hot paths, the machine code for values, a test without allocations. Write the numbers into the plan, with the machine.
- The checkbox is ticked in the plan, in the same commit. Set the status with `alta plan status`.

### 4. When the plan is wrong

A plan is a design before the code exists. Improve details on your own, and write the deviation into the plan with its reason. Stop and tell the orchestrator when a decision of the table above, the public API of another plan, or the order would change.

## This Mac

- Apple M4 Pro, macOS 27.3, .NET SDK 11.0.100.
- Vulkan SDK 1.4.370 is in `~/VulkanSDK/1.4.370.0`, without system files. Its driver is KosmicKrisp, conformant to Vulkan 1.4. Before a program or a test that uses Vulkan:

```sh
export VULKAN_SDK=~/VulkanSDK/1.4.370.0/macOS
export VK_DRIVER_FILES=$VULKAN_SDK/share/vulkan/icd.d/libkosmickrisp_icd.json
export VK_LAYER_PATH=$VULKAN_SDK/share/vulkan/explicit_layer.d
```

- XenoAtom.Graphics finds the loader through `VULKAN_SDK`, and runs there with the validation layers. Of its 904 tests, 834 pass and 70 are skipped, because KosmicKrisp has no `VK_EXT_headless_surface`, or lacks another feature. `VK_DRIVER_FILES` is needed: an old MoltenVK is installed for the whole system.
- The prototype is in `~/code/Stackrift/XenoUI`, the research in `/Users/xoofx/code/XenoAtom/XenoAtom.Drawing/tmp/vector-libraries/` (not in git). Read both, change neither.
