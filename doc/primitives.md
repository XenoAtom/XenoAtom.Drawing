# Values: points, rectangles, matrices and colors

The values that everything else takes are in `XenoAtom.Drawing.Primitives`, in the namespace `XenoAtom.Drawing`. All of them are small `readonly struct` types.

```csharp
var card = RectF64.FromSize(left: 20, top: 10, width: 300, height: 200);
var content = card.Deflate(16);
var shape = new RoundedRectF64(card, radius: 12);

var zoom = Matrix3x2F64.CreateScale(2) * Matrix3x2F64.CreateTranslation(100, 0); // first the scale, then the move
Rect32 pixels = zoom.TransformBounds(card).RoundOut();

Color accent = Color.Parse("#336699");
Color hover = Color.Lerp(accent, Colors.White, 0.2);
```

| Type | What it is |
| :--- | :--- |
| `PointF64`, `PointF32`, `Point32` | A place |
| `SizeF64`, `SizeF32`, `Size32` | A width and a height, and also the way from one point to another |
| `RectF64`, `RectF32`, `Rect32` | A rectangle, as its four edges |
| `RoundedRectF64` | A rectangle with four elliptic corners, as CSS has them |
| `InsetsF64` | A distance for each side of a rectangle: a margin or a padding |
| `Matrix3x2F64`, `Matrix3x2F32` | Scale, rotation, skew and translation |
| `Matrix4x4F64` | Perspective and 3D transforms for planes in space |
| `Color` | A color with an alpha, in linear light. The type to compute with |
| `ColorRgba8` | sRGB with 8 bits. The type to store: `#rrggbbaa`, or a pixel of an image |
| `Colors` | The named colors of CSS |
| `TextRange` | A part of a text, from a start to an end |

The end of a name is the type of its numbers: `F64` is `double`, `F32` is `float`, `32` is `int`. **Use `F64`.** `F32` is for data of the GPU.

A conversion that keeps every value is implicit, such as `PointF32` to `PointF64`, `RectF64` to `RoundedRectF64`, or `ColorRgba8` to `Color`. Any other one needs a cast, and so do the types of `System.Numerics`.

## Points and sizes

`point - point` is a size, and `point + size` and `point - size` are points. Two points cannot be added.

`IsEmpty` of a size means that it has no area. A horizontal way is empty too, but not zero: compare it with `SizeF64.Zero`.

## Rectangles

- **The constructor takes four edges**, or a corner and a size. `FromSize` takes a corner, a width and a height.
- The left and the top edge belong to a rectangle, the right and the bottom edge do not. So rectangles side by side share no point.
- A rectangle without a width or a height is empty: it contains nothing, and `Union` ignores it. To collect the bounds of points or lines, use `RectF64.FromPoints`.
- `RoundOut` gives all pixels that a rectangle touches, and `Round` moves each edge to the nearest border between two pixels. A cast to `Rect32` cuts the digits off.
- `Inflate` and `Deflate` take one number for all sides, or an `InsetsF64`.
- The radii of a `RoundedRectF64` shrink together if they do not fit. So a huge radius gives a pill.

## Matrices

![A van that is moved, enlarged, mirrored, turned, skewed and fitted into a rectangle](img/gallery/transforms.png)

- **`first * second` does `first` first**, as in `System.Numerics`.
- **Start with `Matrix3x2F64.Identity`.** `default` moves every point to the origin.
- A rotation takes radians. With y going down, a positive angle turns clockwise.
- `CreateFromRects` moves and scales one rectangle onto another one.
- `TryInvert` returns `false` if there is no inverse. Use the inverse to find what is below the mouse.
- `Matrix4x4F64` adds 3D translation, scale, rotation around an axis (`CreateRotationX`, `CreateRotationY`, `CreateRotationZ`, `CreateRotation`) and `CreatePerspective`, with the same row-vector multiplication order (`first * second`) and an implicit conversion from `Matrix3x2F64`. `Transform` returns `(X, Y, Z, W)` before the division by `w`.

