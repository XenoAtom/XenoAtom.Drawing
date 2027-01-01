# Strokes

`Stroke` is a value. Only the width is in the constructor:

```csharp
var thick = new Stroke(12) { Join = LineJoin.Round, Cap = LineCap.Round };
var dashed = new Stroke(4) { Dashes = [12, 8] };                       // 12 drawn, 8 left out
var dotted = new Stroke(4) { Cap = LineCap.Round, Dashes = [0, 8] };   // a dot every 8 units
```

| Member | Values | Default |
| :--- | :--- | :--- |
| `Width` | In units. 0 draws nothing | |
| `Cap` | `Butt`, `Round`, `Square` | `Butt` |
| `Join` | `Miter`, `Round`, `Bevel` | `Miter` |
| `MiterLimit` | In widths. A longer corner becomes a bevel | 4 |
| `Dashes` | Lengths in units | none |
| `DashOffset` | Moves the pattern. Animate it for marching ants | 0 |

- `Dashes` are not multiples of the width, as in GDI+ and WPF. Multiply them yourself.
- Setting `Dashes` copies the list, so keep a dashed stroke in a field.
- The stroke is centered on the path, half inside and half outside.

## Scale the path, not the line

A matrix at the end of the call scales the line too. To keep the width, give the matrix **before** the stroke:

```csharp
var zoom = Matrix3x2F64.CreateScale(3, 1);
recorder.Stroke(leaf, new Stroke(2), Colors.Black, zoom); // the line is 6 wide at the sides
recorder.Stroke(leaf, zoom, new Stroke(2), Colors.Black); // the line is 2 wide everywhere
```

Use the second form for a chart or a map whose data has its own units. For a hairline of one pixel, transform the path to pixels this way and use `new Stroke(1)`.

## A gradient along the outline

A stroke takes any paint. The gradient lies in the space of the shape, not along the line:

```csharp
recorder.Stroke(heart, new Stroke(6), new LinearGradient(heart.Bounds.TopLeft, heart.Bounds.BottomRight, Colors.Gold, Colors.Crimson));
```

## Many points

For a line chart with many points, use one path and one `Stroke`, not one `StrokeLine` for each part. The joins are then right, and a transparent color does not add up where the parts meet.

```csharp
var line = new PathBuilder();
line.MoveTo(points[0]).LinesTo(points.AsSpan(1));
recorder.Stroke(line, new Stroke(2) { Join = LineJoin.Round }, Colors.Teal);
```
