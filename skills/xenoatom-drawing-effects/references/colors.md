# Change the colors of a group

```csharp
// Disabled: nearly gray and paler
using (recorder.Layer(new LayerOptions { ColorMatrix = ColorMatrix.CreateSaturation(0.2), Opacity = 0.6 }))
{
    recorder.Draw(picture);
}
// All in one color, as an icon. Only the alpha stays
using (recorder.Layer(new LayerOptions { TintColor = Colors.Teal }))
{
    recorder.Draw(picture);
}
```

| `ColorMatrix.` | CSS |
| :--- | :--- |
| `CreateGrayscale(1)` | `grayscale(1)` |
| `CreateSaturation(1.5)` | `saturate(1.5)` |
| `CreateBrightness(1.2)` | `brightness(1.2)` |
| `CreateContrast(1.2)` | `contrast(1.2)` |
| `CreateSepia(1)` | `sepia(1)` |
| `CreateInversion(1)` | `invert(1)` |
| `CreateHueRotationDegrees(90)` | `hue-rotate(90deg)` |
| `CreateOpacity(0.5)` | `opacity(0.5)` |
| `AlphaOnly`, `LuminanceToAlpha`, `Identity` | `SourceAlpha`, `luminanceToAlpha` of SVG |

For one image, `ImageOptions.TintColor` and `Opacity` need no layer.

## A matrix of your own

20 numbers in the order of SVG: four rows for red, green, blue and alpha, each with five factors. The last of each row is added, where 1 is full and **not 255**.

```csharp
var swapRedAndBlue = new ColorMatrix(
[
    0, 0, 1, 0, 0,
    0, 1, 0, 0, 0,
    1, 0, 0, 0, 0,
    0, 0, 0, 1, 0,
]);
```

It works on colors that are not multiplied by their alpha.

## Which numbers

The matrix works on linear light, unless the frame or the layer mixes `EncodedSrgb`. Contrast, sepia and inversion look different in the two. For the result of CSS, use a step with its own space:

```csharp
private static readonly ColorMatrixFilter s_contrast = new(ColorMatrix.CreateContrast(1.4)) { BlendSpace = BlendSpace.EncodedSrgb };
```

and pass it as `LayerOptions.Filter`. To combine two matrices, chain two `ColorMatrixFilter`: color steps that follow each other run as one.

## Curves

`ColorCurveFilter` has one curve for each channel, as `feComponentTransfer`:

```csharp
// Posterize to four levels
var steps = ColorCurve.CreateSteps(0, 0.33, 0.66, 1);
var poster = new ColorCurveFilter { Red = steps, Green = steps, Blue = steps, BlendSpace = BlendSpace.EncodedSrgb };

// A duotone: gray first, then a table from the dark to the light color
var duotone = new ColorCurveFilter
{
    Input = new ColorMatrixFilter(ColorMatrix.CreateGrayscale(1)) { BlendSpace = BlendSpace.EncodedSrgb },
    Red = ColorCurve.CreateTable(0.1, 1),
    Green = ColorCurve.CreateTable(0.1, 0.8),
    Blue = ColorCurve.CreateTable(0.4, 0.6),
    BlendSpace = BlendSpace.EncodedSrgb,
};
```

`CreatePower(factor, exponent, start)` is a gamma curve, `CreateLine(slope, start)` a straight one.
