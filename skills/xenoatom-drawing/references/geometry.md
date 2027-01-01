# Points, sizes and rectangles

All are `readonly` values. Nothing is changed in place.

| Type | Meaning |
| :--- | :--- |
| `PointF64(x, y)` | A place |
| `SizeF64(width, height)` | A size, **and** the vector between two points |
| `RectF64(left, top, right, bottom)` | Four edges. Also `(PointF64, SizeF64)` and `(PointF64, PointF64)` |
| `RoundedRectF64(rect, radius)` | Also four radii: top left, top right, bottom right, bottom left |
| `InsetsF64(all)`, `(horizontal, vertical)`, `(left, top, right, bottom)` | Margin or padding |
| `Point32`, `Size32`, `Rect32` | Whole pixels |
| Types with `F32` | Data for the GPU. Not for recorders |

```csharp
var page = RectF64.FromSize(0, 0, 400, 300);
RectF64 content = page.Deflate(16);                           // or an InsetsF64
RectF64 header = new(content.Left, content.Top, content.Right, content.Top + 40);
RectF64 moved = header.Offset(new SizeF64(0, 50));
PointF64 middle = content.Center;
SizeF64 way = content.BottomRight - content.TopLeft;          // point - point = SizeF64
PointF64 there = content.TopLeft + way * 0.5;                 // point + SizeF64 = point
double distance = PointF64.Distance(content.TopLeft, middle);
RectF64 bounds = RectF64.FromPoints(points);
```

- There is no `X`, `Y`, `Location` or setter on a rectangle: `Left`, `Top`, `Right`, `Bottom`, `Width`, `Height`.
- `RectF64.Union(a, b)` and `RectF64.Intersect(a, b)` are static. `Union` ignores empty ones.
- The left and top edges belong to a rectangle, the right and bottom ones do not.
- A target-typed `new(10, 20)` works for points and sizes in calls.

## To pixels

`Round()` moves each edge to the nearest pixel, so that neighbors still touch. `RoundOut()` covers all pixels that are touched. Both return a `Rect32`, which converts back to `RectF64` implicitly.

```csharp
Rect32 snapped = (box * scaleOfTheScreen).Round();
var target = new Size32((int)Math.Ceiling(card.Width), (int)Math.Ceiling(card.Height));
```

## Fit a picture into a rectangle

```csharp
static RectF64 Contain(SizeF64 size, RectF64 place)
{
    double scale = Math.Min(place.Width / size.Width, place.Height / size.Height);
    SizeF64 fitted = size * scale;
    return RectF64.FromSize(
        place.Left + (place.Width - fitted.Width) / 2,
        place.Top + (place.Height - fitted.Height) / 2,
        fitted.Width,
        fitted.Height);
}
```

With `Math.Max` it covers the rectangle instead: put a `Clip` around it.

## Text and native code

`ToString` and `Parse` ignore the culture of the computer. Do not pass these values to native functions **by value**: .NET puts them in vector registers and the function gets wrong numbers, without an error. Pass a pointer or single numbers.
