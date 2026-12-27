---
title: "Drawing 14: paints and shapes of CSS and SVG"
status: in-progress
created: 2026-12-26
summary: Gradients in all color spaces of CSS, borders, parts of images as patterns, sharp edges, strokes that do not scale, and paths that change in each frame without an allocation.
---

# Drawing 14: paints and shapes of CSS and SVG

Read [the overview](2026-12-25-drawing-00-overview.md) first, with its [rules for the plans of the web](2026-12-25-drawing-00-overview.md#rules-for-the-plans-of-the-web). It needs [plan 11](2026-12-26-drawing-11-contracts.md), and the runs of rare shapes of [plan 10](2026-12-25-drawing-10-ready.md): a repeated background must not slow the other shapes of its frame.

Nearly all that CSS and SVG paint is there already: boxes, corners, shadows, gradients, clips, masks, blend modes, markers. This plan has the rest. Each item is small and stands alone.

## Gradients

The shader draws polynomials. The processor fits them to the color curve and checks the error of the color and the alpha. The choice of space, direction around the hue, color hints and alpha handling all enter the cache key.

- [x] `Color.Lerp` and gradients support the twelve spaces of `ColorSpace` and the four ways around the hue in `HueDirection`.
  - Spaces related by a linear map give the same mix. So `Linear` covers linear sRGB, linear Display P3 and XYZ. Missing components in XYZ have no separate representation.
  - A stop can take a `ColorComponents` with the numbers as written, including a hue on a gray and missing numbers. The gradient converts them for each neighbor according to [Color 4](https://drafts.csswg.org/css-color-4/#powerless). This keeps the conversion in one place for all callers.
  - `Color.FromRec2020` and `ToRec2020` now use a power of 2.4.
- [x] `Gradient.IsAlphaSeparate` mixes color and alpha separately. The SVG painter can use the original stops.
- [x] `GradientStop.MiddleOffset` gives the absolute offset of the color hint between this stop and the next.
- [x] `SweepGradient` measures angles from its start. For a sweep over part of a circle with padding, the last color continues up to the start. Color fonts keep the OpenType rule.
- [x] `Color.FitTo` maps an out-of-gamut color to the chosen space using the [Color 4 gamut mapping rules](https://drafts.csswg.org/css-color-4/#gamut-mapping). Renderers still clip channels.
- [x] A linear or radial gradient that repeats a whole period within a pixel uses its mean in the blending space. A sweep can still show a pattern near its center.

See [Gradients](../../doc/paints.md) and [Colors](../../doc/primitives.md).

## Shapes and images

- [ ] **Borders with different widths**, what is between two rounded rectangles. `ClipOut` and `FillRoundedRect` draw it today, and the guide shows this. `FillFrame(outer, inner, paint)` with a formula of its own comes only if a scene with borders shows that it pays, and it must not make the common formula longer.
- [x] `ImagePattern.Source` repeats a part of an image. With `ImageOptions.ReadsBesideSource`, an image command can also read the pixels beside its source, as a canvas does.
- [x] `ImageOptions.TintColor` paints an image in a single color with the alpha of each pixel.
- [x] `ImageFilter.Pixelated` uses the nearest pixel up to a whole multiple of the size and smooths the remaining stretch.
- [x] `ClipShape` joins shapes with their own rules and matrices in one clip, as in an SVG `clipPath`. The tiles combine their coverage before the renderer applies the clip.
  - The five shapes of the paw in the Gallery added 7.72 µs per CPU frame on the M4 Pro. Building the frame with the same image took 0.57 µs without the clip and 8.28 µs with it, on one thread without PGO. The renderer makes the tiles of a joined clip again in each frame.
- [x] `BitmapAlpha.PremultipliedEncoded` describes pixels multiplied by alpha after encoding, as in Skia, WPF, Cairo and WebGL. It applies to bitmaps and textures.
- [x] `recorder.SharpEdges()` selects pixels by their centers. The existing tile shaders draw the resulting whole pixels.
- [x] **A stroke that does not scale** (`non-scaling-stroke`): `Stroke(path, pathTransform, stroke, paint)` with a matrix for the path alone. The path stays the same object.
  - The paint is in the space of the pen, as the width and the dashes.
  - A matrix that is not finite or cannot be inverted draws nothing. A canvas with `scale(0, 1)` gets there, so it is no exception.
- [x] **`Fill`, `Stroke`, `Clip` and `ClipOut` with a `PathBuilder`**, whose points the recorder copies. A path that is new in each frame then allocates nothing: an animated `clip-path`, a chart, and above all a canvas.
  - The copies are in `PictureLayers.Paths`, with all that only some pictures have. As a field of `PictureContent`, they cost 16 instructions for each picture in another one, which is 0.15 % of `Board`.
  - A command for a copy has a kind of its own, `PathCopy`. So no other command pays for the question where its path is.
  - A path that is filled and then stroked is copied once. A finished `Picture` has a `GeometryPath` for each copy, so a renderer finds its tiles again.
  - `RedrawHistory` compares the points, up to a million in a frame. So a canvas that draws the same again changes no pixel, and one that moves a point only what is around it.
  - The five scenes without a profile: Dashboard +0.04 % instructions, Map −0.05 %, and Moving shapes, Board and Icons within 0.01 %.
- [ ] **A rectangle on whole pixels** for a scale of the screen: a recipe in the docs, or a method if the recipe is longer than two lines.
- [ ] **Whether a point on the outline counts as inside**, for `isPointInPath` and `isPointInStroke` of the canvas. These are new methods, with the exact outline of a stroke. `Contains` and `StrokeContains` keep what they give: for two shapes beside each other, a point belongs to one.

## Left out

- Mesh gradients, `miter-clip` and `arcs`: no browser has them.
- `corner-shape`, `border-shape`, the styles `groove`, `ridge`, `inset` and `outset`, dashes that fit a side: the engine builds them from paths and frames.
- Operations on paths (union, intersection): clips in each other do the same for all that CSS, SVG and the canvas need.

**Tests.** An exact reference in `double` for gradients, frames and sharp edges. The files of resvg that are left out today because of `crispEdges`, `paint-order`, `vector-effect` and markers. The cases of `css-images`, `css-color`, `css-borders` and `css-backgrounds` of [web-platform-tests](https://github.com/web-platform-tests/wpt), written as calls of our API.

**Zero allocations:** a path and a clip that change in each frame.
