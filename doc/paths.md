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
GeometryPath outline = PathStroker.Stroke(leaf, dashed, Matrix3x2F64.CreateScale(2), tolerance: 0.1);
```

## The types

| Type | What it is |
| :--- | :--- |
| `PathBuilder` | Makes a path from lines, curves, arcs and simple shapes. `Clear` it to use it again |
| `GeometryPath` | The path. It never changes, and all threads can use it |
| `PathVerb` | What a step of a path does: move, line, quadratic curve, cubic curve, close |
| `FillRule` | What is inside of a path that crosses itself |
| `SweepDirection` | The way that `ArcTo` goes around its ellipse |
| `PathShape` | A simple shape that a path has: a line, a rectangle, a rounded rectangle, an ellipse |
| `Stroke` | The width of a line, its joins, its ends and its dashes |
| `PathFlattener` | Gives the lines of a path to a sink |
| `PathStroker` | Gives the outline of a stroke to a sink, or makes a path of it |
| `ILineSink` | What takes the lines. You can write one |

## Paths

- A path has any number of **contours**. `MoveTo` starts one, and `Close` joins its end with its start. What follows `Close` without a `MoveTo` starts at the same point again.
- To fill a path, every contour counts as closed. For a stroke, an open contour has two ends.
- `ArcTo` is the arc of SVG, from the current point to another one, with its angle in radians. `ArcAround` takes a center and angles. Arcs become cubic curves, which are at most $4.25 \cdot 10^{-6}$ of the radius away: a hundredth of a pixel for a radius of 2000 pixels.
- `AddRect`, `AddRoundedRect` and `AddEllipse` add the outline that SVG has for these shapes, clockwise. A rectangle starts at the left end of its upper edge, and an ellipse at its right end. That is where the dashes of a stroke start.
- `Bounds` is exact for curves: their control points can be outside. It has no space for a stroke.
- `Shape` finds a simple shape also when lines made it, or when a transform kept it. A renderer has a faster way for these.
- Two paths are equal if they are the same object. `GeometryPath.ContentComparer` compares the verbs and the points, for a cache.
- A path with a point that is infinite or `NaN` draws nothing. `IsFinite` tells it. A `MoveTo` at the end, with nothing after it, does not count.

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

**The tolerance is a promise.** The lines follow the curve in order. No point of a curve is farther from its lines, and no point of the lines is farther from the curve. It counts after the matrix, so for a matrix that gives pixels it is a part of a pixel. `PathFlattener.DefaultTolerance` is 0.1 pixels. A test proves the promise for random and for degenerate curves, by dividing each curve until its control points leave no doubt.

- A sink that is a struct is the fastest: the compiler makes code for it alone.
- A path that is needed only once can go from the builder to the flattener or the stroker, without `Build`.
- A curve and its reverse get the same points, also with a `view`. So two shapes with a common edge have no gap there. This includes the arcs of `ArcTo` and of SVG path data.
- With a `view`, a piece of a curve outside of it can become a single line. All other points stay where they are, so the edge of a shape does not move when it scrolls. The stroker has a view too, see below.

## Strokes

- The width is in the space of the path. A matrix that scales the path makes its line wider too, and an uneven scale makes it wider in one direction only. A width of 0, a negative one, an infinite one and `NaN` draw nothing. There is no width that means "one pixel".
- What you do not set has its default, so `new Stroke(2)` and `new Stroke { Width = 2 }` are equal.
- A **miter** is measured from its inner to its outer corner. One that is longer than `MiterLimit` times the width becomes a bevel, as in SVG. The default is 4.
- `Dashes` has a dash, a gap, a dash, a gap... in the unit of the path. An odd number of lengths is used twice. Each contour starts with `DashOffset`. A dash of length 0 is a dot with round caps, and a square with square caps. A gap of `double.MaxValue` never ends. The line is solid if a length is negative, if all are 0, or if a number is not finite.
- Where a curve turns back on the spot, at a cusp, the stroke is round with any join.
- A line shorter than 1/512 of the tolerance has no direction: it makes no corner. So a contour whose end misses its start by a rounding error has no spike there.
- A contour without a length is a dot with round caps, a square with square caps, and nothing without caps.
- The tolerance is the same promise for each edge of the outline. Where two edges cross, the corner between them can be farther from its place, because both can be wrong.
- Fill the outline with `FillRule.NonZero`. It overlaps itself, for example where a stroke crosses itself, but never turns its direction.
- With a `view`, the stroker leaves out dashes, lines and parts of curves whose stroke does not reach it. An edge that reaches into the view has the same two ends as without one, so a stroke that is drawn in parts has the same pixels as the whole one. For that, the stroker also makes one hidden line, or one short piece of a curve, on each side where the path leaves the view. Outside of the view, the outline is closed in any way. The place of a dash is computed, so a dash that starts a million dashes before the view costs nothing.

## Points and lengths

```csharp
bool isInside = leaf.Contains(new(50, 50));
bool isOnLine = leaf.StrokeContains(new(0, 50), dashed);

