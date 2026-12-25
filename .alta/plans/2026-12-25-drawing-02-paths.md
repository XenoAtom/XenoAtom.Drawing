---
title: "Drawing 2: paths, strokes and the exact reference"
status: draft
created: 2026-12-25
summary: An immutable GeometryPath and its builder, flattening within a tolerance, strokes, dashes, bounds, hit testing, SVG path syntax, and a slow reference rasterizer that proves the curve code.
---

# Drawing 2: paths, strokes and the exact reference

Read [the overview](2026-12-25-drawing-00-overview.md) first. This plan adds the geometry to `src/XenoAtom.Drawing.Primitives/`. It needs plan 1.

## What to start from

`GeometryPath`, `QuadraticBezierF32`, `QuadraticBezierF64` and `Helpers/BezierHelper.cs` of the prototype. The flattening of quadratics in `float` works and is worth keeping: its worst error was 0.25 to 0.30 px at a tolerance of 0.25. The rest has faults that no test could catch, listed in `06-prototype-review.md` of the research: a segment starts from the start of the figure, a curve after a line loses its end, contours are lost, arcs are empty, a cubic calls itself without end, cubics are up to 4 times outside of the tolerance, `QuadraticBezierF64` becomes one line for curves that bend one way.

## The types

| Type | Notes |
| :--- | :--- |
| `GeometryPath` | Immutable, shared between threads. Verbs in one array, points (`PointF64`) in another. Contours stay apart. Bounds, "is a rectangle, a rounded rectangle, an ellipse, a line", "is convex" are found once. Value equality is by reference; an optional content hash helps caches |
| `PathBuilder` | Move, line, quadratic, cubic, elliptic arc (SVG and center form), close, rectangle, rounded rectangle, ellipse, append a path with a transform. `Build()` gives the path, and the builder can be used again without allocations |
| `FillRule` | Non-zero, even-odd |
| `Stroke` | Width, join (miter with limit, round, bevel), cap (butt, round, square), dashes with offset. Immutable |
| `PathFlattener` | Calls a sink of lines, a struct as type parameter so that it inlines. The tolerance is in device pixels, after the matrix |
| `PathStroker` | Gives the outline of a stroke as lines to the same kind of sink, and as a `GeometryPath` for callers who want one |
| `PathMeasure` | Length, point and tangent at a length, a part of a path |
| Hit testing | `Contains(point, fillRule)`, `StrokeContains(point, stroke)` on the path. They agree with what is drawn |
| SVG syntax | `GeometryPath.Parse`, `TryParse`, `ToSvgString` for the `d` attribute, complete |
| `GlyphRun` contract | What a renderer needs to draw glyphs, without a font library: ids, positions, size, and a source that gives the outline or the layers of a glyph. Plan 6 fills it; write it with plan 6 in mind |

## The hard parts

- **Flattening.** Quadratics with the parabola integral, as in the prototype. Cubics as quadratics with a tolerance shared between both steps, or directly: look at kurbo and at the thesis behind Vello CPU. The number of lines must be near the minimum, because every line costs time in the renderer.
- **Strokes.** Offset curves with cusps, tight bends, zero-length segments with caps, closed and open contours, a width far below a pixel and far above the path. Look at "GPU-friendly Stroke Expansion" (Levien) and at Skia's stroker. A stroke is filled with the non-zero rule, so its outline can overlap itself but must not turn its direction.
- **Transforms with a skew or an uneven scale.** The stroke is made in the space of the path, and flattened for the space of the device.

## The reference

A class in the test helpers draws any set of lines with a slow and obvious algorithm in `double`: the exact area of each pixel under a winding rule, overlaps included. No SIMD, no shortcuts. It judges the flattener, the stroker, and later both renderers. It also writes a PNG, so that a failure can be seen.

## Steps

- [ ] The reference, in a shared test project `src/XenoAtom.Drawing.Testing/` (not packed), with tests against shapes whose area is known.
- [ ] `PathBuilder` and `GeometryPath`, with bounds (exact for curves) and the detection of simple shapes.
- [ ] Flattening, first scalar and tested against dense sampling of the curve, then with SIMD where a benchmark proves it.
- [ ] Strokes with joins and caps. Dashes.
- [ ] SVG syntax, with the cases of the W3C and of resvg for the `d` attribute.
- [ ] Hit testing and measure.
- [ ] The `GlyphRun` contract.
- [ ] Benchmarks against SkiaSharp for flattening and stroking (in the benchmark project only), numbers in this plan.
- [ ] `doc/paths.md`, and the review.

## Tests

Random curves of all sizes, from 0.01 to 100,000 pixels: no point of the lines is farther from the curve than the tolerance, and no point of the curve is farther from the lines. Degenerate curves: equal points, points on a line, cusps, loops, NaN, infinity, $10^{300}$. Strokes: the reference picture of the outline matches the picture of a slow stroke, made by testing the distance to the curve for each sample. Everything also without hardware intrinsics.

## Not in this plan

Boolean operations on paths. They are useful for a design tool, not for an interface. Tiles belong to plan 4.
