---
title: "Drawing 14: paints and shapes of CSS and SVG"
status: ready
created: 2026-12-26
summary: Gradients in all color spaces of CSS, borders, parts of images as patterns, sharp edges, strokes that do not scale, and paths that change in each frame without an allocation.
---

# Drawing 14: paints and shapes of CSS and SVG

Read [the overview](2026-12-25-drawing-00-overview.md) first, with its [rules for the plans of the web](2026-12-25-drawing-00-overview.md#rules-for-the-plans-of-the-web). It needs [plan 11](2026-12-26-drawing-11-contracts.md), and the runs of rare shapes of [plan 10](2026-12-25-drawing-10-ready.md): a repeated background must not slow the other shapes of its frame.

Nearly all that CSS and SVG paint is there already: boxes, corners, shadows, gradients, clips, masks, blend modes, markers. This plan has the rest. Each item is small and stands alone.

## Gradients

The shader draws polynomials. The processor finds them for any curve of colors with a proven error, so a new way of mixing is one more function there, and no change of a shader.

```csharp
public enum ColorInterpolation { Linear, EncodedSrgb, Oklab, Oklch, Lab, Lch, Hsl, Hwb, DisplayP3, A98Rgb, ProPhotoRgb, Rec2020 }
public enum HueDirection { Shorter, Longer, Increasing, Decreasing }

public abstract class Gradient : PaintSource
{
    public HueDirection HueDirection { get; init; }
    public bool IsAlphaSeparate { get; init; } // as in SVG and the canvas of HTML
}

public readonly record struct GradientStop(double Offset, Color Color)
{
    public double Middle { get; init; }        // a color hint of CSS. By default, the middle is at 0.5
}
```

- Spaces that differ by a linear map give the same mix. So `Linear` covers `srgb-linear`, `display-p3-linear` and the three of XYZ.
- A color without chroma has no hue, and takes the one of its neighbor, below the limit of [Color 4](https://drafts.csswg.org/css-color-4/#powerless).
- `none` in a color is the job of the engine: two stops at the same place.
- [ ] The spaces and the ways around the hue, also for `Color.Lerp`.
- [ ] Colors and alpha mixed apart. The SVG test puts in 32 stops today.
- [ ] Color hints.
- [ ] A gradient whose period is smaller than a pixel gives its mean color, as CSS asks, and no random stripes.

## Shapes and images

- [ ] **`FillFrame(outer, inner, paint)`**, what is between two rounded rectangles: each border with different widths. It records `ClipOut` and `FillRoundedRect`. A formula for it comes only if a scene with borders shows that it pays, and it must not make the common formula longer.
- [ ] **`ImagePattern.Source`:** a part of an image that repeats, for `border-image`.
- [ ] **`ImageOptions.TintColor`:** an icon in one color without a layer.
- [ ] **`image-rendering: pixelated`:** the nearest pixel up to a whole multiple of the size, then smooth. `Nearest` alone gives pixels of different sizes at a scale such as 2.5.
- [ ] **A clip by several shapes together**, each with its own rule and matrix, as the children of `<clipPath>`. Clips in each other give only what all of them cover. Today it takes a layer as a mask, where edges that lie on each other count twice.
- [ ] **`BitmapAlpha.PremultipliedSrgb`** for bitmaps and textures, for canvases with WebGL and the pixels of Skia, WPF and Cairo.
- [ ] **`recorder.SharpEdges()`**, a scope for `shape-rendering: crispEdges`. The middle of a pixel decides, so a pixel belongs to exactly one of two shapes beside each other. Not from the atlas, and with a pipeline of its own.
- [ ] **A stroke that does not scale** (`non-scaling-stroke`): an overload of `Stroke` with a matrix for the path alone. The path stays the same object.
- [ ] **`Fill`, `Stroke` and `Clip` with a `PathBuilder`**, whose points the recorder copies. A path that is new in each frame then allocates nothing: an animated `clip-path`, a chart, and above all a canvas.
- [ ] **A method that puts a rectangle on whole pixels**, for a scale of the screen.
- [ ] **Whether a point on the outline counts as inside**, for `isPointInPath` of the canvas.

## Left out

- Mesh gradients, `miter-clip` and `arcs`: no browser has them.
- `corner-shape`, `border-shape`, the styles `groove`, `ridge`, `inset` and `outset`, dashes that fit a side: the engine builds them from paths and frames.
- Operations on paths (union, intersection): clips in each other do the same for all that CSS, SVG and the canvas need.

**Tests.** An exact reference in `double` for gradients, frames and sharp edges. The files of resvg that are left out today because of `crispEdges`, `paint-order`, `vector-effect` and markers. The cases of `css-images`, `css-color`, `css-borders` and `css-backgrounds` of [web-platform-tests](https://github.com/web-platform-tests/wpt), written as calls of our API.

**Zero allocations:** a path and a clip that change in each frame.