var measure = new PathMeasure(leaf);
measure.TryGetPoint(measure.Length / 4, out PointF64 point, out SizeF64 direction);
GeometryPath firstHalf = measure.GetPart(0, measure.Length / 2);
```

- `Contains` asks the curves themselves, not lines beside them. Without a `FillRule`, it takes `NonZero`, as `Fill` does. Edges belong to a path as they do to a rectangle: the left and the top ones do, the right and the bottom ones do not. So a point is never in two shapes side by side, and never between them.
- `StrokeContains` tells whether a point is on the line, with its joins, caps and dashes. It makes only the part of the outline that is near the point. To find a thin line near a pointer, ask for a wider one.
- All of them work in the space of the path. To test a pixel, transform it with the inverse of the matrix that draws the path.
- The distance of a `PathMeasure` goes through all contours, one after the other. The way between two contours does not count, and the line that closes one does.
- At a corner, the direction is the one after it. Lengths are right up to about a billionth. A length that is too large for a `double` is infinite.
- `GetPart` keeps curves as curves. With a growing end, it draws a line little by little.

## The syntax of SVG

```csharp
GeometryPath star = GeometryPath.Parse("M50 5 79 95 2 39H98L21 95Z");
string text = star.ToSvgString(); // M50 5L79 95L2 39L98 39L21 95Z

// A file from the web: draw what is before the first error, as a browser does.
GeometryPath.TryParse("M0 0H20V20 oops", out GeometryPath corner, out int errorPosition); // false, and the error is at 11
```

- `Parse` and `TryParse` read all commands of SVG 2, the text of the attribute `d`. An arc becomes cubic curves, as with `ArcTo`. An empty text is an empty path.
- An error gives `false`, or a `FormatException` that says where it is and what should be there. The path of `TryParse` still has everything before the error. A segment without all of its numbers is not in it.
- The grammar is that of SVG 2, as browsers read it. So `5.` is an error, because a digit has to follow the point, and `none` is one too: it is a word of CSS.
- A path from a text is always finite. A number that is too large for a `double` is an error, also as the sum of relative numbers.
- `ToSvgString` writes absolute commands and the shortest numbers that are exact. `Parse` makes the same path of them, bit by bit. A path that is not finite draws nothing, so its text is empty.
- The text is the same in every culture. The time to read it grows only with its length.

## Limits

They keep the time and the memory small for any input. Nothing hangs or throws because a number of a path or a stroke is huge, tiny, infinite or `NaN`. Only a tolerance that is not finite and above 0 throws.

| What | Limit |
| :--- | :--- |
| Lines of a curve | 65,536: enough for the tolerance up to a size of a billion times the tolerance. Of a larger curve, the part in the view gets most of them |
| Lines on each side of the stroke of a curve | Enough up to a size, or a width, of a hundred million times the tolerance |
| Dashes and gaps of a contour | 262,144, and fewer if they have round caps that need many lines. With more, the line is solid. With a view, only those near it count, and the whole contour can have $10^{12}$ times the pattern |
| Limit of a miter | About 1.4 million times the width |
| Path with a stroke | Coordinates with half of the width up to $10^{70}$, and a width above $10^{-60}$, after the matrix. Of an uneven scale, the larger one counts. Otherwise there is no outline |

A `double` has about 16 digits. So a coordinate above $10^{13}$ times the tolerance has a rounding error that counts.

## Speed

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
