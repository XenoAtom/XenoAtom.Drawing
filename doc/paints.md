# Paints: colors, gradients and images

A `Paint` is what fills a shape or a stroke. It is a color, or it refers to a source of colors: a `LinearGradient` or an `ImagePaint`. Colors and sources become a paint by themselves:

```csharp
recorder.FillRect(card, Colors.SteelBlue);
recorder.FillRect(card, new LinearGradient(card.TopLeft, card.BottomLeft, Colors.White, Colors.SteelBlue));
```

A paint is a small value. A source is an object that never changes, and all threads can use it. Keep one that you draw again: a paint only refers to it, and an equal gradient is another object.

`WithOpacity` makes any paint more transparent:

```csharp
recorder.FillEllipse(circle, new Paint(gradient).WithOpacity(0.5f));
```

## Linear gradients

The colors of a `LinearGradient` change along a line from `Start` to `End`, and are the same across it.

- **The points are in the space of the shape**, not relative to its size. The matrix of a call moves the shape and its gradient together.
- `Transform` is a matrix for the gradient alone. It goes from the space of the gradient to the one of the shape.
- `Spread` says what is before the start and after the end: `Pad` goes on with the first and the last color, `Repeat` starts again, and `Reflect` goes back and forth.

```csharp
var stripes = new LinearGradient(new(0, 0), new(10, 0), Colors.Teal, Colors.Gold) { Spread = GradientSpread.Reflect };
recorder.FillRoundedRect(new RoundedRectF64(new(20, 20, 220, 120), 8), stripes);
```

## Images

An `ImagePaint` fills a shape with an image, once or as a pattern. See [Images](images.md#patterns-and-images-in-other-shapes).

```csharp
recorder.FillRoundedRect(new RoundedRectF64(new(20, 20, 220, 120), 8), new ImagePaint(paper) { TileX = ImageTile.Repeat, TileY = ImageTile.Repeat });
```

## What is mixed

`Interpolation` says which numbers are mixed between two colors of a gradient:

| Value | What it mixes | When |
| :--- | :--- | :--- |
| `Oklab`, the default | Numbers that were made so that equal steps look equal | For most gradients |
| `Srgb` | The numbers of `#rrggbb` | For content that must look as in CSS, SVG and most programs for drawing |
| `Linear` | The light | To go on with what blending does. The dark colors take little of the way |

This has nothing to do with the [blending](vulkan.md#colors-and-formats) of the finished color with what is below it.

Colors are multiplied by their alpha before they are mixed. So a color that goes over into a transparent one only fades, and `Colors.Transparent` leaves no gray in it.

## Special cases

- A gradient without a length, whose start is its end or whose matrix has no inverse, is its last color everywhere.
- A gradient with a number that is infinite or `NaN`, in its points, its colors or its matrix, draws nothing. So does one whose colors are all transparent.
- An alpha below 0 counts as 0, and one above 1 as 1. An alpha or an opacity below 1.2e-38 draws nothing, because a GPU can take such a number as 0.
- Light above 1e30 counts as 1e30 in a gradient.
- A `GradientSpread` that does not exist counts as `Pad`.
- The color of a pixel is the one in its middle. A gradient that repeats within less than two pixels gives a pattern, not a mean color.
