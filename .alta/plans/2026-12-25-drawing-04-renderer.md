---
title: "Drawing 4: the renderer, first slice"
status: draft
created: 2026-12-25
summary: Record a picture, turn its paths into tiles, draw it with Vulkan, and keep its data on the GPU. Solid colors only. The comparison with Skia at its end decides whether the architecture stands.
---

# Drawing 4: the renderer, first slice

Read [the overview](2026-12-25-drawing-00-overview.md) first. This plan creates `src/XenoAtom.Drawing/` and `src/XenoAtom.Drawing.Vulkan/`. It needs plans 1, 2 and 3 (the package of XenoAtom.Graphics 1.1, or a local build until it is published).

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
- `Paint` is a small value or an immutable object. A `Color` converts to it. Plan 8 adds gradients and images: leave the place for them.
- Clips in this plan: rectangles, and rounded rectangles in the shader.
- Errors: a call with NaN draws nothing. The docs say so. Nothing throws for the content of a drawing.

## How it works

```mermaid
flowchart LR
  P["Picture"] --> E{"Data on the GPU?"}
  E -->|"yes"| T["Table: place, clip, color"]
  E -->|"no"| F["Flatten, sort into tiles"] --> B["Buffer of the picture"] --> T
  T --> S["Schedule: opaque front to back, then the rest in order"] --> V["Draws"]
```

- **Tiles of 16×16 pixels.** For each tile that an outline touches: its place, the winding number at its left edge, and its edges with two bytes per coordinate. Between two touched tiles of a row, one quad covers the inside. The sorting is in `XenoAtom.Drawing`, without Vulkan, so that plan 9 uses it too.
- **The fragment shader** adds up the signed area of the edges for each pixel, for both fill rules. A shape with very many edges in one tile falls back to an atlas or to smaller tiles: measure where the limit is.
- **Formula shapes:** rectangle, rounded rectangle, ellipse, line, and the strokes of these. One quad each. Straight rectangles on whole pixels need no blending.
- **Reuse.** The data of a path depends on its scale and rotation and on the fraction of its position. A move by whole pixels reuses all. A small zoom may reuse data within the tolerance. Memory has a budget and an order in which old data goes.
- **Few pipelines**, all created with the renderer, with the pipeline cache of XenoAtom.Graphics.
- **C# structs for the shaders** are generated or checked by a test, so that a mistake in a layout fails a test.

## Steps

- [ ] `PictureRecorder` and `Picture`, compact in memory, without allocations once the recorder is warm.
- [ ] Tiles from lines, tested against the reference: draw the tiles with a slow C# version of the shader, and compare with the exact picture.
- [ ] The shaders and a first path on the screen of a test (a texture that is read back). Golden images: exact comparison with the reference within 1 of 255.
- [ ] Formula shapes, clips, and the order of draws with depth.
- [ ] Data that stays on the GPU, the table per frame, the budget.
- [ ] The atlas for small paths that stay, filled by the GPU.
- [ ] Linear blending into sRGB formats, and the option for encoded blending.
- [ ] Vulkan in the CI: Lavapipe and the validation layers, as in the CI of XenoAtom.Graphics.
- [ ] Scenes: a dashboard, a list that scrolls with a clip, icons, a large map, thousands of moving shapes. They stay in the repository as code or small files, and every later plan measures with them. Text joins them in plan 6.
- [ ] **The comparison with Skia** on this Mac: time of the CPU, time of the GPU, for a first frame, a frame where nothing changed, a scroll, and a frame where all changed. Use the fastest Skia that runs here (SkiaSharp 4.159, or Graphite in `~/code/Stackrift/Strike2D`, read only).
- [ ] `doc/drawing.md` and `doc/vulkan.md`, and the review.

## The gate

The architecture stands when frames that reuse data are at least as fast as Skia, a frame where all changed is not slower than 1.3 times Skia, and the pictures match the reference. If not, write down where the time goes, and stop: the orchestrator decides.

## Not in this plan

Gradients, images, text, layers, clips by a path, blend modes, partial redraws.
