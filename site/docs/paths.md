---
title: Paths and strokes
---
# Paths and strokes

A path is an outline of lines and curves. You can fill it, or draw a line along it.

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

A `GeometryPath` never changes, and all threads can use it. **Keep a path that you draw again**, because the renderer keeps its work for it. A path that is new in each frame [can stay in its builder](drawing.md#paths-that-change).

## Build a path

![A crown, curves with their control points, arcs, a ring, two stars and nine icons](../img/gallery/paths.png)

| Method of `PathBuilder` | What it adds |
| :--- | :--- |
| `MoveTo` | The start of a new contour |
| `LineTo`, `LinesTo` | Lines |
| `QuadraticTo`, `CubicTo` | A Bézier curve with one or two control points |
| `ArcTo` | A part of an ellipse to a point, as the arc in SVG |
| `ArcAround` | A part of a circle or an ellipse around a center |
| `Close` | A line back to the start of the contour |
| `AddRect`, `AddRoundedRect`, `AddEllipse`, `AddPolygon` | A whole shape |
| `AddPath`, `AddGlyphs` | Another path, or the outlines of a text |

- A path can have any number of contours.
- `Fill` closes every contour. A stroke leaves an open one open.
- To move or turn a path, give a matrix to the recorder. The path stays the same object.
- `Bounds` is exact, even for curves. It does not include stroke width.

## The syntax of SVG

```csharp
GeometryPath star = GeometryPath.Parse("M50 5 79 95 2 39H98L21 95Z");
string text = star.ToSvgString(); // M50 5L79 95L2 39L98 39L21 95Z
```

For a whole file, see [SVG files](svg.md). `Parse` reads SVG 2 path data (the `d` attribute) and throws `FormatException` on invalid input. `TryParse` keeps the valid part before the error, as a browser does:

```csharp
// Returns false, but corner has two lines
GeometryPath.TryParse("M0 0H20V20 oops", out GeometryPath corner, out int errorPosition);
```

## Fill rules

A path can cross itself, or have one contour inside another. A fill rule chooses what is inside:

![Two stars and two rings. With NonZero, both are filled completely. With EvenOdd, the middle of each is empty](../img/fill-rules.png)

- **`NonZero`** is the default. An inner contour is a hole only if it goes around in the other direction.
- **`EvenOdd`** changes at each edge: inside one contour is filled, inside a second one is a hole, and inside a third one is filled again.

```csharp
recorder.Fill(ring, FillRule.EvenOdd, Colors.Teal);
```

## Strokes

![Ends, corners, dashes and lines of many widths, a stitched heart, a gauge, and a spiral with a gradient](../img/gallery/strokes.png)

```csharp
var corner = new Stroke(12) { Join = LineJoin.Round, Cap = LineCap.Round };
// A dash of 12, a gap of 8
var dashed = new Stroke(4) { Dashes = [12, 8] };
// Dots, 8 from one center to the next
var dotted = new Stroke(4) { Cap = LineCap.Round, Dashes = [0, 8] };
```

![The joins Miter, Round and Bevel, the caps Butt, Round and Square, and lines with dashes and dots](../img/strokes.png)

- **A stroke is centered on the path.** To keep a border inside a rectangle, deflate the rectangle by half the stroke width.
- **`Dashes` are lengths**, not multiples of the width. Keep a stroke with dashes in a field, because it copies the lengths.
- **`DashOffset`** moves the dashes along the line.
- **A long miter becomes a bevel** after `MiterLimit` times the width. The default is 4, as in SVG.

### A line that keeps its width

A draw matrix scales both the path and its stroke. To scale only the path, pass a path matrix to `Stroke`, as with SVG `vector-effect: non-scaling-stroke`:

```csharp
// 2 units wide everywhere
recorder.Stroke(leaf, Matrix3x2F64.CreateScale(3, 1), new Stroke(2), Colors.DarkGreen);
```

## Ask a path

![Cars on a roller coaster, a part of a heart, points in a cloud and on a line, an outline, and a heart made of lines](../img/gallery/path-tools.png)

```csharp
bool isInside = leaf.Contains(new(50, 50));
bool isOnLine = leaf.StrokeContains(new(0, 50), dashed);

var measure = new PathMeasure(leaf);
measure.TryGetPoint(measure.Length / 4, out PointF64 point, out SizeF64 direction);
GeometryPath firstHalf = measure.GetPart(0, measure.Length / 2);
```

- All points are in the space of the path. For the mouse, [use the inverse matrix](primitives.md#matrices).
- To make a thin line easier to hit, pass a wider stroke.
- A point on the edge between two shapes is in one of them, never in both. `Touches` and `StrokeTouches` count all edges, as an HTML canvas does.
- Increase the end distance in `GetPart` to animate drawing a path.

## Lines instead of curves

You only need these types outside a recorder, such as for a 3D mesh or a plotter. `PathStroker` builds a stroke outline, and `PathFlattener` turns curves into line segments:

```csharp
GeometryPath outline = PathStroker.Stroke(
    leaf,
    dashed,
    Matrix3x2F64.CreateScale(2),
    tolerance: 0.1);

var counter = new LineCounter();
PathFlattener.Flatten(
    leaf,
    Matrix3x2F64.CreateScale(2),
    PathFlattener.DefaultTolerance,
    ref counter);

struct LineCounter : ILineSink
{
    public int Count;

    public void BeginContour(PointF64 start) { }
    public void AddLines(scoped ReadOnlySpan<PointF64> points) => Count += points.Length;
    public void EndContour(bool isClosed) => Count += isClosed ? 1 : 0;
}
```

- **Tolerance is a hard bound.** No curve deviates farther from its line segments. It applies after the matrix, so 0.1 is a tenth of a pixel when the matrix outputs pixels.
- **A sink that is a struct is the fastest.** Nothing is allocated after the first calls.
- **Fill the outline of a stroke with `FillRule.NonZero`**, because it overlaps itself.
