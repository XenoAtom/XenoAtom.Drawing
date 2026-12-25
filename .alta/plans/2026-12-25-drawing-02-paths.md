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
- [x] Benchmarks against SkiaSharp for flattening and stroking (in the benchmark project only), numbers in `doc/paths.md`.
- [x] `doc/paths.md`, and the review, in two rounds.

## Decisions on the way

- **The budget.** A shape may be 0.25 pixels away from the exact one. Curves that become lines get 0.2 (`PathFlattener.DefaultTolerance`), and the outline of a stroke gets the same 0.2, not both. Arcs that become curves need $4.25 \cdot 10^{-6}$ of their radius. The rest is for the renderer: two bytes per coordinate of a tile are 1/4096 of a pixel or better.
- **Flattening** gives lines directly. The bend of the curve places the points, a bound proves each line, and a line that fails is divided. A sink gets batches of `PointF64`: the renderer converts them to `float` in one step.
- **The verifier** decides the Fréchet distance, which is stricter than the distance in both directions: it also finds lines in the wrong order.
- **The view.** `Flatten` and `PathStroker.Stroke` have overloads with a rectangle. In `Flatten`, a piece of a curve outside of it becomes one line. A stroke is a sum of pieces between ribs, so the stroker can end a contour at the last rib that is seen and go on at the next one, and nothing changes in the view. A closed contour then needs a second round up to the first gap. The path is compared with the view after the whole matrix, where the reach of the stroke (its width, the miter limit, the caps) is an ellipse. An inverse of the matrix would fail for matrices that are nearly singular.
- **Dashes with a view.** The end of a dash is computed from the number of patterns before it, not added to the last one, so that jumping over a million dashes gives the same numbers as walking. The limit of 262,144 dashes and gaps counts what is near the view.
- **Strokes** are made of pieces that all turn the same way, so the winding is 1 or more inside, 0 outside, and never negative. A renderer that needs two neighboring winding numbers for exact areas has them, except where a stroke covers itself: at the inner side of tight bends, at some joins, and where the path crosses itself.
- **Uneven scales.** The path gets the largest scale, the outline is made there, and the rest of the matrix transforms it. No distance grows, so the tolerance holds.
- **Cusps** count as round, with any join: this is where the outline goes when a bend gets tighter and tighter until it is a cusp. Skia does the same.
- **Limits** of time and memory are in `doc/paths.md`. Without them, a fuzzer found inputs that did not end.
- **`GeometryPath.ContentComparer`** takes the place of a hash as a property: it compares the content too, so that equal hashes do no harm. `IsConvex` looks at the control points and can say no for a curve that is convex.
- **Lists.** `PathBuilder` has two `UnsafeList<T>` of `XenoAtom.Collections`: as fast as arrays of its own. `PathStroker` has no object, so each thread keeps its lists (`StrokeLists`). With arrays of the shared pool, a stroke of one line took 82 ns, with kept lists 64 ns; from four lines on there is no difference. Lists with more than 16,384 points are given up after 1000 strokes that did not need them. `PathFlattener` has no list: it writes into 256 points on the stack and gives them to the sink when they are full.
- **Hit testing** needs no equations. A curve is divided in halves until the point is outside of the box around its control points; then only its ends count. The halves share their ends, so the winding is right whatever the rounding does, and two shapes with the same curve never both contain a point. `StrokeContains` is the stroker with a view that is a single point, and a sink that counts the winding, so it cannot disagree with the outline. Its tolerance is 1/4096 of the width.
- **SVG syntax.** `TryParse` gives the path up to the first error, never null, so that a program that shows files does what SVG says without a second method. The grammar is that of SVG 2 and of the tests of the W3C: `5.` is an error, which SVG 1.1 and Skia allow. A number that is infinite is an error too, so a path from a text is always finite. Numbers with up to 19 digits whose digits and power of ten are both exact need one division or multiplication, and `double.Parse` reads the others. Of 488 texts from the tests of the W3C and of resvg, Skia reads 482 in the same way; the other 6 end with `5.` or have no `M` at the start.
- **The review by codex** found 26 faults, each with a test, 7 in paths, 10 in strokes and 9 in the references: a stack overflow of the flattener, limits that a view could pass, two bounds of the stroker that were too small, turns next to the ends of a curve that a wide stroke missed, and numbers near the ends of the range of `double`. Two changes are refused: they gave every line a direction, however short. A square whose end misses its start by $10^{-14}$ pixels then had a spike of 14 pixels. A line shorter than 1/1024 of the tolerance makes no corner now, which covers points that come from `float`. Skia has a limit of the same size. The better bounds cost no speed, except 4 % for very wide strokes.
- **The last review by codex** looked at the views, hit tests, lengths and the SVG syntax, and proved 19 faults with tests: 10 in strokes and dashes, 3 in hit tests, 6 in lengths, none in the SVG syntax. The ones that matter most: wide dashes without caps became one solid line, a view at a grazing line walked over 100 million dashes, a point on an edge that two curves share could be in neither shape, and a short way back at the end of a curve was missing in its length. Three and a half are refused, because they cost speed or state for numbers that nobody uses: dashes on lines longer than $10^{300}$, hit tests of curves smaller than $10^{-307}$, and the last bit of an edge beside a hidden corner, which made hit tests of long polylines a third slower. A `PathMeasure` takes 6 to 39 % longer to make now, for lengths that are right.
- **Slow curves by chance.** Lines and curves share the method that adds a piece of an outline. When a program draws many straight strokes first, the profile of the JIT says that the calls for curves are rare, and it does not inline them. Curves were then 40 to 60 % slower, in some runs and not in others, because the moment of the profile is chance. `GetNormal` and `GetSide` are always inlined now, and the slow runs are gone. A benchmark with only one kind of path does not show this: mix them.
- **Two more faults of strokes**, found by fuzzers while the view was made. A curve whose last control point is its end stops there, and a rounding error of its speed looked like a turn just before: 6 % of such cubics got a half circle at the wrong side. The more exact inflections from the review caused it. The first fix looked at the size of the error and still missed 1 of 5000. Now the curve knows that its speed is exactly 0 there, and that it has no inflection. And 1 of 1000 random curves ran out of pieces at tolerances far below a pixel, which left the rest of the curve without a proof. A curve can now have 16 times the pieces that it asks for; none of 100,000 needed more.
- **What the tests of strokes cannot decide.** Random strokes are compared with `StrokeReference` point by point. In 144,000 rounds with new seeds, one failed: a corner where two edges of one wide stroke cross. Each edge is within the tolerance there, but the corner is 1.5 times as far. The docs say it.
- **Machine code.** The speed in this plan is measured on ARM64 only. This Mac cannot run x64, so its code is only read, as the compiler of NativeAOT gives it without AVX. `Math.Min` and `Math.Max` were more than a quarter of the 513 instructions that prove a piece of a stroke, and most of the test whether a curve is in the view. `MinNative` and `MaxNative` took their place where all numbers are finite. The proof of the edges and the length of a curve use no stack on Linux. The large methods, such as `AddCurve` and `FlattenByBend`, keep some numbers there.
- **Glyphs.** A `GlyphSource` is a font with its axes and palette. The size is in the `GlyphRun`, so that 12 pixels with a scale of 2 and 24 pixels share what a renderer keeps, and an animated size makes no new sources. The reference is the identity of a source, and caches hold it weakly. A painting is a visitor, `IGlyphPainter`. Its linear gradient has two points: the third one of `COLR` only turns the line, and the source does that. `ReferenceGlyphPainter` in the test helpers judges the painters of both renderers.
- **For plan 8.** `BlendMode` and `GradientSpread` are in the primitives, because paintings need them. The paints should use the same types. `COLR` asks for gradients and blending in linear light, whatever the default of a paint is.

