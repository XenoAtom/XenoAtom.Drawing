# Values: points, rectangles, matrices and colors

`XenoAtom.Drawing.Primitives` has the values that everything else is made of. It knows nothing of pixels or of a GPU, and its only dependency is `XenoAtom.Collections`. All values are small `readonly struct` types in the namespace `XenoAtom.Drawing`.

```csharp
var card = RectF64.FromSize(left: 20, top: 10, width: 300, height: 200);
var content = card.Deflate(16);
var shape = new RoundedRectF64(card, radius: 12);

var zoom = Matrix3x2F64.CreateScale(2) * Matrix3x2F64.CreateTranslation(100, 0); // first the scale, then the move
Rect32 pixels = zoom.TransformBounds(card).RoundOut();

Color accent = Color.Parse("#336699");
Color hover = Color.Lerp(accent, Colors.White, 0.2);
ColorRgba8 stored = (ColorRgba8)hover;
```

## The types

| Type | What it is |
| :--- | :--- |
| `PointF64`, `PointF32`, `Point32` | A place |
| `SizeF64`, `SizeF32`, `Size32` | A width and a height, and also the way from one point to another |
| `RectF64`, `RectF32`, `Rect32` | A rectangle, stored as its four edges |
| `RoundedRectF64` | A rectangle with four elliptic corners, as CSS has them |
| `InsetsF64` | A distance for each side of a rectangle: a margin or a padding. `Inflate` and `Deflate` take it, or one number for all sides |
| `Matrix3x2F64`, `Matrix3x2F32` | Scale, rotation, skew and translation |
| `Color` | Linear light with an alpha, in four `float`. The type to compute with |
| `ColorRgba8` | sRGB with 8 bits. The type to store: `#rrggbbaa`, or a pixel of an image |
| `Colors` | The named colors of CSS |

The end of a name is the type of its numbers: `F64` is `double`, `F32` is `float`, `32` is `int`. **Use `F64` by default.** `F32` is for coordinates that are already pixels of a device, and for data of the GPU.

Between these types, a conversion is implicit when it keeps every value, such as `PointF32` to `PointF64` or `ColorRgba8` to `Color`. Otherwise it needs a cast, and so do the types of `System.Numerics`.

## Rules

**Points and sizes.** `point - point` is a size, `point + size` is a point, and two points cannot be added. `IsEmpty` of a size asks for an area: a horizontal way has none, and is not zero. Compare it with `SizeF64.Zero`.

**Rectangles**

- The constructor takes four edges, or a corner and a size. `FromSize` takes a corner, a width and a height as numbers.
- The left and the top edge belong to a rectangle, the right and the bottom edge do not. So rectangles side by side share no point.
- A rectangle without a width or a height is empty: it contains nothing, and `Union` ignores it. The bounds of a horizontal line are such a rectangle. To collect bounds, use `RectF64.FromPoints` with all points, or `PointF64.Min` and `PointF64.Max`.
- `RoundOut` gives all pixels that a rectangle touches, up to ±2³⁰. A cast to `Rect32` cuts the digits off.
- The radii of a `RoundedRectF64` shrink together when they do not fit, so a huge radius gives a pill.

**Matrices**

- `first * second` does `first` first, as in `System.Numerics`. A cast converts to and from its `Matrix3x2`.
- `default(Matrix3x2F64)` is not the identity. It moves every point to the origin. Start with `Matrix3x2F64.Identity`.
- `CreateFromRects` moves and scales one rectangle onto another one.
- A rotation takes radians. With y pointing down, a positive angle turns clockwise.
- `TryInvert` returns `false` when a matrix makes a line or a point of the plane, or when a number is not finite. A tiny scale has an inverse.

**Colors**

