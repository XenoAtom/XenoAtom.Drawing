# Paths and strokes

A path is an outline of lines and curves. `XenoAtom.Drawing.Primitives` makes paths, turns their curves into lines, and makes the outline of a stroke. It draws nothing itself: a renderer, or your own code, takes the lines.

```csharp
GeometryPath leaf = new PathBuilder()
    .MoveTo(new(0, 50))
    .QuadraticTo(new(50, 0), new(100, 50))
    .QuadraticTo(new(50, 100), new(0, 50))
    .Close()
    .Build();

var dashed = new Stroke(4) { Cap = LineCap.Round, Join = LineJoin.Round, Dashes = [12, 8] };
GeometryPath outline = PathStroker.Stroke(leaf, dashed, Matrix3x2F64.CreateScale(2), tolerance: 0.2);
```

## The types

| Type | What it is |
| :--- | :--- |
| `PathBuilder` | Makes a path from lines, curves, arcs and simple shapes. `Clear` it to use it again |
| `GeometryPath` | The path. It never changes, and all threads can use it |
| `PathVerb` | What a step of a path does: move, line, quadratic curve, cubic curve, close |
| `FillRule` | What is inside of a path that crosses itself |
| `PathShape` | A simple shape that a path has: a line, a rectangle, a rounded rectangle, an ellipse |
| `Stroke` | The width of a line, its joins, its ends and its dashes |
| `PathFlattener` | Gives the lines of a path to a sink |
| `PathStroker` | Gives the outline of a stroke to a sink, or makes a path of it |
| `ILineSink` | What takes the lines. You can write one |

## Paths

- A path has any number of **contours**. `MoveTo` starts one, and `Close` joins its end with its start. What follows `Close` without a `MoveTo` starts at the same point again.
- To fill a path, every contour counts as closed. For a stroke, an open contour has two ends.
- `ArcTo` is the arc of SVG, from the current point to another one. `ArcAround` takes a center and angles. Arcs become cubic curves, which are at most $4.25 \cdot 10^{-6}$ of the radius away: a hundredth of a pixel for a radius of 2000 pixels.
- `Bounds` is exact for curves: their control points can be outside. It has no space for a stroke.
- `Shape` finds a simple shape also when lines made it, or when a transform kept it. A renderer has a faster way for these.
- Two paths are equal if they are the same object. `GeometryPath.ContentComparer` compares the verbs and the points, for a cache.
- A path with a point that is infinite or `NaN` draws nothing. `IsFinite` tells it.

## Lines instead of curves

A renderer fills lines. `PathFlattener` gives them, after a matrix, to a sink:

```csharp
var counter = new LineCounter();
PathFlattener.Flatten(leaf, Matrix3x2F64.CreateScale(2), PathFlattener.DefaultTolerance, ref counter);

struct LineCounter : ILineSink
{
    public int Count;

    public void BeginContour(PointF64 start) { }
    public void AddLines(scoped ReadOnlySpan<PointF64> points) => Count += points.Length;
    public void EndContour(bool isClosed) => Count += isClosed ? 1 : 0;
}
```

**The tolerance is a promise.** No point of a curve is farther from its lines, and no point of the lines is farther from the curve. It counts after the matrix, so for a matrix that gives pixels it is a part of a pixel. `PathFlattener.DefaultTolerance` is 0.2 pixels. A test proves the promise for random and for degenerate curves, by dividing each curve until its control points leave no doubt.

- A sink that is a struct is the fastest: the compiler makes code for it alone.
- A path that is needed only once can go from the builder to the flattener or the stroker, without `Build`.
- With a `view`, a piece of a curve outside of it becomes a single line. Nothing changes inside.

## Strokes

- The width is in the space of the path. A matrix that scales the path makes its line wider too, and an uneven scale makes it wider in one direction only.
- A **miter** longer than `MiterLimit` times the width becomes a bevel, as in SVG.
- `Dashes` has a dash, a gap, a dash, a gap... in the unit of the path. An odd number of lengths is used twice. Each contour starts with `DashOffset`. A dash of length 0 is a dot with round caps.
- A contour without a length is a dot with round caps, a square with square caps, and nothing without caps.
- The tolerance is the same promise for each edge of the outline. Where two edges cross, the corner between them can be farther from its place, because both can be wrong.
- Fill the outline with `FillRule.NonZero`. It overlaps itself, for example where a stroke crosses itself, but never turns its direction.

## Limits

They keep the time and the memory small for any input. Nothing hangs or throws because a number is huge, tiny, infinite or `NaN`.

| What | Limit |
| :--- | :--- |
| Lines of a curve | 65,536: enough for the tolerance up to a size of a billion times the tolerance |
| Lines on each side of the stroke of a curve | Enough up to a size, or a width, of a hundred million times the tolerance |
| Dashes and gaps of a contour | 262,144. With more, the line is solid |
| Size of a path with a stroke | $10^{70}$. A larger one has no outline |

## Speed

On an Apple M4 Pro, with a tolerance of 0.2 pixels, next to SkiaSharp 4.159:

| Lines of | Time | Skia |
| :--- | ---: | ---: |
| 74 glyphs, 13 pixels | 6.9 µs | 27.0 µs |
| 74 glyphs, 32 pixels | 9.6 µs | 31.8 µs |
| A circle, 100 pixels | 177 ns | 821 ns |
| 1000 random cubic curves, 300 pixels | 167 µs | 373 µs |
| A chart with 10,000 lines | 7.5 µs | 53 µs |

Skia has no method that gives the lines. Its time is that of `SKPathMeasure`, which makes lines to find a length.

| Outline of a stroke | Time | Skia |
| :--- | ---: | ---: |
| A line | 80 ns | 134 ns |
| A rectangle | 140 ns | 85 ns |
| A rounded rectangle | 860 ns | 1178 ns |
| A circle, 100 pixels | 1.40 µs | 1.07 µs |
| 74 glyphs, 32 pixels | 79 µs | 115 µs |
| 1000 random cubic curves, 300 pixels | 772 µs | 1188 µs |
| A chart with 10,000 lines, miter joins | 169 µs | 618 µs |
| A chart with 10,000 lines, round joins and caps | 231 µs | 960 µs |
| A circle with dashes | 5.5 µs | 11.8 µs |

The outline of Skia still has curves, which have to become lines, and it has a method of its own for a rectangle. Neither the flattener nor the stroker allocates memory once they have run a few times.
