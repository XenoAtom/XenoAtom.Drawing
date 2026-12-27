# Paints: colors, gradients and images

A `Paint` fills a shape or a stroke. It is a color, a gradient or an image, and each of them can be given directly:

```csharp
recorder.FillRect(card, Colors.SteelBlue);
recorder.FillRect(card, new LinearGradient(card.TopLeft, card.BottomLeft, Colors.White, Colors.SteelBlue));
```

Gradients and images never change, and all threads can use them. Keep one that you draw again.

`MultiplyOpacity` makes any paint more transparent:

```csharp
recorder.FillEllipse(circle, new Paint(gradient).MultiplyOpacity(0.5));
```

## Gradients

![A linear gradient, a radial one, one between two circles, and a sweep](img/gradients.png)

| Type | Its colors change |
| :--- | :--- |
| `LinearGradient` | Along a line from `Start` to `End`, and are the same across it |
| `RadialGradient` | From the center of a circle to its edge, or from one circle to another, as SVG and the canvas of HTML have it |
| `SweepGradient` | Around a point, as the `conic-gradient` of CSS |

```csharp
var ball = new RadialGradient(new(40, 40), 0, new(50, 50), 50, Colors.White, Colors.SteelBlue); // from a point to a circle around it
recorder.FillEllipse(new RectF64(0, 0, 100, 100), ball);
```

**The points are in the space of the shape**, not relative to its size. So a gradient from the top to the bottom of a card takes the corners of this card. The matrix of a call moves the shape and its gradient together, and `Transform` is a matrix for the gradient alone.

### Stops

A gradient takes two colors or a list of stops. A stop is a color at an offset, where 0 is the start and 1 the end:

```csharp
recorder.FillRect(card, new LinearGradient(card.TopLeft, card.TopRight, [new(0, Colors.Red), new(0.3, Colors.Gold), new(1, Colors.Teal)]));
```

Two stops at the same offset are a hard change from the first color to the second. There can be any number of stops.

`MiddleOffset` moves the place where the way to the next color is half done, as the color hint of CSS:

```csharp
// linear-gradient(to right, red 10%, 20%, blue 50%)
var hint = new LinearGradient(card.TopLeft, card.TopRight, [new(0.1, Colors.Red) { MiddleOffset = 0.2 }, new(0.5, Colors.Blue)]) { Interpolation = ColorSpace.EncodedSrgb };
```

### Before the start and after the end

```csharp
var stripes = new LinearGradient(new(0, 0), new(10, 0), Colors.Teal, Colors.Gold) { Spread = GradientSpread.Reflect };
recorder.FillRoundedRect(new RoundedRectF64(new(20, 20, 220, 120), 8), stripes);
```

![Pad, Repeat and Reflect](img/spreads.png)

`Pad`, the default, goes on with the first and the last color. `Repeat` starts again, and `Reflect` goes back and forth.

A stop can also be there, with an offset below 0 or above 1. `Pad` shows its color. `Repeat` and `Reflect` repeat what is between 0 and 1, so there it only counts through the mix with the next stop.

**`repeating-linear-gradient` of CSS** repeats what is between its first and its last stop. So let the gradient start and end there:

```csharp
// repeating-linear-gradient(to right, teal 10px, gold 30px)
var repeated = new LinearGradient(new(card.Left + 10, 0), new(card.Left + 30, 0), Colors.Teal, Colors.Gold)
{
    Spread = GradientSpread.Repeat,
    Interpolation = ColorSpace.EncodedSrgb,
};
```

### Sweeps

A sweep needs a list of stops. It goes once around the point, clockwise, from the direction of x or from another angle:

```csharp
var wheel = new SweepGradient(new(50, 50), [new(0, Colors.Red), new(1.0 / 3, Colors.Lime), new(2.0 / 3, Colors.Blue), new(1, Colors.Red)]);
recorder.FillEllipse(new RectF64(0, 0, 100, 100), wheel);

// From the top, as conic-gradient of CSS does by default
var fromTop = new SweepGradient(center, -Math.PI / 2, stops);

// The canvas of HTML: createConicGradient(0.5, 60, 60)
var conic = new SweepGradient(new(60, 60), 0.5, stops) { Interpolation = ColorSpace.EncodedSrgb, IsAlphaSeparate = true };
```

The angles are in radians, and 0 is the direction of x. With a second angle, the colors only take a part of the circle, and the rest has the last one. `Repeat` fills it with the same colors again. If the second angle is smaller, the colors turn the other way.

## Images

