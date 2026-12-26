# Paints: colors, gradients and images

A `Paint` is what fills a shape or a stroke. It is a color, or it refers to a source of colors: a gradient or an `ImagePattern`. Colors and sources become a paint by themselves:

```csharp
recorder.FillRect(card, Colors.SteelBlue);
recorder.FillRect(card, new LinearGradient(card.TopLeft, card.BottomLeft, Colors.White, Colors.SteelBlue));
```

A paint is a small value. A source is an object that never changes, and all threads can use it. Keep one that you draw again: a paint only refers to it, and an equal gradient is another object.

`MultiplyOpacity` makes any paint more transparent. It multiplies, so two calls with 0.5 give 0.25:

```csharp
recorder.FillEllipse(circle, new Paint(gradient).MultiplyOpacity(0.5));
```

## Gradients

| Type | Its colors change |
| :--- | :--- |
| `LinearGradient` | Along a line from `Start` to `End`, and are the same across it |
| `RadialGradient` | From the center of a circle to its edge, or from one circle to another, as SVG and the canvas of HTML have it |
| `SweepGradient` | Around a point, as the `conic-gradient` of CSS |

![A linear gradient, a radial one, one between two circles, and a sweep](img/gradients.png)

```csharp
var ball = new RadialGradient(new(40, 40), 0, new(50, 50), 50, Colors.White, Colors.SteelBlue);
recorder.FillEllipse(new RectF64(0, 0, 100, 100), ball);
```

All of them take two colors or a list of stops, only the sweep always a list. A stop is a color at an offset from 0, the start, to 1, the end:

```csharp
recorder.FillRect(card, new LinearGradient(card.TopLeft, card.TopRight, [new(0, Colors.Red), new(0.3, Colors.Gold), new(1, Colors.Teal)]));

var wheel = new SweepGradient(new(50, 50), [new(0, Colors.Red), new(1.0 / 3, Colors.Lime), new(2.0 / 3, Colors.Blue), new(1, Colors.Red)]);
recorder.FillEllipse(new RectF64(0, 0, 100, 100), wheel);
```

Two stops at the same offset are a hard change from the first color to the second. There can be any number of stops, and each counts, also if they are very close.

- **The points are in the space of the shape**, not relative to its size. The matrix of a call moves the shape and its gradient together.
- `Transform` is a matrix for the gradient alone. It goes from the space of the gradient to the one of the shape.
- `Spread` says what is before the start and after the end: `Pad` goes on with the first and the last color, `Repeat` starts again, and `Reflect` goes back and forth. The start and the end are the offsets 0 and 1, also if the first and the last stop are at other ones.
- The angles of a `SweepGradient` are in radians from the direction of x, clockwise if y points down. A point has an angle from 0 to 2π, and no other one. So a gradient that turns once, but starts somewhere else, needs `Repeat`.
- CSS counts from the top, so an angle there is 90° larger. `from 90deg` is a gradient that starts at 0, which is the default here. The default of CSS starts at the top:

```csharp
var fromTop = new SweepGradient(center, -0.5 * Math.PI, 1.5 * Math.PI, stops) { Spread = GradientSpread.Repeat };
```

```csharp
var stripes = new LinearGradient(new(0, 0), new(10, 0), Colors.Teal, Colors.Gold) { Spread = GradientSpread.Reflect };
recorder.FillRoundedRect(new RoundedRectF64(new(20, 20, 220, 120), 8), stripes);
```

![Pad, Repeat and Reflect](img/spreads.png)

## Images

An `ImagePattern` fills a shape with an image, once or as a pattern. See [Images](images.md#patterns-and-images-in-other-shapes).

```csharp
recorder.FillRoundedRect(new RoundedRectF64(new(20, 20, 220, 120), 8), new ImagePattern(paper) { TileX = ImageTile.Repeat, TileY = ImageTile.Repeat });
```

## What is mixed

`Interpolation` says which numbers are mixed between two colors of a gradient:

| Value | What it mixes | When | Black to white, blue to yellow, red to lime, white to blue, violet to orange |
| :--- | :--- | :--- | :--- |
| `Oklab`, the default | Numbers that were made so that equal steps look equal | For most gradients | ![Mixed in Oklab](img/interpolation-oklab.png) |
| `EncodedSrgb` | The numbers of `#rrggbb` | For content that must look as in CSS, SVG and most programs for drawing | ![Mixed in sRGB](img/interpolation-encodedsrgb.png) |
| `Linear` | The light | To go on with what blending does | ![Mixed in linear light](img/interpolation-linear.png) |

The pictures show why `Oklab` is the default:

- The numbers of sRGB go through gray from blue to yellow, and through a dark brown from red to lime.
- Linear light gets bright too fast from black to white, and is almost white for half of the way from white to blue.
- Oklab has neither fault: each part of the way changes about as much as the others, and the colors between two strong ones stay strong.

This has nothing to do with the [blending](vulkan.md#colors-and-formats) of the finished color with what is below it.

Colors are multiplied by their alpha before they are mixed. So a color that goes over into a transparent one only fades, and `Colors.Transparent` leaves no gray in it.

## Gradients that change

The `VulkanRenderer` computes the curves between the stops once, and keeps them for equal stops. So a gradient with two stops whose colors change in every frame costs about 2 microseconds each time if the target has the numbers of sRGB, and less than a tenth of that with linear light. To move, turn or scale the same stops costs almost nothing, also with a new gradient object.

## No bands

A target with 8 bits has 256 steps for each number. In a gradient that changes slowly, each step would be a band that the eye sees. So a gradient, and a [shadow](effects.md) too, gets a fine pattern there: 8 × 8 pixels that differ by at most one step, with the right color as their mean. A target with 10 bits gets it with its smaller steps, and one with 16 bits or floats needs none.

Only pixels between two different colors have the pattern. Before the start and after the end of a gradient, and in a shape with one color, each pixel has the same color.

## Special cases

- A gradient without a length is its last color everywhere: its start is its end, both circles are almost the same one, both angles are equal, or its matrix has no inverse.
- If no circle of a `RadialGradient` contains the other, some points are on no circle between or beyond them. Nothing is drawn there. Where several circles go through a point, the largest offset counts.
- A `RadialGradient` with a negative radius, or between two points, draws nothing. Neither does a gradient without stops.
- A stop with an offset below the one before it counts as if both had the same. Offsets are clipped to 0 to 1.
- A frame has room for the colors of half a million different gradients with two stops, or of fewer with more stops. The first one without a place ends the frame.
- A gradient with a number that is infinite or `NaN`, in its points, its colors or its matrix, draws nothing. So does one whose colors are all transparent.
- An alpha below 0 counts as 0, and one above 1 as 1. An alpha or an opacity below 1.2e-38 draws nothing, because a GPU can take such a number as 0.
- Light above 1e30 counts as 1e30 in a gradient.
- A `GradientSpread` that does not exist counts as `Pad`.
- The color of a pixel is the one in its middle. A gradient that repeats within less than two pixels gives a pattern, not a mean color.
