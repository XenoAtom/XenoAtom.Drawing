# Ask, measure and cut paths

## Hit tests

```csharp
bool isInside = leaf.Contains(mouse);                      // also (point, fillRule)
bool isOnLine = leaf.StrokeContains(mouse, new Stroke(8)); // wider than the drawn line, so that it is easy to hit

// The path was drawn with a matrix: bring the point back first
bool isHit = matrix.TryInvert(out var inverse) && leaf.Contains(inverse.Transform(mouse));
```

- `Contains` gives a point on a shared edge to one of the two shapes. `Touches` and `StrokeTouches` count every edge, as the HTML canvas does.
- With a screen scale, divide the position of the mouse by it first.

## Along a path

```csharp
var measure = new PathMeasure(leaf); // keep it
if (measure.TryGetPoint(measure.Length / 4, out PointF64 point, out SizeF64 direction))
{
    double angle = Math.Atan2(direction.Height, direction.Width);
    recorder.Draw(picture, Matrix3x2F64.CreateRotation(angle) * Matrix3x2F64.CreateTranslation(point.X, point.Y));
}
GeometryPath firstHalf = measure.GetPart(0, measure.Length / 2);
```

`direction` has length 1. To animate a line that draws itself, grow the end of `GetPart`, or use one dash as long as the path with a moving `DashOffset`, which needs no new path:

```csharp
double length = new PathMeasure(leaf).Length; // keep it
recorder.Stroke(leaf, new Stroke(3) { Dashes = [length, length], DashOffset = length * (1 - amount) }, Colors.Teal);
```

## What a path is

`Shape` tells whether it is a plain `Line`, `Rectangle`, `RoundedRectangle` or `Ellipse`. `TryGetRect`, `TryGetRoundedRect`, `TryGetEllipse` and `TryGetLine` return it. `Verbs` and `Points` are the raw data. `GeometryPath.ContentComparer` compares by content. `Transform(matrix)` makes a new path, which you need only outside of a recorder.

## Lines instead of curves

For a plotter, a mesh or another library. A recorder never needs this.

```csharp
// The outline of a stroke, as a path. Fill it with FillRule.NonZero
GeometryPath outline = PathStroker.Stroke(leaf, new Stroke(4), Matrix3x2F64.Identity, tolerance: 0.1);

var sink = new PointSink([]);
PathFlattener.Flatten(leaf, Matrix3x2F64.CreateScale(2), PathFlattener.DefaultTolerance, ref sink);

readonly struct PointSink(List<PointF64> result) : ILineSink
{
    public void BeginContour(PointF64 start) => result.Add(start);
    public void AddLines(scoped ReadOnlySpan<PointF64> points) => result.AddRange(points);
    public void EndContour(bool isClosed) { }
}
```

The tolerance is the largest distance from the curve, after the matrix. `PathBuilder` is an `ILineSink` too.