An `ImagePattern` fills a shape with an image, once or as a pattern. [Images](images.md#patterns-and-images-in-other-shapes) has more about it:

```csharp
recorder.FillRoundedRect(new RoundedRectF64(new(20, 20, 220, 120), 8), new ImagePattern(paper) { TileX = ImageTile.Repeat, TileY = ImageTile.Repeat });
```

![A picture of a bird with four ways to go on around it, a present, a candy cane, a word filled with fruits, and waves](img/gallery/patterns.png)

## How colors are mixed

The `Interpolation` of a gradient says what is between two of its colors. These are the common ones:

| `ColorSpace` | What it mixes | When | Black to white, blue to yellow, red to lime, white to blue, violet to orange |
| :--- | :--- | :--- | :--- |
| `Oklab`, the default | Numbers that were made so that equal steps look equal | For most gradients: the colors in the middle stay strong | ![Mixed in Oklab](img/interpolation-oklab.png) |
| `EncodedSrgb` | The numbers of `#rrggbb` | For content that must look as in CSS, SVG and most programs for drawing | ![Mixed in sRGB](img/interpolation-encodedsrgb.png) |
| `Linear` | The light | To go on with what blending does | ![Mixed in linear light](img/interpolation-linear.png) |

There are also `Lab`, `DisplayP3`, `A98Rgb`, `ProPhotoRgb` and `Rec2020`, and `Oklch`, `Lch`, `Hsl` and `Hwb`, which have a hue. Between two hues, the way goes around the circle of all colors. `HueDirection` says on which side:

```csharp
// linear-gradient(to right in oklch longer hue, red, blue)
var rainbow = new LinearGradient(card.TopLeft, card.TopRight, Colors.Red, Colors.Blue) { Interpolation = ColorSpace.Oklch, HueDirection = HueDirection.Longer };
```

A `Color` is linear light, so it cannot say which hue a gray has. A stop with [`ColorComponents`](primitives.md#colors) keeps the numbers as they were written, also a missing one. The gradient converts them to its space by the rules of CSS:

```csharp
// linear-gradient(to right in oklch, oklch(0.6 0 120), oklch(0.7 0.2 none))
var written = new LinearGradient(card.TopLeft, card.TopRight,
[
    new(0, new ColorComponents(ColorSpace.Oklch, 0.6, 0, 120)),
    new(1, new ColorComponents(ColorSpace.Oklch, 0.7, 0.2, null)),
]) { Interpolation = ColorSpace.Oklch };
```

Colors are multiplied by their alpha before they are mixed. So a color that goes over into `Colors.Transparent` only fades, and there is no gray in it. This is what CSS does. Only a hue is not multiplied: in a space with one, it turns to the hue of the transparent color, unless that color is a gray. **SVG and the canvas of HTML** mix the numbers and the alpha each for themselves:

```csharp
// <stop stop-color="red"/><stop offset="1" stop-color="blue" stop-opacity="0"/>
var svg = new LinearGradient(card.TopLeft, card.TopRight, Colors.Red, Colors.Blue.WithAlpha(0)) { Interpolation = ColorSpace.EncodedSrgb, IsAlphaSeparate = true };
```

This has nothing to do with the [blending](rendering.md#colors) of the finished color with what is below it.

### Fitting the colors to a screen

Two colors of sRGB can have colors between them that an sRGB screen cannot show. By default the gradient keeps them. A target with a limited range cuts off each channel, which can change the hue.

Set `Gamut` to fit the colors **after** mixing them, as [`Color.FitTo`](primitives.md#colors) does for one color. In this example the middle on sRGB is `#008996`. Without fitting it is `#0097ba`.

```csharp
var strip = new LinearGradient(card.TopLeft, card.TopRight, Color.Parse("#1a1"), Color.Parse("#23f"))
{
    Interpolation = ColorSpace.Oklch,
    Gamut = ColorSpace.EncodedSrgb,
};
recorder.FillRect(card, strip);
```

Choose the gamut of the destination, for example `ColorSpace.DisplayP3` on a P3 screen. The renderer prepares the fitted colors once for each way of blending. Keep the gradient to reuse that work. The [gallery](gallery.md#color-spaces) shows both strips.

## No bands

A target with 8 bits has 256 steps for each number. In a gradient that changes slowly, each step would be a band that the eye sees. So gradients, [shadows](effects.md) and blurs get a fine pattern there: 8 × 8 pixels that differ by at most one step, with the right color as their mean. A target with 10 bits gets it with its smaller steps, and one with 16 bits or floats needs none. Where there is only one color, there is no pattern.

An [encoded canvas](surfaces.md) leaves out the pattern to keep the rounded colors for the next draw, so a slow gradient there can have bands.

## Special cases

- A gradient without a length is its last color everywhere: its start is its end, both angles are equal, or its matrix has no inverse.
- A gradient draws nothing if it has no stops, if one of its numbers is infinite or `NaN`, or if a radius is negative.
- If no circle of a `RadialGradient` contains the other, some points are on no circle between or beyond them. Nothing is drawn there.
- A stop with an offset below the one before it counts as if both had the same.
- A linear or radial gradient that repeats all of its colors within less than a pixel is the mean of their light, or of the numbers of sRGB if the target is blended in them. CSS takes the mean of the numbers of sRGB, also for a gradient without a length that repeats. A sweep is always that fine close to its center, and gives a pattern there.
- Before the first color and after the last one, a number that is missing in this color is 0. Between two colors, it is the one of the other color.
- A `MiddleOffset` before its own color counts as at it, so the next color begins at once. One after the next color moves that color there. The one of the last stop does not count.
- Close to a `MiddleOffset` at one of its colors, the curve is very steep. The first 1/4096 of the way beside this color has a straight line instead.
- A frame has room for the colors of half a million different gradients with two stops.
