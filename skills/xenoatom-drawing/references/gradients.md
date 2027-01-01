# Gradients

A `Paint` is a color, a gradient or an `ImagePattern`. Each converts to it, so pass them directly.

| Type | Constructors |
| :--- | :--- |
| `LinearGradient` | `(start, end, color, color)`, `(start, end, stops)` |
| `RadialGradient` | `(center, radius, color, color)`, `(center, radius, stops)`, and with two circles: `(startCenter, startRadius, endCenter, endRadius, …)` |
| `SweepGradient` | `(center, stops)`, `(center, startAngle, stops)`, `(center, startAngle, endAngle, stops)` |

```csharp
recorder.FillRect(card, new LinearGradient(card.TopLeft, card.BottomLeft, Colors.White, Colors.SteelBlue));

var heat = new LinearGradient(card.TopLeft, card.TopRight, [new(0, Colors.Red), new(0.3, Colors.Gold), new(1, Colors.Teal)]);
recorder.FillRect(card, heat);

recorder.FillEllipse(circle, new Paint(heat).MultiplyOpacity(0.5)); // any paint, more transparent
```

- **Points are in the space of the shape**, not fractions from 0 to 1. Take them from the corners of the rectangle.
- A gradient never changes. Keep it in a field: a new one costs again, and a redraw history sees it as a change.
- To use one gradient for shapes at different places, draw each shape at the origin with a matrix. The matrix moves both.
- Two stops at the same offset make a hard edge.
- A sweep starts at the right and goes clockwise. For `conic-gradient` of CSS, start at `-Math.PI / 2`.

| Property, set with `{ }` | Default | For |
| :--- | :--- | :--- |
| `Spread` | `Pad` | `Repeat` and `Reflect` for stripes |
| `Interpolation` | `ColorSpace.Oklab` | `EncodedSrgb` to match SVG, CSS with `#rrggbb`, canvas and Skia |
| `HueDirection` | `Shorter` | The way around the wheel with `Oklch`, `Hsl`, `Hwb`, `Lch` |
| `IsAlphaSeparate` | `false` | `true` for SVG and canvas, which do not premultiply |
| `Gamut` | none | `EncodedSrgb` weakens colors that a screen cannot show |
| `Transform` | identity | An ellipse from a radial gradient |

```csharp
var stripes = new LinearGradient(new(0, 0), new(10, 0), Colors.Teal, Colors.Gold) { Spread = GradientSpread.Reflect };

// The same picture as <linearGradient> of SVG
var svg = new LinearGradient(card.TopLeft, card.TopRight, Colors.Red, Colors.Blue.WithAlpha(0))
{
    Interpolation = ColorSpace.EncodedSrgb,
    IsAlphaSeparate = true,
};

// An elliptic one: a circle around the origin, scaled and moved
var ellipse = new RadialGradient(PointF64.Zero, 1, Colors.White, Colors.Navy)
{
    Transform = Matrix3x2F64.CreateScale(card.Width / 2, card.Height / 2)
        * Matrix3x2F64.CreateTranslation(card.Center.X, card.Center.Y),
};
```

A fade to `Colors.Transparent` keeps its hue. It does not turn gray, unless `IsAlphaSeparate` is set. Bands are dithered away by the renderer.
