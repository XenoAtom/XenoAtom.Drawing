# Paths

`PathBuilder` collects a path. `Build()` returns a `GeometryPath`, which never changes. Keep it: renderers cache its work by reference.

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

| Method | Arguments |
| :--- | :--- |
| `MoveTo`, `LineTo` | `(point)` |
| `LinesTo`, `AddPolygon` | `(p1, p2, …)` or a span |
| `QuadraticTo` | `(control, end)` |
| `CubicTo` | `(control1, control2, end)` |
| `ArcAround` | `(center, radius, startAngle, sweepAngle)`. Also `(center, SizeF64 radius, rotation, startAngle, sweepAngle)` |
| `ArcTo` | `(SizeF64 radius, rotation, ArcSize, SweepDirection, end)`, as `A` in SVG |
| `Close` | |
| `AddRect`, `AddRoundedRect`, `AddEllipse` | the shape |
| `AddPath` | `(path)`, `(path, matrix)` |
| `AddGlyphs` | `(glyphRun)`, the outlines of text |

All return the builder. `Clear()` keeps its memory for the next path.

## Arcs and pies

Angles are radians. 0 points right, and a positive sweep goes clockwise. `ArcAround` draws a line from the current point to the start of the arc, or starts a contour there when there is none.

```csharp
static GeometryPath Pie(PointF64 center, double radius, double start, double sweep)
    => new PathBuilder().MoveTo(center).ArcAround(center, radius, start, sweep).Close().Build();

// A ring: outer arc forward, inner arc back
static GeometryPath Ring(PointF64 center, double outer, double inner, double start, double sweep)
    => new PathBuilder()
        .ArcAround(center, outer, start, sweep)
        .ArcAround(center, inner, start + sweep, -sweep)
        .Close()
        .Build();
```

For a gauge, a stroke along an arc is simpler than a ring.

## Path data of SVG

```csharp
GeometryPath star = GeometryPath.Parse("M50 5 79 95 2 39H98L21 95Z");
string text = star.ToSvgString();
// Returns false for bad data, and keeps the part before the error
bool isValid = GeometryPath.TryParse("M0 0H20V20 oops", out GeometryPath part, out int errorPosition);
```

`Parse` throws `FormatException`.

## Fill rules

- `FillRule.NonZero` is the default. An inner contour is a hole only when it runs the other way.
- `FillRule.EvenOdd` makes every second nesting a hole. For a ring of two ellipses use this.

```csharp
GeometryPath donut = new PathBuilder().AddEllipse(new(0, 0, 100, 100)).AddEllipse(new(25, 25, 75, 75)).Build();
recorder.Fill(donut, FillRule.EvenOdd, Colors.Teal);
```

## A path that changes in every frame

Give the builder itself to the recorder. It copies the points, so nothing is allocated:

```csharp
var wave = new PathBuilder(); // keep it in a field

void DrawWave(double phase)
{
    wave.Clear().MoveTo(new(0, 100));
    for (var x = 0; x <= 300; x += 5)
    {
        wave.LineTo(new(x, 50 + 20 * Math.Sin(x * 0.05 + phase)));
    }
    wave.LineTo(new(300, 100));
    recorder.Fill(wave, Colors.SteelBlue);
}
```

Do not transform or rebuild a path to move it. Give a matrix to the draw call, and keep the object.

`path.Bounds` is exact for curves, without the stroke. There are no boolean operations on paths: to show an intersection or a difference, nest `Clip` and `ClipOut`.