## Speed without a profile

NativeAOT has no profile of the JIT, so small methods stayed calls in the hot loops. The JIT behaves the same with `DOTNET_TieredPGO=0`. Now the methods that most segments need are always inlined, and what is rare is a method of its own that is not. The machine code showed the calls, and only what helped in a measurement stayed.

**Results on an Apple M4 Pro (ARM64), macOS.** The first column is the JIT with a profile before all changes, which is the goal. The others are before → after. The rows come from several runs, which differ by up to 3 %:

| Case | JIT with a profile, before | JIT without a profile | NativeAOT |
| :--- | ---: | ---: | ---: |
| Translate 4 points to `double`, one call | 1.6 ns | 3.4 → 1.6 ns | 4.3 → 1.6 ns |
| Rotate 4 points to `double`, one call | 1.9 ns | 4.1 → 2.6 ns | 4.8 → 2.6 ns |
| `Flatten Text32` | 10.3 µs | 18.5 → 10.7 µs | 24.3 → 10.8 µs |
| `Stroke Rect` | 176 ns | 189 → 161 ns | 198 → 161 ns |
| `Stroke Text32` | 95 µs | 103 → 96 µs | 109 → 95 µs |
| `Stroke Polyline` | 304 µs | 372 → 285 µs | 386 → 276 µs |
| `Dashes Rect` | 1.23 µs | 1.57 → 1.20 µs | 1.53 → 1.20 µs |
| `Dashes Circle` | 3.73 µs | 4.41 → 3.82 µs | 4.58 → 3.73 µs |
| `View Polyline` | 114 µs | 147 → 109 µs | 154 → 110 µs |
| `Contains Text32`, 16 points | 56 µs | 71 → 35 µs | 79 → 36 µs |
| `Contains Polyline`, 16 points | 163 µs | 179 → 127 µs | 169 → 125 µs |
| `Points Text32`, `PathMeasure` | 640 ns | 771 → 586 ns | 796 → 579 ns |
| `Points Polyline`, `PathMeasure` | 244 ns | 374 → 285 ns | 367 → 276 ns |
| `Measure Polyline`, `PathMeasure` | 144 µs | 136 → 111 µs | 133 → 105 µs |
| `Parse Text32`, SVG | 52 µs | 64 → 61 µs | 65 → 58 µs |
| `Parse Polyline`, SVG | 208 µs | 236 → 232 µs | 259 → 233 µs |

