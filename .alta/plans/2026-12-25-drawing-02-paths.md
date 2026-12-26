---
title: "Drawing 2: paths, strokes and the exact reference"
status: done
created: 2026-12-25
summary: An immutable GeometryPath and its builder, flattening within a tolerance, strokes, dashes, bounds, hit testing, SVG path syntax, and a slow reference rasterizer that proves the curve code.
---

# Drawing 2: paths, strokes and the exact reference

Read [the overview](2026-12-25-drawing-00-overview.md) first. This plan adds the geometry to `src/XenoAtom.Drawing.Primitives/`. It needs plan 1.

## What to start from

`GeometryPath`, `QuadraticBezierF32`, `QuadraticBezierF64` and `Helpers/BezierHelper.cs` of the prototype. The flattening of quadratics in `float` is worth keeping as an idea, but its estimate is not a bound: its worst error was 0.30 px at a tolerance of 0.25. The rest has faults that no test could catch, listed in `06-prototype-review.md` of the research: a segment starts from the start of the figure, a curve after a line loses its end, contours are lost, arcs are empty, a cubic calls itself without end, cubics are up to 4 times outside of the tolerance, `QuadraticBezierF64` becomes one line for curves that bend one way.

## The types

| Type | Notes |
| :--- | :--- |
| `GeometryPath` | Immutable, shared between threads. Verbs in one array, points (`PointF64`) in another. Contours stay apart. Bounds, "is a rectangle, a rounded rectangle, an ellipse, a line", "is convex" are found once. Value equality is by reference; an optional content hash helps caches |
| `PathBuilder` | Move, line, quadratic, cubic, elliptic arc (SVG and center form), close, rectangle, rounded rectangle, ellipse, append a path with a transform. `Build()` allocates the arrays of the path and nothing else. The builder keeps its own buffers and can be used again. A path that is only needed once goes from the builder to a flattener without `Build()`, and without allocations |
| `FillRule` | Non-zero, even-odd |
| `Stroke` | Width, join (miter with limit, round, bevel), cap (butt, round, square), dashes with offset. Immutable |
| `PathFlattener` | Calls a sink of lines, a struct as type parameter so that it inlines. The tolerance is in device pixels, after the matrix, and it is a promise: the distance is never larger, in both directions |
| `PathStroker` | Gives the outline of a stroke as lines to the same kind of sink, and as a `GeometryPath` for callers who want one |
| `PathMeasure` | Length, point and tangent at a length, a part of a path |
| Hit testing | `Contains(point, fillRule)`, `StrokeContains(point, stroke)` on the path. They agree with what is drawn |
| SVG syntax | `GeometryPath.Parse`, `TryParse`, `ToSvgString` for the `d` attribute, complete |
| `GlyphRun` contract | What a renderer needs to draw glyphs, without a font library. Plan 6 fills it; write it with plan 6 in mind. Glyph ids have 32 bits (HarfBuzz 15 goes beyond 65,535). Positions are signed. The size is in the run. The font is an immutable instance without a size, and its reference is its identity |
| Source of a glyph | Gives an outline, a bitmap with its format and place, or a **painting**. COLRv1 nests transforms, clips, gradients and blend modes, which "layers" cannot express, and `Picture` is in another package. So the primitives define a visitor that the source calls synchronously: push and pop of a transform, a clip and a group, fill with a color, a gradient or a bitmap, the palette and the color of the text. What a callback gets is only valid during the call |

## The hard parts

- **Flattening.** Quadratics with the parabola integral, as in the prototype. Cubics as quadratics with a tolerance shared between both steps, or directly: look at kurbo and at the thesis behind Vello CPU. The number of lines must be near the minimum, because every line costs time in the renderer. The device budget is shared by all sources of error: arcs that become curves, curves that become lines, the offset of a stroke, the bytes of a tile. Write down who gets how much.
- **Strokes.** Offset curves with cusps, tight bends, zero-length segments with caps, closed and open contours, a width far below a pixel and far above the path. Look at "GPU-friendly Stroke Expansion" (Levien) and at Skia's stroker. A stroke is filled with the non-zero rule, so its outline can overlap itself but must not turn its direction.
- **Transforms with a skew or an uneven scale.** The stroke is made in the space of the path, and flattened for the space of the device.

## The reference

A class in the test helpers draws any set of lines with a slow and obvious algorithm in `double`: the exact area of each pixel under a winding rule, overlaps included. No SIMD, no shortcuts. It judges the flattener, the stroker, and later both renderers. It also writes a PNG, so that a failure can be seen.

## Steps

