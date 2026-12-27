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

The shader draws polynomials. The processor finds them for any curve of colors with a proven error, so a new way of mixing is one more function there, and no change of a shader.

```csharp
public enum ColorSpace { Linear, EncodedSrgb, Oklab, Oklch, Lab, Lch, Hsl, Hwb, DisplayP3, A98Rgb, ProPhotoRgb, Rec2020 }
public enum HueDirection { Shorter, Longer, Increasing, Decreasing }

public abstract class Gradient : PaintSource
{
    public HueDirection HueDirection { get; init; }
    public bool IsAlphaSeparate { get; init; } // as in SVG and the canvas of HTML
}

public readonly record struct GradientStop(double Offset, Color Color)
{
    public double? Middle { get; init; }       // a color hint of CSS. Without one, the middle is at 0.5
}
```

- Spaces that differ by a linear map give the same mix. So `Linear` covers `srgb-linear`, `display-p3-linear` and the three of XYZ.
- A color without chroma has no hue, and takes the one of its neighbor, below the limit of [Color 4](https://drafts.csswg.org/css-color-4/#powerless).
- **A `Color` cannot hold everything.** It has linear numbers, so a gray has no hue in it, but CSS lets a style sheet write one, and `none` as well. So a stop can also carry its three numbers in the space of the gradient, for the way to the left and for the way to the right. The engine fills them in after the rules of Color 4.
- **The error of the pieces counts the alpha too.** It is linear today, and is not with a hint or with alpha mixed apart. All that changes the mix is in the key of the cache.
- [ ] The spaces and the ways around the hue, also for `Color.Lerp`, and stops with their own numbers.
- [ ] Colors and alpha mixed apart. The SVG test puts in 32 stops today.
- [ ] Color hints.
- [ ] **A sweep that starts at any angle**, as `from` in CSS and the start of a conic gradient of the canvas. The angle of a point is from 0 to 2π today, so a sweep from −π/2 to 3π/2 loses a quarter unless it has `Repeat`. It then counts from the start of the sweep. Color fonts keep the rule of OpenType.
- [ ] **A strong color that the target cannot show** is cut for each channel, which also changes its hue. A method gives the strongest color with the same hue and lightness that fits, after the [rules of Color 4](https://drafts.csswg.org/css-color-4/#gamut-mapping). What the renderers do stays.
- [ ] A gradient whose period is smaller than a pixel gives its mean color, as CSS asks, and no random stripes. Plan 11 took the promise of stripes out of the docs.

## Shapes and images

- [ ] **Borders with different widths**, what is between two rounded rectangles. `ClipOut` and `FillRoundedRect` draw it today, and the guide shows this. `FillFrame(outer, inner, paint)` with a formula of its own comes only if a scene with borders shows that it pays, and it must not make the common formula longer.
- [ ] **`ImagePattern.Source`:** a part of an image that repeats, for `border-image`. A choice says whether the pixels beside the part count at its edge, as in the canvas. By default they do not, as today.
- [ ] **`ImageOptions.TintColor`:** an icon in one color without a layer.
- [ ] **`image-rendering: pixelated`:** the nearest pixel up to a whole multiple of the size, then smooth. `Nearest` alone gives pixels of different sizes at a scale such as 2.5.
- [ ] **A clip by several shapes together**, each with its own rule and matrix, as the children of `<clipPath>`. Clips in each other give only what all of them cover. Today it takes a layer as a mask, where edges that lie on each other count twice.
- [x] `BitmapAlpha.PremultipliedEncoded` describes pixels multiplied by alpha after encoding, as in Skia, WPF, Cairo and WebGL. It applies to bitmaps and textures.
- [ ] **`recorder.SharpEdges()`**, a scope for `shape-rendering: crispEdges`. The middle of a pixel decides, so a pixel belongs to exactly one of two shapes beside each other. Not from the atlas, and with a pipeline of its own.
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
