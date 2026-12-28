---
title: Geometry and colors
---
# Geometry and colors

Points, rectangles, matrices and colors are small values that every other type takes.

```csharp
var card = RectF64.FromSize(left: 20, top: 10, width: 300, height: 200);
var content = card.Deflate(16);
var shape = new RoundedRectF64(card, radius: 12);

Color accent = Color.Parse("#336699");
Color hover = Color.Lerp(accent, Colors.White, 0.2);
```

| Type | What it is |
| :--- | :--- |
| `PointF64` | A place |
| `SizeF64` | A width and a height, or the way from one point to another |
| `RectF64` | A rectangle, as its four edges |
| `RoundedRectF64` | A rectangle with four elliptic corners, as in CSS |
| `InsetsF64` | A margin or a padding: one distance for each side |
| `Matrix3x2F64` | A move, a scale, a turn or a skew |
| `MatrixPartsF64` | The move, the scale, the turn and the skew of a matrix, each on its own |
| `Matrix4x4F64` | A turn in 3D, with perspective |
| `Color` | A color with an alpha, to compute with |
| `ColorRgba8` | A color in four bytes, to store |

**Use the types with `F64`.** They hold `double`. Types with `F32` hold `float` and are for data of the GPU. Types with `32`, such as `Rect32`, count whole pixels.

## Rectangles

- The constructor takes the four edges: left, top, right, bottom. `RectF64.FromSize` takes a corner, a width and a height.
- The left and top edges belong to a rectangle. The right and bottom edges do not, so rectangles side by side share no point.
- `Inflate` and `Deflate` take one number, or an `InsetsF64`.
- `Union` ignores empty rectangles. For the bounds of points, use `RectF64.FromPoints`.
- `Round` moves each edge to the nearest pixel. `RoundOut` returns all pixels that a rectangle touches.

A large radius on a `RoundedRectF64` makes a pill shape: radii that do not fit shrink proportionally.

## Matrices

![A van that is moved, enlarged, mirrored, skewed, fitted into a rectangle, and drawn at four steps of a jump](../img/gallery/transforms.png)

```csharp
// First the scale, then the move
var zoom = Matrix3x2F64.CreateScale(2) * Matrix3x2F64.CreateTranslation(100, 0);
Rect32 pixels = zoom.TransformBounds(card).RoundOut();
```

- **`first * second` does `first` first**, as in `System.Numerics`.
- **Start with `Matrix3x2F64.Identity`.** A `default` matrix moves every point to the origin.
- **Angles are in radians.** A positive one turns clockwise on the screen.
- `CreateFromRects` moves and scales one rectangle onto another.

To find what is under the mouse, transform the point with the inverse matrix:

```csharp
if (matrix.TryInvert(out var inverse))
{
    bool isInside = heart.Contains(inverse.Transform(mouse));
}
```

`Matrix4x4F64` works in the same way, for [planes in 3D](planes.md).

### Animate a matrix

Between two matrices, interpolate their parts:

```csharp
if (start.TryDecompose(out var from) && end.TryDecompose(out var to))
{
    to = to.NearestTo(from); // turn the short way around
    Matrix3x2F64 between = MatrixPartsF64.Lerp(from, to, amount).ToMatrix();
    recorder.Draw(picture, between);
}
```

- **`Matrix3x2F64.Lerp` is for moves and scales only.** With it, a shape that turns shrinks on its way.
- You can also create the parts yourself. A rotation of `2 * Math.Tau` makes two whole turns if you leave out `NearestTo`.
- `TryDecompose` returns `false` for a matrix that flattens everything into a line. A scale of 0 works.

The shape turns around its origin. For another center, move it to the origin first:

```csharp
var toOrigin = Matrix3x2F64.CreateTranslation(-center.X, -center.Y);
var fromOrigin = Matrix3x2F64.CreateTranslation(center.X, center.Y);

if ((fromOrigin * start).TryDecompose(out var first)
    && (fromOrigin * end).TryDecompose(out var last))
{
    last = last.NearestTo(first);
    var step = MatrixPartsF64.Lerp(first, last, amount).ToMatrix();
    recorder.Draw(picture, toOrigin * step);
}
```

## Colors

```csharp
Color named = Colors.Teal;
Color parsed = Color.Parse("#336699");
Color bytes = Color.FromSrgb(0x33, 0x66, 0x99);
Color glass = Colors.White.WithAlpha(0.6);
```

**`Color` stores channels as linear light, not sRGB.** Half the light is `#bcbcbc`, not `#808080`. Use `FromEncodedSrgb(0.5, 0.5, 0.5)` for values from a design tool, and `FromLinear` for linear light.

`FromHsl`, `FromOklch`, `FromDisplayP3` and other factories convert from more color spaces. Create those colors once and reuse them.

### Mix two colors

`Color.Lerp` mixes light. Give it a `ColorSpace` for another way to mix:

```csharp
// Steps that look even
Color even = Color.Lerp(Colors.Red, Colors.Blue, 0.5, ColorSpace.Oklab);
// As #rrggbb colors in CSS
Color asInCss = Color.Lerp(Colors.Red, Colors.Blue, 0.5, ColorSpace.EncodedSrgb);
Color around = Color.Lerp(Colors.Red, Colors.Blue, 0.7, ColorSpace.Hsl, HueDirection.Longer);
```

![The same two colors with other colors between them, two wheels of colors, and three blurred circles](../img/gallery/color-mixing.png)

`ColorComponents` holds the numbers of a color in any space, as CSS writes them. A number can also be missing, as `none` in CSS. It is then taken from the other color:

```csharp
// color-mix(in oklch, oklch(0.6 0 120) 25%, oklch(0.7 0.2 none))
var gray = new ColorComponents(ColorSpace.Oklch, 0.6, 0, 120);
var strong = new ColorComponents(ColorSpace.Oklch, 0.7, 0.2, null);
Color mix = ColorComponents
    .Lerp(gray, strong, 0.75, ColorSpace.Oklch, HueDirection.Shorter)
    .ToColor();
```

### Colors beyond sRGB

A `Color` can hold values outside the sRGB gamut. Storing it in a `ColorRgba8` clamps those values. `FitTo` instead makes the color weaker until it fits, and keeps its hue and lightness nearly the same:

```csharp
var shown = Color.FromOklch(0.7, 0.35, 150).FitTo(ColorSpace.EncodedSrgb);
```

[From a picture to pixels](rendering.md) explains how to show strong colors on a screen that has them.

## Text and special numbers

- `ToString` and `Parse` work the same in every culture. `Parse` gives back an equal value.
- Coordinates can be `NaN`, infinite or huge. Nothing hangs or throws because of them.
- `==` never finds `NaN` equal. `Equals` does, as for `double`.

## Many values at once

Methods with spans convert many values without allocating:

```csharp
matrix.Transform(points, result);
RectF64 bounds = RectF64.FromPoints(points);
Color.FromSrgb(colors8, colors); // ColorRgba8 to Color
Color.ToSrgb(colors, colors8);   // and back
```

`MemoryMarshal.Cast<byte, ColorRgba8>` turns the bytes of an image into colors. In the same way, `MemoryMarshal.Cast<double, PointF64>` reads an array of numbers as points. In a struct of your own, a `PointF64` starts at a multiple of 16 bytes, so there can be a gap before it.

> [!WARNING]
> Do not pass points, sizes, rectangles, matrices or colors to a native function by value. .NET puts them in vector registers, where C code does not look for a struct of numbers. The function then gets wrong numbers, without an error. Pass a pointer, or each number.