```csharp
var cardTransform = Matrix4x4F64.CreateTranslation(-150, -100, 0)
    * Matrix4x4F64.CreateRotationY(0.5)
    * Matrix4x4F64.CreatePerspective(800)
    * Matrix4x4F64.CreateTranslation(150, 100, 0);
var (x, y, z, w) = cardTransform.Transform(new PointF64(300, 200));
```

## Colors

- **`Colors.Teal`, `Color.Parse("#336699")` and `Color.FromSrgb(0x33, 0x66, 0x99)`** take the usual numbers of a color.
- **`Color.FromLinear` takes linear light**, and `R`, `G` and `B` of a `Color` are linear light too: 0.5 is half of the light, which is `#bcbcbc` and not `#808080`. `Color.FromEncodedSrgb` takes the usual numbers from 0 to 1.
- **`WithAlpha(0.5)`** makes a color transparent. A `Color` is not multiplied by its alpha. `ToPremultiplied` and `FromPremultiplied` convert.
- `Color.Lerp` mixes in linear light. With `ColorSpace.EncodedSrgb`, it mixes as CSS does with `#rrggbb` colors, and with `ColorSpace.Oklab` in steps that look equal. In a space with a hue, such as `ColorSpace.Hsl`, a `HueDirection` says which way it goes around the circle of colors.
- **`ColorComponents`** has the numbers of a color in any `ColorSpace`, as CSS writes them. Each of them can be missing, as `none`. `ConvertTo` and `Lerp` have the rules of CSS for this, and the docs of `ColorSpace` list the numbers with their ranges. In `Hsl` and `Hwb`, `First` is the hue in degrees; in `Lch` and `Oklch`, `Third` is the hue in degrees.
- `FromHsl`, `FromOklab`, `FromOklch`, `FromDisplayP3` and `FromRec2020` take the numbers of other color spaces. They compute powers or roots, so make such a color once, and not for every pixel.
- A color that sRGB does not have, such as a strong one of Display P3, has numbers below 0 or above 1. They stay until the cast to `ColorRgba8`, which clips them. `FitTo(ColorSpace.EncodedSrgb)` finds the strongest color with this hue and lightness that sRGB has, as CSS Color 4 describes it.
- Each `ColorRgba8` survives the way to `Color` and back.

```csharp
// color-mix(in hsl longer hue, red 30%, blue)
var mix = Color.Lerp(Colors.Red, Colors.Blue, 0.7, ColorSpace.Hsl, HueDirection.Longer);

// hwb(none 20% 40% / 0.5)
var written = new ColorComponents(ColorSpace.Hwb, null, 0.2, 0.4, 0.5);

// oklch(0.7 0.35 150) on a display with sRGB
var shown = Color.FromOklch(0.7, 0.35, 150).FitTo(ColorSpace.EncodedSrgb);
```

## Text and special numbers

- `ToString` and `Parse` are the same in every culture, and `Parse` gives back an equal value. A point is `1.5, 2`, and a color is `#336699`, or `color(srgb-linear 0.5 0.25 1.5)` if 8 bits are not enough.
- No method hangs or throws because a number is `NaN`, infinite or huge. The XML docs of each method say what it gives. A rectangle with an edge of `NaN` is empty.
- `==` never finds `NaN` equal, but `Equals` does, as for `double`.

## Many values

Methods with spans convert many values at once. They allocate nothing, and give the same as the method for one value (for a point with an infinite coordinate, see `Transform`):

```csharp
matrix.Transform(points, result);          // PointF64 to PointF64, also in place, or to PointF32
RectF64 bounds = RectF64.FromPoints(points);
Color.FromSrgb(colors8, colors);           // ColorRgba8 to Color
Color.ToSrgb(colors, colors8);             // Color to ColorRgba8
```

A result must not overlap with its source, except in `Transform` in place. The methods throw if it does, or if it is too short.

`MemoryMarshal.Cast<byte, ColorRgba8>` makes colors of the bytes of an image: a span of values is a span of their numbers, in the order of the constructor and without a gap.

Pass points, sizes, rectangles and colors by value, and matrices and `RoundedRectF64` with `in`. With NativeAOT on x64, `Color.ToSrgb` is about three times as fast if you set `IlcInstructionSet` to `native`, or to a list with AVX2 or AVX-512.
