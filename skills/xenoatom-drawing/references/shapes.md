# Shapes

| Shape | Inside | Outline |
| :--- | :--- | :--- |
| Rectangle | `FillRect(rect, paint)` | `StrokeRect(rect, stroke, paint)` |
| Rounded rectangle | `FillRoundedRect(rounded, paint)` | `StrokeRoundedRect(rounded, stroke, paint)` |
| Ellipse in a rectangle | `FillEllipse(rect, paint)` | `StrokeEllipse(rect, stroke, paint)` |
| Line | | `StrokeLine(from, to, stroke, paint)` |
| Path | `Fill(path, paint)`, `Fill(path, fillRule, paint)` | `Stroke(path, stroke, paint)` |
| Shadow of a rectangle | `DrawShadow(rounded, shadow)` | |
| Image | `DrawImage(image, rect)` | |
| Picture | `Draw(picture)` | |

Each one has an overload with a `Matrix3x2F64` as the last argument. The matrix changes the whole call: shape, stroke width and gradient.

```csharp
recorder.FillEllipse(RectF64.FromSize(150, 50, 40, 40), Colors.Gold);
recorder.StrokeRoundedRect(new RoundedRectF64(card, 12), new Stroke(2), Colors.Black);

// Different corners: top left, top right, bottom right, bottom left
recorder.FillRoundedRect(new RoundedRectF64(card, 12, 12, 0, 0), Colors.Teal);

// A circle around a point
var radius = 20.0;
recorder.FillEllipse(new RectF64(center.X - radius, center.Y - radius, center.X + radius, center.Y + radius), Colors.Coral);

// Turn around the own center, then move
recorder.Fill(heart, Colors.Crimson,
    Matrix3x2F64.CreateRotation(0.1, heart.Bounds.Center) * Matrix3x2F64.CreateTranslation(100, 0));
```

- What you draw later covers what you drew before.
- A `RectF64` converts to a `RoundedRectF64`, so every method that takes a rounded one takes a plain one.
- Radii that do not fit shrink together. A huge radius makes a pill.
- There is no `DrawCircle`, `DrawArc` or `DrawText`. An arc is a path with `ArcAround`. Text needs the package `XenoAtom.Drawing.Text`.

## A border

```csharp
double width = 2;
recorder.FillRoundedRect(new RoundedRectF64(card, 8), Colors.White);
recorder.StrokeRoundedRect(new RoundedRectF64(card, 8).Deflate(width / 2), new Stroke(width), Colors.Gray);
```

`Deflate` makes the radii smaller too, so the border follows the corner.

## Erase

`ClearRect` cuts a hole into what this picture has drawn so far. The background shows through:

```csharp
recorder.FillRect(card, Colors.Red);
recorder.ClearRect(card.Deflate(10)); // a red frame
```

For a hole of another shape, use `ClipOut` before you draw.

## Crisp edges

Edges between two pixels are gray. For boxes of a user interface, round to whole pixels of the screen. Corners and text stay smooth:

```csharp
RectF64 pixels = (box * scaleOfTheScreen).Round();
recorder.FillRect(pixels / scaleOfTheScreen, Colors.Teal);
```

For a one pixel line, put its center in the middle of a pixel: y = 10.5 and a stroke of 1. To switch smoothing off:

```csharp
using (recorder.SharpEdges())
{
    recorder.StrokeLine(new(0, 17.3), new(400, 17.3), new Stroke(1), Colors.LightGray);
}
```

`SharpEdges` counts for shapes, strokes, images and clips, never for text.

## Wrong numbers

`NaN` and infinite coordinates draw nothing and throw nothing. An empty rectangle has no fill, but its outline can be a line.