- [x] The reference, in a shared test project `src/XenoAtom.Drawing.Testing/` (not packed), with tests against shapes whose area is known.
- [x] `PathBuilder` and `GeometryPath`, with bounds (exact for curves) and the detection of simple shapes.
- [x] The verifier of a curve: it divides the curve until the control points prove the distance to the lines, in both directions. Dense sampling proves nothing. `CurveVerifier` decides the Fréchet distance, which counts the order of the lines too.
- [x] Flattening, first scalar and checked by the verifier, then with SIMD where a benchmark proves it. Curves become lines directly, without quadratics between: the bend gives the steps, and each line is proven.
- [x] Strokes with joins and caps. Dashes. `StrokeReference` in the test helpers builds them from their definition.
- [x] SVG syntax, with the cases of the W3C and of resvg for the `d` attribute.
- [x] Hit testing and measure: `Contains`, `StrokeContains` and `PathMeasure`.
- [x] The contracts of `GlyphRun` and of the source of a glyph, tried with an invented COLRv1 glyph.
- [x] Benchmarks against SkiaSharp for flattening and stroking (in the benchmark project only), with [the numbers](#speed-next-to-skia).
- [x] `doc/paths.md`, and the review, in two rounds.

## Decisions on the way

- **The budget.** A shape may be 0.125 pixels away from the exact one. Curves that become lines get 0.1 (`PathFlattener.DefaultTolerance`), and the outline of a stroke gets the same 0.1, not both. Both were twice as large at first, see "The tolerance" below. Arcs that become curves need $4.25 \cdot 10^{-6}$ of their radius. The rest is for the renderer: two bytes per coordinate of a tile are 1/4096 of a pixel or better.
- **Flattening** gives lines directly. The bend of the curve places the points, a bound proves each line, and a line that fails is divided. A sink gets batches of `PointF64`: the renderer converts them to `float` in one step.
- **The verifier** decides the Fréchet distance, which is stricter than the distance in both directions: it also finds lines in the wrong order.
- **The view.** `Flatten` and `PathStroker.Stroke` have overloads with a rectangle. In `Flatten`, a piece of a curve outside of it becomes one line. A stroke is a sum of pieces between ribs, so the stroker can end a contour at the last rib that is seen and go on at the next one, and nothing changes in the view. A closed contour then needs a second round up to the first gap. The path is compared with the view after the whole matrix, where the reach of the stroke (its width, the miter limit, the caps) is an ellipse. An inverse of the matrix would fail for matrices that are nearly singular.
- **Dashes with a view.** The end of a dash is computed from the number of patterns before it, not added to the last one, so that jumping over a million dashes gives the same numbers as walking. The limit of 262,144 dashes and gaps counts what is near the view.
- **Strokes** are made of pieces that all turn the same way, so the winding is 1 or more inside, 0 outside, and never negative. A renderer that needs two neighboring winding numbers for exact areas has them, except where a stroke covers itself: at the inner side of tight bends, at some joins, and where the path crosses itself.
- **Uneven scales.** The path gets the largest scale, the outline is made there, and the rest of the matrix transforms it. No distance grows, so the tolerance holds.
- **Cusps** count as round, with any join: this is where the outline goes when a bend gets tighter and tighter until it is a cusp. Skia does the same.
- **Limits** of time and memory, because a fuzzer found inputs that did not end. [`doc/paths.md`](../../doc/paths.md#limits) has the ones that a user can meet. The others: each side of the stroke of a curve has enough lines up to a size, or a width, of a hundred million times the tolerance. With a view, the whole contour can have $10^{12}$ times the pattern of its dashes. For the largest coordinates of a stroke, the larger scale of an uneven one counts. A line shorter than 1/512 of the tolerance has no direction and makes no corner, so a contour whose end misses its start by a rounding error has no spike there.
- **`GeometryPath.ContentComparer`** takes the place of a hash as a property: it compares the content too, so that equal hashes do no harm. `IsConvex` looks at the control points and can say no for a curve that is convex.
- **Lists.** `PathBuilder` has two `UnsafeList<T>` of `XenoAtom.Collections`: as fast as arrays of its own. `PathStroker` has no object, so each thread keeps its lists (`StrokeLists`). With arrays of the shared pool, a stroke of one line took 82 ns, with kept lists 64 ns; from four lines on there is no difference. Lists with more than 16,384 points are given up when no stroke needed them for 10 seconds; not after a number of strokes, because a frame can have one very large stroke and thousands of small ones. `PathFlattener` has no list: it writes into 256 points on the stack and gives them to the sink when they are full.
- **Hit testing** needs no equations. A curve is divided in halves until the point is outside of the box around its control points; then only its ends count. The halves share their ends, so the winding is right whatever the rounding does, and two shapes with the same curve never both contain a point. `StrokeContains` is the stroker with a view that is a single point, and a sink that counts the winding, so it cannot disagree with the outline. Its tolerance is 1/4096 of the width.
- **SVG syntax.** `TryParse` gives the path up to the first error, never null, so that a program that shows files does what SVG says without a second method. The grammar is that of SVG 2 and of the tests of the W3C: `5.` is an error, which SVG 1.1 and Skia allow. A number that is infinite is an error too, so a path from a text is always finite. Numbers with up to 19 digits whose digits and power of ten are both exact need one division or multiplication, and `double.Parse` reads the others. Of 488 texts from the tests of the W3C and of resvg, Skia reads 482 in the same way; the other 6 end with `5.` or have no `M` at the start.
- **The review by codex** found 26 faults, each with a test, 7 in paths, 10 in strokes and 9 in the references: a stack overflow of the flattener, limits that a view could pass, two bounds of the stroker that were too small, turns next to the ends of a curve that a wide stroke missed, and numbers near the ends of the range of `double`. Two changes are refused: they gave every line a direction, however short. A square whose end misses its start by $10^{-14}$ pixels then had a spike of 14 pixels. A line shorter than a small part of the tolerance makes no corner now, which covers points that come from `float`. Skia has a limit of the same size. The better bounds cost no speed, except 4 % for very wide strokes.
- **The last review by codex** looked at the views, hit tests, lengths and the SVG syntax, and proved 19 faults with tests: 10 in strokes and dashes, 3 in hit tests, 6 in lengths, none in the SVG syntax. The ones that matter most: wide dashes without caps became one solid line, a view at a grazing line walked over 100 million dashes, a point on an edge that two curves share could be in neither shape, and a short way back at the end of a curve was missing in its length. Three and a half are refused, because they cost speed or state for numbers that nobody uses: dashes on lines longer than $10^{300}$, hit tests of curves smaller than $10^{-307}$, and the last bit of an edge beside a hidden corner, which made hit tests of long polylines a third slower. A `PathMeasure` takes 6 to 39 % longer to make now, for lengths that are right.
- **Slow curves by chance.** Lines and curves share the method that adds a piece of an outline. When a program draws many straight strokes first, the profile of the JIT says that the calls for curves are rare, and it does not inline them. Curves were then 40 to 60 % slower, in some runs and not in others, because the moment of the profile is chance. `GetNormal` and `GetSide` are always inlined now, and the slow runs are gone. A benchmark with only one kind of path does not show this: mix them.
- **Two more faults of strokes**, found by fuzzers while the view was made. A curve whose last control point is its end stops there, and a rounding error of its speed looked like a turn just before: 6 % of such cubics got a half circle at the wrong side. The more exact inflections from the review caused it. The first fix looked at the size of the error and still missed 1 of 5000. Now the curve knows that its speed is exactly 0 there, and that it has no inflection. And 1 of 1000 random curves ran out of pieces at tolerances far below a pixel, which left the rest of the curve without a proof. A curve can now have 16 times the pieces that it asks for; none of 100,000 needed more.
- **What the tests of strokes cannot decide.** Random strokes are compared with `StrokeReference` point by point. In 144,000 rounds with new seeds, one failed: a corner where two edges of one wide stroke cross. Each edge is within the tolerance there, but the corner is 1.5 times as far. The docs say it.
- **Machine code.** `Math.Min` and `Math.Max` were more than a quarter of the 513 instructions that prove a piece of a stroke on x64, and most of the test whether a curve is in the view. `MinNative` and `MaxNative` took their place where all numbers are finite. The proof of the edges and the length of a curve use no stack on Linux. The large methods, such as `AddCurve` and `FlattenByBend`, keep some numbers there.
- **Glyphs.** A `GlyphSource` is a font with its axes and palette. The size is in the `GlyphRun`, so that 12 pixels with a scale of 2 and 24 pixels share what a renderer keeps, and an animated size makes no new sources. The reference is the identity of a source, and caches hold it weakly. A painting is a visitor, `IGlyphPainter`. Its linear gradient has two points: the third one of `COLR` only turns the line, and the source does that. `ReferenceGlyphPainter` in the test helpers judges the painters of both renderers.
- **For plan 8.** `BlendMode` and `GradientSpread` are in the primitives, because paintings need them. The paints should use the same types. `COLR` asks for gradients and blending in linear light, whatever the default of a paint is.

## The tolerance

At first, the tolerance was 0.2 pixels. The files of resvg showed that round caps were too small: all points of the lines are on the curve, so an outline always loses area. Error of the coverage as a share of a pixel, against an exact reference, mean square and largest:

| Shape | 0.2 | 0.1 | 0.05 |
| :--- | ---: | ---: | ---: |
| Circle, radius 8 | 0.090 / 0.18 | 0.040 / 0.08 | 0.022 / 0.04 |
| Circle, radius 50 | 0.093 / 0.20 | 0.048 / 0.10 | 0.029 / 0.06 |
| Circle, radius 500 | 0.104 / 0.23 | 0.059 / 0.13 | 0.029 / 0.06 |
| Icons, 24 pixels | 0.047 / 0.19 | 0.030 / 0.11 | 0.014 / 0.06 |
| Curve, line 3 wide | 0.092 / 0.27 | 0.048 / 0.13 | 0.025 / 0.06 |

Frames where everything changes, with 0.1 instead of 0.2, on an Apple M4 Pro, means of two rounds. Both sides are without the change for the reverse of a curve (below), which adds up to 2 % to the instructions of `Icons`:

| Scene | Instructions | One thread of the CPU | GPU |
| :--- | ---: | ---: | ---: |
| `Icons` | +8.8 % | 2.10 → 2.23 ms | 0.591 → 0.646 ms |
| `Dashboard` | +0.7 % | 0.61 → 0.60 ms | 0.458 → 0.457 ms |
| `Map` | +0.1 % | 3.85 → 3.81 ms | 0.925 → 0.924 ms |
| `Moving shapes` | 0 % | 0.87 → 0.85 ms | 0.488 → 0.487 ms |
| `Board` | 0 % | 0.69 → 0.69 ms | 0.369 → 0.369 ms |

Only `Icons` notices it. Unchanged frames are within the noise. The GPU time of `Moving shapes` is from the first round. In the second one, it took 0.590 ms once with 0.1. Something disturbed it: the scene has the same edges with both tolerances. On its own, the work for curves costs more:

| Only the lines or the outline | Instructions | Cycles |
| :--- | ---: | ---: |
| Lines of 74 glyphs, 32 pixels | +31.4 % | +45.7 % |
| Lines of a circle | +8.0 % | +9.7 % |
| Lines of 1000 cubic curves | +29.9 % | +24.0 % |
| Stroke of a circle | +31.6 % | +30.5 % |
| Stroke of 74 glyphs | +17.9 % | +16.7 % |
| Stroke of 1000 cubic curves | +32.0 % | +30.7 % |

- **Memory.** The atlas grows by 2 % at most (`Editor`, `Page`, `List`, `Dashboard` and `Icons`, at 1, 4 and 10 times their size). The edges of `Icons` grow from 104 to 121 KB, those of the others by 10 KB at most.
- **One tolerance for all sizes.** Only small glyphs are finer: 0.05 pixels, and from there it grows to 0.1 at 128 pixels. So a large glyph and the same path as a shape have the same lines.
- **Points beside the curve** were tried: with the same number of lines, the inner points move outwards by 2/3 of the largest distance. At 0.2 this gives the mean error of 0.1 without them (0.050 for the circle of radius 50), but the largest one is 0.14. It is refused. 3 to 4 of 4,000 random curves broke the promise of the tolerance, and the place of a point in a stroke depended on what the view leaves out beside it.
- **A curve and its reverse** get the same points to the last bit, so two shapes with a common edge have no gap there. A curve is always computed from the same one of its ends, and the points are written backwards if needed. In the lines of text, this takes 6 to 8 % more instructions.
- **The shortest line with a direction** is 1/512 of the tolerance, no longer 1/1024. So it is as long as before, and covers a point that was rounded to `float`.

## The view moves no point

At first, a curve with more than 16 equal steps that was not completely in the view was divided at other places than one that was. So the edge of a large shape moved by up to twice the tolerance when a window was scrolled, and a glyph and the same path as a shape could have other lines. Now the points depend on the curve and the matrix alone. A curve stays whole up to 128 steps, and a longer one is always divided at its middle. The view only decides which parts become a single line. Curves that need more than 65,536 lines are the exception: there, the view still decides where most of the lines go.

The five scenes have the same edges and instances as before, and cost the same: instructions between -0.5 and +0.1 % and cycles between -2.0 and +1.0 %, in unchanged frames and in those where everything changes (Apple M4 Pro, one thread, means of two rounds). `Flatten` without a view takes at most 1.4 % longer, with NativeAOT and with the JIT, with and without a profile. Strokes of a chart with 10,000 lines, round joins and caps went from 292 to 350 µs in this mix with a profile (medians, slower in 7 of 8 pairs), but take the same time without one and with NativeAOT. The change does not touch their code, and no cause was found. Curves that are only partly in the view cost something else than before:

| Lines of | Number of lines | Instructions | Cycles |
| :--- | ---: | ---: | ---: |
| 1000 cubic curves, view of 100 × 100 | 16,298 → 24,141 | +8.4 % | -6.5 % |
| The same, 10 times as large, view of 1000 × 1000 | 35,796 → 63,134 | +33.2 % | +20.9 % |
| 74 glyphs, 30 times as large, view of 2000 × 1000 | 1,256 → 1,256 | -31.8 % | -50.3 % |
| A map with 40,000 curves, view of 2000 × 1000 | 44,838 → 45,598 | -19.3 % | -29.7 % |
| A circle, 200,000 pixels, view of 2000 × 1000 | 31 → 80 | -14.3 % | -33.5 % |

The enlarged curves are slower because the view does not cut a curve any more: each one that is partly in the view has all of its points, also far outside. The other cases take fewer cycles, probably because no curve is divided any more to find its part in the view. With 64 steps instead of 128, the enlarged curves would take 18.6 % more instructions, and large curves that can be seen completely would get a few more lines. No scene comes near this case, so it stays at 128.

## Speed next to Skia

On an Apple M4 Pro (ARM64, macOS) and an AMD Ryzen 9 9950X (x64, Windows), each next to SkiaSharp 4.159. The times of the M4 Pro are with the default tolerance of 0.1 pixels. The ones of the Ryzen are older and with 0.2. With 0.1, rows with curves took up to a half longer on the M4 Pro.

| Lines of | M4 Pro | Skia | Ryzen | Skia |
| :--- | ---: | ---: | ---: | ---: |
| 74 glyphs, 13 pixels | 9.4 µs | 31.3 µs | 9.4 µs | 33.9 µs |
| 74 glyphs, 32 pixels | 14.3 µs | 40.9 µs | 12.5 µs | 38.5 µs |
| A circle, 100 pixels | 204 ns | 812 ns | 242 ns | 1002 ns |
| 1000 random cubic curves, 300 pixels | 226 µs | 504 µs | 207 µs | 491 µs |
| A chart with 10,000 lines | 6.1 µs | 53 µs | 2.3 µs | 58 µs |

Skia has no method that gives the lines. Its time is that of `SKPathMeasure`, which makes lines to find a length, with a scale that gives it the same tolerance. For Skia, this is an estimate from a few points of the curve. Here, no line is ever farther away.

| Outline of a stroke | M4 Pro | Skia | Skia, 0.1 pixels | Ryzen | Skia |
| :--- | ---: | ---: | ---: | ---: | ---: |
| A line | 81 ns | 134 ns | | 66 ns | 181 ns |
| A rectangle | 146 ns | 85 ns | | 139 ns | 98 ns |
| A rounded rectangle | 962 ns | 1146 ns | 1149 ns | 820 ns | 1636 ns |
| A circle, 100 pixels | 2.10 µs | 1.15 µs | 2.19 µs | 1.67 µs | 1.48 µs |
| 74 glyphs, 32 pixels | 98 µs | 111 µs | 114 µs | 83 µs | 162 µs |
| 1000 random cubic curves, 300 pixels | 835 µs | 1141 µs | 1357 µs | 794 µs | 1561 µs |
| A chart with 10,000 lines, miter joins | 163 µs | 618 µs | | 211 µs | 683 µs |
| A chart with 10,000 lines, round joins and caps | 196 µs | 921 µs | 918 µs | 210 µs | 1284 µs |
| A circle with dashes | 6.0 µs | 12.0 µs | 12.8 µs | 7.2 µs | 14.6 µs |

As programs call it, the stroker of Skia allows [a quarter of a pixel](https://github.com/google/skia/blob/main/src/core/SkStroke.cpp). This is the column "Skia". In the column beside it, a larger scale gives it our tolerance of 0.1 pixels. Rows without curves do not depend on it.

| Outline of a stroke | M4 Pro, everything | the view | Ryzen, everything | the view |
| :--- | ---: | ---: | ---: | ---: |
| A chart with 100,000 lines | 3.2 ms | 0.88 ms | 3.4 ms | 1.50 ms |
| The same with dashes | 7.0 ms | 0.64 ms | 6.9 ms | 1.5 ms |
| A map with 40,000 cubic curves | 37 ms | 0.34 ms | 35 ms | 0.30 ms |
| The same with dashes | 59 ms | 0.39 ms | 50 ms | 0.36 ms |
| A circle, 200,000 pixels | 81 µs | 0.85 µs | 57 µs | 0.83 µs |
| The same with dashes | 1373 µs | 3.1 µs | 1611 µs | 3.6 µs |

| Is a point inside | M4 Pro | Skia | Ryzen | Skia |
| :--- | ---: | ---: | ---: | ---: |
| A rectangle | 7 ns | 14 ns | 8 ns | 15 ns |
| A circle | 19 ns | 112 ns | 25 ns | 131 ns |
| 74 glyphs, 32 pixels | 1.8 µs | 4.2 µs | 1.5 µs | 5.8 µs |
| 1000 random cubic curves | 15 µs | 33 µs | 16 µs | 67 µs |
| A chart with 10,000 lines | 2.3 µs | 18 µs | 1.6 µs | 15 µs |

| Is a point on a line of 5 pixels | M4 Pro | Skia | Ryzen | Skia |
| :--- | ---: | ---: | ---: | ---: |
| A rectangle | 143 ns | 336 ns | 146 ns | 419 ns |
| A circle | 1.47 µs | 1.48 µs | 1.69 µs | 1.89 µs |
| 74 glyphs, 32 pixels | 7.2 µs | 132 µs | 7.5 µs | 195 µs |
| 1000 random cubic curves | 167 µs | 1301 µs | 185 µs | 1752 µs |
| A chart with 10,000 lines | 87 µs | 704 µs | 158 µs | 856 µs |

Skia has no method for this question, so its time is that of the whole outline for each point.

| Read text of SVG | M4 Pro | Skia | Ryzen | Skia |
| :--- | ---: | ---: | ---: | ---: |
| An icon with two arcs and 70 characters | 0.55 µs | 0.53 µs | 0.53 µs | 0.89 µs |
| 74 glyphs | 45 µs | 63 µs | 51 µs | 262 µs |
| 1000 random cubic curves | 56 µs | 89 µs | 55 µs | 302 µs |
| A chart with 10,000 lines | 190 µs | 242 µs | 197 µs | 817 µs |

| Write text of SVG, with two decimals | M4 Pro | Skia | Ryzen | Skia |
| :--- | ---: | ---: | ---: | ---: |
| An icon with two arcs and 70 characters | 2.3 µs | 5.6 µs | 2.5 µs | 11.2 µs |
| 74 glyphs | 142 µs | 480 µs | 168 µs | 897 µs |
| 1000 random cubic curves | 201 µs | 656 µs | 213 µs | 1143 µs |
| A chart with 10,000 lines | 712 µs | 2061 µs | 755 µs | 3541 µs |

Skia is faster for a rectangle, for which it has a method of its own, and for a single circle. Its outline still has curves, which have to become lines. Neither the flattener nor the stroker allocates memory once they have run a few times.

## Speed without a profile

NativeAOT has no profile of the JIT, so small methods stayed calls in the hot loops. The JIT behaves the same with `DOTNET_TieredPGO=0`. Now the methods that most segments need are always inlined, and what is rare is a method of its own that is not. The machine code showed the calls, and only what helped in a measurement stayed.

**Results on an Apple M4 Pro (ARM64), macOS**, before → after, from one run in turns with a spread mostly below 1 %. "Before" is without this work and without the changes for x64 below, "after" has both and is commit `8435dd2`. The profile is that of a mix of 99 cases:

| Case | JIT with a profile | JIT without a profile | NativeAOT |
| :--- | ---: | ---: | ---: |
| Translate 4 points to `double`, one call | 1.7 → 1.6 ns | 3.4 → 1.6 ns | 4.1 → 1.6 ns |
| Rotate 4 points to `double`, one call | 2.6 → 1.8 ns | 4.1 → 2.6 ns | 4.7 → 2.5 ns |
| `Flatten Text32` | 10.2 → 10.4 µs | 18.1 → 10.8 µs | 24.9 → 10.8 µs |
| `Flatten Polyline` | 7.8 → 5.5 µs | 8.3 → 5.2 µs | 8.0 → 5.3 µs |
| `Stroke Rect` | 167 → 166 ns | 189 → 160 ns | 200 → 163 ns |
| `Stroke Text32` | 94 → 90 µs | 103 → 89 µs | 110 → 89 µs |
| `Stroke Polyline` | 303 → 273 µs | 368 → 290 µs | 387 → 279 µs |
| `Dashes Rect` | 1.19 → 1.21 µs | 1.55 → 1.24 µs | 1.53 → 1.18 µs |
| `Dashes Circle` | 3.67 → 3.57 µs | 4.38 → 3.60 µs | 4.57 → 3.60 µs |
| `Dashes Text32` | 175 → 166 µs | 195 → 166 µs | 204 → 166 µs |
| `Dashes Cubics` | 3.16 → 3.09 ms | 3.77 → 3.16 ms | 3.99 → 3.11 ms |
| `View Polyline` | 116 → 109 µs | 147 → 111 µs | 155 → 107 µs |
| `Contains Text32`, 16 points | 55 → 37 µs | 71 → 36 µs | 79 → 36 µs |
| `Contains Polyline`, 16 points | 169 → 37 µs | 179 → 35 µs | 170 → 36 µs |
| `Transform Text32`, a new path | 7.4 → 2.3 µs | 9.1 → 2.4 µs | 8.8 → 2.3 µs |
| `Measure Text32`, `PathMeasure` | 51 → 43 µs | 50 → 45 µs | 55 → 43 µs |
| `Points Text32`, 16 points | 669 → 632 ns | 866 → 623 ns | 879 → 640 ns |
| `Points Polyline`, 16 points | 231 → 211 ns | 384 → 271 ns | 379 → 306 ns |
| `Parse Text32`, SVG | 54 → 50 µs | 63 → 54 µs | 67 → 50 µs |
| `Tile Star768` | 10.7 → 10.4 µs | 12.6 → 11.1 µs | 13.1 → 11.4 µs |
| `Tile Text32` | 23.8 → 23.5 µs | 31.7 → 24.0 µs | 38.9 → 24.1 µs |
| 100 circles in a `TileBatch` | 81 → 81 µs | 91 → 84 µs | 96 → 84 µs |
| `Color.Lerp` in linear light | 1.1 → 1.1 ns | 3.0 → 1.8 ns | 2.8 → 1.2 ns |
| `Color.ToOklab` | 6.1 → 6.1 ns | 8.0 → 6.1 ns | 8.2 → 6.1 ns |
| 79 cases of paths, tiles and colors, geometric mean | 1 → 0.91 | 1.19 → 0.94 | 1.24 → 0.92 |

The code without a profile grew from 10.2 to 13.4 KB for the flattener, from 42.6 to 50.6 KB for the stroker with its dashes, from 2.8 to 4.8 KB for the hit tests, from 5.3 to 7.4 KB for `PathMeasure`, from 6.6 to 10.7 KB for reading SVG, and from 12.4 to 12.7 KB for the tiles. That is all code these classes need for the 99 cases.

**How to measure.** `src/XenoAtom.Drawing.Benchmarks.Native` does all kinds of paths, tiles, colors and files in turns, so that the profile is that of a mix. From the folder `src`:

```sh
dotnet run -c Release --project XenoAtom.Drawing.Benchmarks.Native                      # the JIT with a profile
DOTNET_TieredPGO=0 dotnet run -c Release --project XenoAtom.Drawing.Benchmarks.Native   # without; in PowerShell: $env:DOTNET_TieredPGO = 0
dotnet publish -c Release XenoAtom.Drawing.Benchmarks.Native -p:PublishAot=true --use-current-runtime -o <folder>
```

After `--`, a number gives the rounds, and parts of names choose the cases: `-- 40 Stroke Dashes`. The whole name of a case chooses only this case. To compare two versions, build each into a folder of its own and run both in turns, at least three times, with nothing else running.

With many cases in one process, the profile is that of all of them, which hides what it does for a single one. For one case, set `DOTNET_TC_CallCountingDelayMs=0`: otherwise its code can stay in the first tier for seconds. With a profile, one process for each case, before → after:

| Case | Time | Case | Time |
| :--- | ---: | :--- | ---: |
| `Flatten Text32` | 9.91 → 10.0 µs | `Points Cubics` | 1408 → 1377 ns |
| `Stroke Rect` | 149 → 149 ns | `Points Polyline` | 195 → 213 ns |
| `Dashes Rect` | 1276 → 1209 ns | `Parse Icon` | 630 → 587 ns |
| `Dashes Cubics` | 2.80 → 2.75 ms | `Parse Cubics` | 63.0 → 59.5 µs |
| `Contains Circle` | 385 → 317 ns | `Tile Star768` | 10.5 → 9.84 µs |
| `Contains Text32` | 51.0 → 27.9 µs | `Tile Text32` | 22.1 → 21.9 µs |
| `Contains Polyline` | 137 → 35.6 µs | `Lerp Linear` | 1.30 → 1.29 µs |

**Dashes of long paths in a view** came last, in `2be97e7`, so they are not in the tables above. The mix hid that a chart with 10,000 lines, of which a part is in the view, took 1.55 times as long without a profile of this case. Each hidden line went through four methods, only to get its length, and that was two thirds of the time. Now a line that is on one side of the view adds its length and nothing else, and the methods for the others take a line without a call:

| Case | JIT with a profile, alone | JIT without a profile | NativeAOT |
| :--- | ---: | ---: | ---: |
| `Tile DashesInPart` | 228 → 122 µs | 253 → 132 µs | 203 → 129 µs |
| `View dashes Polyline` | | 211 → 98 µs | 168 → 99 µs |
| `Dashes Text32` | | 160 → 152 µs | 159 → 151 µs |
| `Dashes Polyline` | | 530 → 493 µs | 517 → 491 µs |
| `Dashes Rect` | | 1230 → 1172 ns | 1173 → 1150 ns |

In `TileBenchmarks`, with one process for each case, without a profile: `Tile(DashesInPart)` 241 → 127 µs and `Tile(Mix)` 395 → 284 µs. With one: 155 → 116 µs and 294 → 254 µs.

**Not in these numbers:** since `0270fc5`, a curve and its reverse get the same points, which costs 6 to 8 % more instructions for text.

Where code and arrays are in memory matters too. `Stroke Circle` took 1.3 times as long in two builds of NativeAOT with the same code for strokes, and transforming 1000 points to `double` takes 15 or 23 µs in processes of the same build. So look at several cases, and at the JIT and NativeAOT.

`DOTNET_TieredCompilation=0`, `DOTNET_JitDisasm='*'`, `DOTNET_JitDisasmAssemblies=XenoAtom.Drawing.Primitives` and `DOTNET_JitStdOutFile=<file>` write the machine code that the JIT makes without a profile. It names the method of each call. NativeAOT keeps more small calls than the JIT without a profile, so its code has to be read as well: `ilc` takes the same two options with `--codegenopt:JitDisasm=...` and `--codegenopt:JitStdOutFile=...`, and writes code for x64 on a Mac too (`--targetos:windows --targetarch:x64`).

**The test.** `Paths_CallNoSmallMethods` reads the machine code of the JIT without tiers for flattening, strokes, hit tests, `PathMeasure` and SVG. A method that is marked with `AggressiveInlining` is never called, and neither is another one of up to 60 bytes of IL, unless it is on a short list of those that are rare or gave nothing. Large methods may become calls in a new version of .NET without a failure. On x64, the runtime makes all calls through a register once an address is too far away for 32 bits, and the JIT then writes them in another way: one more test sets `DOTNET_JitEnableOptionalRelocs=0`, which does this always. All of them pass in the CI, on x64 and ARM64. The same rules were checked once by hand on the code of NativeAOT for x64, for Linux and Windows, with and without AVX2.

**What stays a call on ARM64**, because inlining it gave nothing: `StrokeOutline.AddPiece` (4 KB more), `StartPart`, the runs of lines and the full buffer of the flattener (1 KB), `PathMeasure.GetCubic`, `StrokeCurve.GetTangent`, `TileBuilder.Walk` and `ColorSpaces.FromOklab`. A line is not a case of the `switch` in `PathWinding`: with the curves inside of the loop and the line behind the jump, a long polyline was up to 40 % slower, when polylines still went through this loop.

**What is still slower than before with a profile**, without one and with NativeAOT: points on a long polyline (1.17 and 1.33 times, and 1.10 with a profile of only this case), reading long SVG paths (up to 1.15), a rectangle to flatten (1.16 and 1.21, which is 2 to 3 ns), the bounds of four points and their scaling or rotation (up to 1.3, below 1 ns for a call), and `Color.Lerp` in linear light (1.7 and 1.15, also below 1 ns). `Color.FromSrgbF32` takes 1.16 times as long with NativeAOT, now as before, because of `Math.Pow`. Writing SVG takes 1.6 to 1.9 times as long, in the code of .NET that formats numbers. Decoding JPEG takes 1.15 times as long in its large kernels, with a spread of 6 %. All other cases stay below 1.1. The rows of colors, bitmaps and PNG never needed a profile.

A change has to be good for ARM64 and x64, or it has its reason in the source.

## Speed on x64

Measured on an AMD Ryzen 9 9950X (Zen 5) with Windows 11, after the changes of the section above except for those of the tiles, `Color.ToOklab`, `Color.Lerp` and the dashes of long paths in a view, which came later. Before → after, as the low quartile of processes that ran in turns:

| Case | JIT | JIT without a profile | JIT without AVX-512 | NativeAOT, without AVX2 |
| :--- | ---: | ---: | ---: | ---: |
| `Flatten Polyline`, 10,000 lines | 4.3 → 2.4 µs | 4.3 → 2.3 µs | 4.3 → 2.5 µs | 6.0 → 3.9 µs |
| `Contains Polyline`, 16 points | 98 → 19.0 µs | 119 → 18.4 µs | 123 → 23.8 µs | 101 → 33 µs |
| `Transform Circle`, a new path | 58 → 25.8 ns | 80 → 40 ns | 50 → 26.5 ns | 98 → 45 ns |
| `Transform Text32` | 6.8 → 1.9 µs | 8.2 → 2.4 µs | 5.6 → 2.0 µs | 10.3 → 3.1 µs |
| `Transform Cubics` | 6.6 → 3.1 µs | 8.5 → 3.2 µs | 5.8 → 3.1 µs | 10.5 → 3.8 µs |
| `Measure Text32`, `PathMeasure` | 55 → 48 µs | 58 → 52 µs | 66 → 52 µs | 74 → 66 µs |
| `Measure Cubics` | 297 → 264 µs | 349 → 274 µs | 312 → 254 µs | 362 → 365 µs |
| `Points Text32` | 953 → 704 ns | 836 → 767 ns | 957 → 734 ns | 954 → 884 ns |
| `Points Cubics` | 1.8 → 1.3 µs | 1.5 → 1.4 µs | 1.9 → 1.4 µs | 1.7 → 1.6 µs |
| `Dashes Circle` | 4.1 → 3.9 µs | 4.3 → 4.1 µs | 4.4 → 4.3 µs | 5.1 → 4.9 µs |
| `Dashes Text32` | 190 → 173 µs | 196 → 180 µs | 205 → 193 µs | 247 → 226 µs |
| `Dashes Cubics` | 3.5 → 3.3 ms | 3.6 → 3.3 ms | 3.6 → 3.4 ms | 4.0 → 3.9 ms |
| `Parse Icon`, SVG | 698 → 602 ns | 621 → 573 ns | 706 → 615 ns | 737 → 648 ns |
| `Parse Text32`, SVG | 63 → 54 µs | 60 → 54 µs | 66 → 54 µs | 62 → 55 µs |

Everything else is within the noise: flattening of curves, strokes without dashes, hit tests of curves and of strokes, writing SVG. The same process gives numbers within 1 %, but one process in five is 1.1 to 1.9 times slower as a whole, so a comparison needs several of them. Below 4 % nothing is proven.

What helped, and why:

- **Runs of lines.** A long polyline spent its time in the loop over the verbs. `VerbHelper` finds how many lines follow each other, 16 to 64 verbs at a time. The flattener takes their points at once. The hit test jumps over the lines that stay above or below the point, four at a time with `PointKernels.CountOnSide`, and does with the others what it did before. On x64, one instruction makes bits of a comparison. ARM64 narrows the lanes until all fit into one register, and gains as much: `Contains Polyline` went from 120 to 34 µs there. Eight points at a time gave nothing more.
- **A choice before the loop, not in it.** A hit test looks for runs of lines only at the start of a path. To look for them between all verbs made text 9 to 18 % slower, and 8 % when both loops were in one method. So they are two methods.
- **No value that is written in halves and read as a whole.** x64 cannot forward two writes of 8 bytes to a read of 16 or 32 bytes: the read waits until both are in the cache. `StrokeSpace.Normalize` did this to the direction of each curve, because of a call for tiny vectors that is hardly ever made.
- **The bounds of a new path** are a loop over vectors instead of `Math.Min` and `Math.Max` for each number, which cost nine instructions on x64 because of NaN.
- **The length of a curve** takes the square roots of its samples with 256 bits. The sum has the same order, so the result is the same.

What did not help and is not in the code:

- **`AddPiece` inlined**, for all pieces or only for lines. With a profile nothing changes. Without one, lines are 2 to 6 % faster and dashes in a view 5 to 9 % slower. It stays a call, as `StartPart` and the others on ARM64.
- **`MinNative` and `MaxNative`** in the count of the lines of a curve, in `IsNear` and in `AddPiece`: 0.98 to 1.03.
- **Vectors for the test of a line against the view** of a stroke with dashes: 0.98 to 1.01.
- **256 bits for the samples of the flattener.** The `float` sums would have another order, and so other results.
- **Counting the first eight lines one by one** before the flattener looks for a long run. It adds five instructions to each line on ARM64, and nothing is faster on x64.

`gpt-6.3-astra` reviewed these changes and compared them with the code of before, with and without vectors. It found the values that were not equal to themselves (plan 1), and two places where a `NaN` has other bits than before. Those stay: nothing says which `NaN` a sum gives. To find such faults, run the tests of the primitives also with `DOTNET_TieredCompilation=0`, where the JIT optimizes everything at once, and with `DOTNET_PreferredVectorBitWidth=100` (hexadecimal), which is what some processors of Intel choose.

A line of a stroke takes 10 ns when the line before had the same turn, and 24 to 28 ns in a zigzag. Mispredicted branches are about 4 ns of it, the rest is the work of the join.

**On ARM64**, these changes were measured afterwards, against the primitives without them. All of them stay, for all platforms: the geometric mean of 52 cases is 0.92, with a profile, without one and with NativeAOT. New paths with curves take 0.27 to 0.63 times as long, `Flatten Polyline` 0.70, dashes of curves 0.92 to 0.99, reading SVG 0.89 to 1.01, and colors to sRGB 0.87 to 0.91. Text to flatten takes the same time. Two things cost a little: a rectangle takes up to 0.6 ns more to flatten, because the flattener looks at eight verbs before it counts lines, and with NativeAOT a point of `PathMeasure` on a polyline takes 2.7 ns more, but not with the JIT. A hit test of a path without many lines pays up to 2 ns for the question whether it has them.

## Tests

Random curves of all sizes, from 0.01 to 100,000 pixels, pass the verifier. Degenerate curves: equal points, points on a line, cusps, loops, NaN, infinity, $10^{300}$. Contours that repeat each other many times, and huge coordinates, stay within stated limits of time and winding.

Strokes have a slow reference of their own, written from the definition: the area of each piece, of each join, cap and dash, in the space of the path, united and then transformed. The distance to the curve would only describe round caps and joins, and no stroke with an uneven scale. Compare inside and outside as well as pictures. Everything also without hardware intrinsics.

## Not in this plan

Boolean operations on paths. They are useful for a design tool, not for an interface. Tiles belong to plan 4.