The code without a profile grew from 4.4 to 6.3 KB for the flattener, from 35.9 to 40.7 KB for the stroker, and from 2.8 to 5.1 KB for the hit tests. `PathMeasure` has 1.7 KB more, and reading SVG 4.1 KB.

**How to measure.** `src/XenoAtom.Drawing.Benchmarks.Native` does all kinds of paths, tiles, colors and files in turns, so that the profile is that of a mix. From the folder `src`:

```sh
dotnet run -c Release --project XenoAtom.Drawing.Benchmarks.Native                      # the JIT with a profile
DOTNET_TieredPGO=0 dotnet run -c Release --project XenoAtom.Drawing.Benchmarks.Native   # without; in PowerShell: $env:DOTNET_TieredPGO = 0
dotnet publish -c Release XenoAtom.Drawing.Benchmarks.Native -p:PublishAot=true --use-current-runtime -o <folder>
```

After `--`, a number gives the rounds, and parts of names choose the cases: `-- 40 Stroke Dashes`. To compare two versions, build each into a folder of its own and run both in turns, at least three times, with nothing else running. Where NativeAOT puts the code matters too: `Stroke Circle` took 1.3 times as long in two builds with the same code for strokes. So look at several cases, and at the JIT and NativeAOT.

`DOTNET_TieredCompilation=0`, `DOTNET_JitDisasm='*'`, `DOTNET_JitDisasmAssemblies=XenoAtom.Drawing.Primitives` and `DOTNET_JitStdOutFile=<file>` write the machine code that the JIT makes without a profile. It names the method of each call.

**What stays a call on ARM64**, because inlining it gave nothing: `StrokeOutline.AddPiece` (4 KB more), `StartPart`, the runs of lines and the full buffer of the flattener (1 KB). A line is not a case of the `switch` in `PathWinding.GetWinding`: with the curves inside of the loop and the line behind the jump, a long polyline was up to 40 % slower.

**What is still slower without a profile:** dashes of curves take 1.07 to 1.09 times as long as before with a profile, points on a long polyline 1.17 times, and reading SVG 1.0 to 1.3 times, where two builds of the same code already differ by up to 15 %. Writing SVG takes 1.6 to 1.7 times as long, in the code of .NET that formats numbers.

**To check on x64**, where nothing of this was measured. It has 16 vector registers and not 32, no register for a `double` survives a call on Linux, and on Windows a point goes to a method through memory. So a call costs more there, and so does a large method that runs out of registers:

- `AddPiece`, `StartPart` and the other calls above.
- The hit tests, for lines and for curves.
- All of it without AVX2, which NativeAOT does not use by default.

A change has to be good for both, or it has its reason in the source.

## Tests

Random curves of all sizes, from 0.01 to 100,000 pixels, pass the verifier. Degenerate curves: equal points, points on a line, cusps, loops, NaN, infinity, $10^{300}$. Contours that repeat each other many times, and huge coordinates, stay within stated limits of time and winding.

Strokes have a slow reference of their own, written from the definition: the area of each piece, of each join, cap and dash, in the space of the path, united and then transformed. The distance to the curve would only describe round caps and joins, and no stroke with an uneven scale. Compare inside and outside as well as pictures. Everything also without hardware intrinsics.

## Not in this plan

Boolean operations on paths. They are useful for a design tool, not for an interface. Tiles belong to plan 4.