- The numbers of a `Color` are linear light, where 0.5 is half of the light. The numbers of `#rrggbb` are not: `Color.FromSrgb` takes them as bytes, and `Color.FromSrgbF32` from 0 to 1. `Color.FromLinear` takes linear light.
- `Color` is not premultiplied. `ToPremultiplied` and `FromPremultiplied` convert.
- Red, green and blue are the primaries of sRGB. A color of Display P3 or Rec. 2020 can have numbers below 0 or above 1. They are kept until the cast to `ColorRgba8`, which clips them.
- `Color.Lerp` goes through linear light. Use `ColorInterpolation.EncodedSrgb` to get what CSS does with `#rrggbb` colors, and `ColorInterpolation.Oklab` for steps that look equal.
- The conversions between `Color` and `ColorRgba8` are exact: every `ColorRgba8` survives the way to `Color` and back, and every other color becomes the nearest one.

**Special numbers.** No method hangs or throws because a number is `NaN`, infinite or huge, and the documentation of each method says what it gives. A rectangle with an edge of `NaN` is empty. `==` never finds `NaN` equal, but `Equals` does, as for `double`.

**Text.** `ToString` and `Parse` are the same in every culture, and `Parse` gives back a value equal to the one that `ToString` wrote. A point is `1.5, 2`, a color is `#336699`, or `color(srgb-linear 0.5 0.25 1.5)` when 8 bits are not enough.

## Fast code

- Pass points, sizes, rectangles and colors by value. Pass matrices and `RoundedRectF64` with `in`.
- For many values, use the methods that take spans. They allocate nothing, and give the same as the method for one value (for a point with an infinite coordinate, see `Transform`):

```csharp
matrix.Transform(points, result);          // PointF64 to PointF64, also in place, or to PointF32
RectF64 bounds = RectF64.FromPoints(points);
Color.FromSrgb(colors8, colors);           // ColorRgba8 to Color
Color.ToSrgb(colors, colors8);             // Color to ColorRgba8
```

- A result must not overlap with its source, except for `PointF64` to `PointF64` in place. The methods throw when it does, or when it is too short.

- A span of values is a span of their numbers, in the order of the constructor and without a gap. `MemoryMarshal.Cast<byte, ColorRgba8>` makes colors of the bytes of an image, and `MemoryMarshal.Cast<PointF32, float>` makes numbers for a GPU.

The values stay in registers. A test reads the machine code of the JIT for each operation and for the loops over many values, on x64 with and without AVX and on ARM64, and fails when one goes through the stack without need. Only the calls of x64 Linux and Windows that are not inlined still pass some values in memory.

Nanoseconds for one value in a loop over 1000, on an Apple M4 Pro (ARM64) and an AMD Ryzen 9 9950X (x64):

| Operation | M4 Pro | Ryzen |
| :--- | ---: | ---: |
| `RectF64.Contains` of a point | 0.48 | 0.60 |
| `RectF64.Intersect` | 0.73 | 0.58 |
| `Matrix3x2F64.Transform` of a point | 0.49, with spans about 0.25 | 0.72, with spans 0.09 |
| `Matrix3x2F64.TransformBounds` | 1.70 | 1.28 |
| Product of two matrices | 1.06 | 0.98 |
| `Matrix3x2F64.TryInvert` | 4.2 | 5.5 |
| `ColorRgba8` to `Color` | 0.72, with spans 0.51 | 0.71, with spans 0.49 |
| `Color` to `ColorRgba8` | 1.39, with spans 1.28 | 1.73, with spans 0.57 |
| `Color.Lerp` in linear light | 0.97 | 1.01 |
| `Color.Lerp` in Oklab | 18 | 61 |
| `Color.Lerp` in encoded sRGB | 68 | 94 |

On x64, `Color.ToSrgb` with spans uses AVX-512 or AVX2 if there is one. With AVX2 only, it takes 1.2 ns for each color, and without both 1.6 ns. NativeAOT leaves both out by default: set `IlcInstructionSet` to `native` or to a list to get them.

The other spaces, such as `Color.FromOklch` or `Color.FromDisplayP3`, compute powers or roots with `double`: make such a color once, not for every pixel.
