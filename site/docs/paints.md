---
title: Paints and gradients
---
# Paints and gradients

A `Paint` fills a shape or a stroke. It is a color, a gradient or an image, and you can give each of them directly:

```csharp
recorder.FillRect(card, Colors.SteelBlue);
recorder.FillRect(
    card,
    new LinearGradient(card.TopLeft, card.BottomLeft, Colors.White, Colors.SteelBlue));
```

Gradients never change, and all threads can use them. Keep one that you draw again.

`MultiplyOpacity` makes any paint more transparent:

```csharp
recorder.FillEllipse(circle, new Paint(gradient).MultiplyOpacity(0.5));
```

## Gradients

| Type | Its colors change | In CSS |
| :--- | :--- | :--- |
| `LinearGradient` | Along a line, from `Start` to `End` | `linear-gradient` |
| `RadialGradient` | From a center to a circle, or from one circle to another | `radial-gradient` |
| `SweepGradient` | Around a point | `conic-gradient` |

![A sunset, a star, a ball, a wheel of colors, an umbrella, three ways to go on after the end, a galaxy, and a color that disappears](../img/gallery/gradients.png)

```csharp
// From a point to a circle around it
var ball = new RadialGradient(new(40, 40), 0, new(50, 50), 50, Colors.White, Colors.SteelBlue);
recorder.FillEllipse(new RectF64(0, 0, 100, 100), ball);
```

The points of a gradient are in the space of the shape. For a gradient from the top to the bottom of a card, use the corners of that card. The matrix of a call moves the shape and its gradient together.

### Stops

A gradient takes two colors, or a list of stops. A stop is a color at an offset, where 0 is the start and 1 is the end:

```csharp
recorder.FillRect(
    card,
    new LinearGradient(
        card.TopLeft,
        card.TopRight,
        [new(0, Colors.Red), new(0.3, Colors.Gold), new(1, Colors.Teal)]));
```

- Two stops at the same offset make a hard edge.
- A stop can also lie before the start or after the end.
- `MiddleOffset` moves the point where two colors are mixed half and half, as the color hint of CSS does.

### After the end

`Spread` chooses how colors extend before the start and after the end:

```csharp
var stripes = new LinearGradient(new(0, 0), new(10, 0), Colors.Teal, Colors.Gold)
{
    Spread = GradientSpread.Reflect,
};
recorder.FillRoundedRect(new RoundedRectF64(new(20, 20, 220, 120), 8), stripes);
```

![Pad, Repeat and Reflect](../img/spreads.png)

`Pad` is the default and goes on with the last color. `Repeat` starts again, and `Reflect` goes back and forth.

### Sweeps

A sweep goes clockwise around a point. It begins at the right, or at an angle that you choose:

```csharp
var wheel = new SweepGradient(
    new(50, 50),
    [
        new(0, Colors.Red),
        new(1.0 / 3, Colors.Lime),
        new(2.0 / 3, Colors.Blue),
        new(1, Colors.Red),
    ]);
recorder.FillEllipse(new RectF64(0, 0, 100, 100), wheel);

var fromTop = new SweepGradient(center, -Math.PI / 2, stops); // as conic-gradient
```

With a second angle, the colors take only a part of the circle. If it is smaller than the first, they go the other way.

## Images as a paint

An `ImagePattern` fills a shape, a line or a text with an image. [Patterns](images.md#patterns) shows how to repeat, move and scale it.

![A picture of a bird with four ways to go on around it, a present, a candy cane, the word YUM filled with fruits, and waves](../img/gallery/patterns.png)

## How colors are mixed

`Interpolation` chooses what is between two colors of a gradient:

| `ColorSpace` | Use it for | Example |
| :--- | :--- | :--- |
| `Oklab`, the default | Most gradients. The middle stays strong and even | ![Mixed in Oklab](../img/interpolation-oklab.png) |
| `EncodedSrgb` | The same colors as SVG, and as CSS with `#rrggbb` colors | ![Mixed in sRGB](../img/interpolation-encodedsrgb.png) |
| `Linear` | The same mix as light, and as [blending](rendering.md) | ![Mixed in linear light](../img/interpolation-linear.png) |

There are twelve spaces, also `DisplayP3`, `Lab` and `Rec2020`. Those with a hue, such as `Oklch` and `Hsl`, go around the color wheel. `HueDirection` chooses which way:

```csharp
// linear-gradient(to right in oklch longer hue, red, blue)
var rainbow = new LinearGradient(card.TopLeft, card.TopRight, Colors.Red, Colors.Blue)
{
    Interpolation = ColorSpace.Oklch,
    HueDirection = HueDirection.Longer,
};
```

![Twelve ways from the same red to the same blue, rings that take different ways around the hues, a radar, and strong colors that are cut and fitted](../img/gallery/color-spaces.png)

### Transparent stops

A color that fades into `Colors.Transparent` keeps its hue, as in CSS. There is no gray in the middle.

SVG and HTML canvas interpolate color and alpha separately. For the same result, set `IsAlphaSeparate`:

```csharp
// <stop stop-color="red"/><stop offset="1" stop-color="blue" stop-opacity="0"/>
var svg = new LinearGradient(card.TopLeft, card.TopRight, Colors.Red, Colors.Blue.WithAlpha(0))
{
    Interpolation = ColorSpace.EncodedSrgb,
    IsAlphaSeparate = true,
};
```

### Colors that a screen cannot show

Between two saturated colors, intermediate colors can fall outside sRGB. `Gamut` makes them weaker until they fit, and keeps their hue nearly the same:

```csharp
var strip = new LinearGradient(
    card.TopLeft,
    card.TopRight,
    Color.Parse("#1a1"),
    Color.Parse("#23f"))
{
    Interpolation = ColorSpace.Oklch,
    Gamut = ColorSpace.EncodedSrgb,
};
recorder.FillRect(card, strip);
```

## No bands

A gentle gradient on an 8-bit display can show color bands. The renderer automatically dithers by at most one color step to keep transitions smooth.
