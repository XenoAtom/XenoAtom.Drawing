# Paths and strokes

A path is an outline of lines and curves. A recorder [fills it or draws a line along it](drawing.md#shapes). The types are in `XenoAtom.Drawing.Primitives`, in the namespace `XenoAtom.Drawing`.

```csharp
GeometryPath leaf = new PathBuilder()
    .MoveTo(new(0, 50))
    .QuadraticTo(new(50, 0), new(100, 50))
    .QuadraticTo(new(50, 100), new(0, 50))
    .Close()
    .Build();

recorder.Fill(leaf, Colors.SeaGreen);
recorder.Stroke(leaf, new Stroke(4) { Join = LineJoin.Round }, Colors.DarkGreen);
```

A `GeometryPath` never changes, and all threads can use it. **Keep the path that you draw again**: a renderer finds what it has prepared by the object. For the next path, `Clear` the `PathBuilder` and use it again. A path that changes in each frame [needs no `GeometryPath`](drawing.md#shapes).

## Building a path

| Method of `PathBuilder` | What it adds |
| :--- | :--- |
| `MoveTo` | The start of a new contour |
| `LineTo`, `LinesTo` | Lines |
| `QuadraticTo`, `CubicTo` | A Bézier curve with one or two control points |
| `ArcTo` | A part of an ellipse to a point, as the arc of SVG, with its angle in radians |
| `ArcAround` | A part of a circle or an ellipse around a center |
| `Close` | A line back to the start of the contour |
| `AddRect`, `AddRoundedRect`, `AddEllipse`, `AddPolygon` | A whole shape, clockwise |
| `AddPath`, `AddGlyphs` | Another path, or the outlines of a text |

- A path has any number of contours. What follows `Close` without a `MoveTo` starts at the same point again.
- `Fill` closes every contour. For a stroke, an open contour has two ends.
- `Transform` gives a path that is moved, scaled or turned. To draw one, give the matrix to the recorder instead: the path stays the same object.
- `Bounds` is exact for curves. It has no space for a stroke.
- `Shape` says whether a path is a line, a rectangle, a rounded rectangle or an ellipse. These are drawn faster, however the path was made.
- Two paths are equal if they are the same object. `GeometryPath.ContentComparer` compares the content.
- A path with a point that is infinite or `NaN` draws nothing. `IsFinite` tells it.

## What is inside

A path that crosses itself, or has a contour in another one, needs a rule for what is inside:

![Two stars and two rings. With NonZero, both are filled completely. With EvenOdd, the middle of each is empty](img/fill-rules.png)

- **`NonZero`**, the default: a contour in another one is a hole only if it goes around in the other direction.
- **`EvenOdd`**: every second contour is a hole, whatever its direction. The first star of the picture is `Fill(star, Colors.Teal)`, and the second one `Fill(star, FillRule.EvenOdd, Colors.Teal)`.

## Strokes

![The joins Miter, Round and Bevel, the caps Butt, Round and Square, and lines with dashes and dots](img/strokes.png)

```csharp
var corner = new Stroke(12) { Join = LineJoin.Round, Cap = LineCap.Round };
var dashed = new Stroke(4) { Dashes = [12, 8] };                       // a dash of 12, a gap of 8
var dotted = new Stroke(4) { Cap = LineCap.Round, Dashes = [0, 8] };  // dots, 8 from one middle to the next
```

- **The width is in the space of the path.** A matrix that scales the path makes its line wider too. A width of 0 draws nothing.
- **For a line that does not scale with the path**, give `Stroke` a matrix for the path alone. The width, the dashes and the paint are then in the space after this matrix. This is `vector-effect: non-scaling-stroke` of SVG:

  ```csharp
  recorder.Stroke(leaf, Matrix3x2F64.CreateScale(3, 1), new Stroke(2), Colors.DarkGreen); // 2 wide everywhere
  ```

- **The line lies on both sides of the path**, a half of its width on each. To keep a border inside of a rectangle, deflate this one by a half of the width.
- **`Dashes`** has the lengths of a dash, a gap, a dash, a gap... in the unit of the width, and not as multiples of it. An odd number of lengths is used twice. Each contour starts with `DashOffset`. The line is solid if a length is negative, if all are 0, or if a number is not finite. The stroke copies the lengths into a new array, so keep it in a field instead of creating it in each frame.
- **Dashes start where the contour starts**: at the left end of the upper edge of a rectangle, and at the right end of an ellipse.
- **A miter that is longer than `MiterLimit` times the width becomes a bevel**, as in SVG. The default is 4.
- A contour without a length is a dot with round caps, a square with square caps, and nothing with `Butt`, the default.

## Points and lengths

```csharp
bool isInside = leaf.Contains(new(50, 50));
bool isOnLine = leaf.StrokeContains(new(0, 50), dashed);

var measure = new PathMeasure(leaf);
measure.TryGetPoint(measure.Length / 4, out PointF64 point, out SizeF64 direction);
GeometryPath firstHalf = measure.GetPart(0, measure.Length / 2);
```

![Cars on a roller coaster, a part of a heart, points in a cloud and on a line, an outline, and a heart made of lines](img/gallery/path-tools.png)

- **All points are in the space of the path.** To test what is below the mouse, transform its place with the inverse of the matrix that draws the path.
- `Contains` takes a `FillRule` too. The left and the top edges belong to a path, the right and the bottom ones do not. So a point is never in two shapes side by side, and never between them.
- `StrokeContains` counts joins, caps and dashes. To find a thin line near a pointer, ask for a wider one.
- `Touches` and `StrokeTouches` are `isPointInPath` and `isPointInStroke` of a canvas: all edges belong to the path or to the line. A computed point is rarely exactly on an edge, so one that is very near to it counts too.
- The distance of a `PathMeasure` goes through all contours, one after the other. At a corner, the direction is the one after it.
- `GetPart` with a growing end draws a line little by little.

## The syntax of SVG

```csharp
GeometryPath star = GeometryPath.Parse("M50 5 79 95 2 39H98L21 95Z");
string text = star.ToSvgString(); // M50 5L79 95L2 39L98 39L21 95Z

// A file from the web: draw what is before the first error, as a browser does.
GeometryPath.TryParse("M0 0H20V20 oops", out GeometryPath corner, out int errorPosition); // false, and the error is at 11
```

- `Parse` and `TryParse` read all commands of the attribute `d` in SVG 2. An empty text is an empty path, and `none` is an error.
- `Parse` throws a `FormatException` that says where the error is and what should be there. The path of `TryParse` still has everything before the error.
- A number that is too large for a `double` is an error, so a path from a text is always finite.
- `ToSvgString` writes absolute commands. `Parse` makes exactly the same path of them.

## Limits

Nothing hangs or throws because a number of a path or a stroke is huge, tiny, infinite or `NaN`. The limits are far beyond what a screen shows:

| What | Limit |
| :--- | :--- |
| Dashes and gaps of a contour | 262,144, and fewer if they have round caps that need many lines. With more, the line is solid, and the [result of the frame](rendering.md#when-something-is-missing) has the kind `Paths`. Only dashes near what the target and the clips show count, also if a frame draws only an [area](rendering.md#options) |
| Limit of a miter | About 1.4 million times the width |
| Path with a stroke | Coordinates with half of the width up to $10^{70}$, and a width above $10^{-60}$, after the matrix |
| Coordinates | A `double` has about 16 digits, so above $10^{12}$ pixels, the rounding of the numbers begins to count |

## Lines instead of curves

You need this part only to use paths without a recorder, for example for a mesh, a plotter or a renderer of your own. `PathFlattener` turns the curves of a path into lines, and `PathStroker` makes the outline of a stroke:

```csharp
GeometryPath outline = PathStroker.Stroke(leaf, dashed, Matrix3x2F64.CreateScale(2), tolerance: 0.1);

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

- **The tolerance is a promise:** no point of a curve is farther from its lines, and no point of the lines is farther from the curve. It counts after the matrix, so for a matrix that gives pixels it is a part of a pixel. `PathFlattener.DefaultTolerance` is 0.1. A tolerance has to be finite and larger than 0. Any other one throws an `ArgumentOutOfRangeException`.
- **A sink that is a struct is the fastest:** the compiler makes code for it alone. No memory is allocated once a thread has done this a few times.
- **A curve and its reverse get the same points**, so two shapes with a common edge have no gap there.
- **With a `view`**, a piece of a curve outside of it can become a single line, and the stroker leaves out what does not reach the view. All other points stay where they are, so the edge of a shape does not move when it scrolls.
- **Fill the outline of a stroke with `FillRule.NonZero`.** It overlaps itself, but never turns its direction.
- A path that is needed only once can go from the builder to the flattener or the stroker, without `Build`.
- A curve has at most 65,536 lines. This keeps the tolerance up to a size of a billion times the tolerance.
- Arcs become cubic curves, which are at most $4.25 \cdot 10^{-6}$ of the radius away: a hundredth of a pixel for a radius of 2000 pixels.
