# CSS boxes, colors and transforms

Set `BlendSpace = BlendSpace.EncodedSrgb` in the `RenderOptions` for the look of a browser.

| CSS | Here |
| :--- | :--- |
| `background-color` | `FillRect`, `FillRoundedRect` |
| `border-radius` | `RoundedRectF64` with four radii |
| `border` of one color | `StrokeRoundedRect` on the box deflated by half the width |
| `border` with different widths | `ClipOut` of the inner box, then fill the outer box |
| Sides of different colors | One polygon per side, in a layer with `IsSeamless = true` |
| `border-style: dashed` | `Stroke.Dashes` |
| `border-style: dotted` | `Cap = LineCap.Round, Dashes = [0, 2 * width]` |
| `box-shadow: x y blur spread color` | `new Shadow { Offset = new(x, y), Blur = blur, Spread = spread, Color = color }`, the same numbers, drawn before the box |
| `box-shadow: inset` | `IsInner = true`, drawn after the box |
| `overflow: hidden` | `Clip`. With round corners add a layer with `IsCutOnce` |
| `background-image: url()` | `DrawImage`, or an `ImagePattern` that repeats |
| `object-fit: cover` | `DrawImage` in a larger rectangle inside a `Clip` |
| `image-rendering: pixelated` | `ImageFilter.Pixelated` |
| `opacity` | `using (recorder.Layer(0.5))` around the group |
| `visibility`, `z-index` | Leave out, or order the calls |
| `color-mix()`, `oklch()` | `ColorComponents.Lerp`, `Color.FromOklch` |

Blur, `filter`, `backdrop-filter`, `mask`, `mix-blend-mode` and 3D transforms are in the skill `xenoatom-drawing-effects`. Fonts and lines are in `xenoatom-drawing-text`.

## Gradients

CSS measures `linear-gradient(angle, …)` along a line through the center, long enough to reach the corners. 0deg points up, and 90deg right:

```csharp
static LinearGradient FromCss(RectF64 box, double degrees, params ReadOnlySpan<GradientStop> stops)
{
    double angle = degrees * Math.PI / 180;
    var direction = new SizeF64(Math.Sin(angle), -Math.Cos(angle));
    double half = (Math.Abs(box.Width * direction.Width) + Math.Abs(box.Height * direction.Height)) / 2;
    return new LinearGradient(box.Center - direction * half, box.Center + direction * half, stops)
    {
        Interpolation = ColorSpace.EncodedSrgb, // for #rrggbb and named colors
    };
}
```

- `radial-gradient(circle at center, …)` is `new RadialGradient(box.Center, radius, stops)`. For an ellipse scale with `Transform`.
- `conic-gradient(…)` is `new SweepGradient(box.Center, -Math.PI / 2, stops)`.
- `repeating-linear-gradient` is one period with `Spread = GradientSpread.Repeat`.

## Transforms

`transform: A B` applies B first: write `B * A`. With `transform-origin` at `p`:

```csharp
static Matrix3x2F64 AroundOrigin(Matrix3x2F64 transform, PointF64 p)
    => Matrix3x2F64.CreateTranslation(-p.X, -p.Y) * transform * Matrix3x2F64.CreateTranslation(p.X, p.Y);
```

## A card

```csharp
// background: #fff; border: 1px solid #ddd; border-radius: 8px; box-shadow: 0 2px 8px rgba(0,0,0,.15)
var rounded = new RoundedRectF64(box, 8);
recorder.DrawShadow(rounded, new Shadow { Offset = new(0, 2), Blur = 8, Color = Colors.Black.WithAlpha(0.15) });
recorder.FillRoundedRect(rounded, Colors.White);
recorder.StrokeRoundedRect(rounded.Deflate(0.5), new Stroke(1), Color.Parse("#ddd"));
```
