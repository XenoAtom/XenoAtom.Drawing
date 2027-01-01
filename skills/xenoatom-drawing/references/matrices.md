# Matrices

`Matrix3x2F64` is given to a draw call, a `Clip`, a `Layer`, or to `RenderOptions.Transform` for the whole frame. There is no stack of matrices: to move a group, record it as a `Picture`, or use a layer with a matrix.

```csharp
// Reads from left to right: scale, then turn, then move
var place = Matrix3x2F64.CreateScale(2)
    * Matrix3x2F64.CreateRotation(Math.PI / 6)
    * Matrix3x2F64.CreateTranslation(100, 40);
recorder.Draw(picture, place);

var around = Matrix3x2F64.CreateRotation(Math.PI / 6, card.Center);    // turn around a point
var fit = Matrix3x2F64.CreateFromRects(picture.Bounds, card);          // one rectangle onto another, stretched
var flip = Matrix3x2F64.CreateScale(1, -1, card.Center);               // mirror top and bottom
```

- Skia, CSS and canvas apply the last one first. Reverse their order.
- `default` moves everything to the origin. Start with `Matrix3x2F64.Identity`.
- `Transform(point)` moves a point. `Transform(size)` turns a vector and does not move it. `TransformBounds(rect)` gives the box around the result.

## Data to screen

A chart whose y axis goes up, with the data range `x0..x1`, `y0..y1`:

```csharp
static Matrix3x2F64 CreateChartMatrix(double x0, double x1, double y0, double y1, RectF64 plot)
    => Matrix3x2F64.CreateTranslation(-x0, -y0)
        * Matrix3x2F64.CreateScale(plot.Width / (x1 - x0), -plot.Height / (y1 - y0))
        * Matrix3x2F64.CreateTranslation(plot.Left, plot.Bottom);
```

Transform the points with it (`matrix.Transform(source, result)` takes spans), or keep the path in data units and use `recorder.Stroke(path, matrix, stroke, paint)`, which keeps the width of the line.

## Back to the source

```csharp
if (matrix.TryInvert(out var inverse))
{
    PointF64 local = inverse.Transform(mouse);
}
```

`TryInvert` is `false` when the matrix flattens everything, such as a scale of 0.

## Zoom at the mouse

```csharp
Matrix3x2F64 ZoomAt(Matrix3x2F64 view, PointF64 mouse, double factor)
    => view * Matrix3x2F64.CreateScale(factor, factor, mouse);
```

## Animate

`Matrix3x2F64.Lerp` is right for moves and scales only. With a turn, the shape shrinks on its way. Mix the parts instead:

```csharp
if (start.TryDecompose(out var from) && end.TryDecompose(out var to))
{
    to = to.NearestTo(from); // the short way around
    recorder.Draw(picture, MatrixPartsF64.Lerp(from, to, amount).ToMatrix());
}
```

It turns around the origin of the picture. Draw the picture around (0, 0), or move its center there first. For two whole turns write `Rotation = 2 * Math.Tau` and leave out `NearestTo`.

For perspective and turns in 3D see the skill `xenoatom-drawing-effects`.
