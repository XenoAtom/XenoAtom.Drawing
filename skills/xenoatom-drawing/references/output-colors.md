# Blending and the colors of the target

## Linear light or the numbers of sRGB

`RenderOptions.BlendSpace` decides how transparent colors and soft edges mix.

| `BlendSpace` | White at 50 % over black | Take it for |
| :--- | :--- | :--- |
| `Linear`, the default | `#bcbcbc` | New designs, 3D, photos |
| `EncodedSrgb` | `#808080` | The same look as browsers, Skia, GDI+, SVG files, Figma |
| `EncodedDisplayP3` | | A Display P3 canvas |

```csharp
var likeTheWeb = new RenderOptions { Background = Colors.White, BlendSpace = BlendSpace.EncodedSrgb };
```

- Gradients do not follow it. They have `Interpolation`, and filters have a `BlendSpace` for each step.
- For one part of a picture, use a layer: `recorder.Layer(new LayerOptions { BlendSpace = BlendSpace.EncodedSrgb })`.
- Opaque shapes look the same in both.
- Many faint strokes over each other can vanish in an 8-bit GPU target. Set `IsPrecise = true`. `BitmapRenderer` computes in floats anyway.

## Blend modes and the background

Blend modes, `ClearRect` and backdrops see only what **this picture** has drawn. The `Background` goes below the finished picture. If a `Multiply` layer shall see the paper, draw the paper as a rectangle first.

To go on with the pixels of an earlier frame, set `ContinuesTarget = true`, leave `Background` unset, and draw the whole target. A `DrawingSurface` does this for you.

## Text on the screen

| Option | Default | For |
| :--- | :--- | :--- |
| `SubpixelOrder` | `None` | `Rgb` or `Bgr` for LCD screens, over opaque pixels only |
| `IsSmallTextFitted` | `true` | `false` keeps the exact heights of small letters |
| `TextWeightCorrection` | 1 | 0 switches off the correction of thin dark text in linear light |

## Wide gamut and HDR

`Output` must say what the target is. Leave it unset for sRGB and for `BitmapFormat.Rgba8DisplayP3`.

```csharp
var p3 = new RenderOptions { Output = new OutputColor { Primaries = ColorPrimaries.DisplayP3 } };
var hdr = new RenderOptions
{
    Background = Colors.Black,
    Output = new OutputColor { Curve = OutputCurve.ScRgb, WhiteLevel = 203, Headroom = 4 },
};
```

| `Curve` | Target |
| :--- | :--- |
| `Srgb` | 8 bits, also Display P3 |
| `Linear` | Floats, 1 is white |
| `ScRgb` | Floats of Windows HDR |
| `Pq`, `Hlg` | 10 bits or more, with a `Background` |

Take `WhiteLevel` (cd/m²) and `Headroom` (brightest light as a multiple of white) from the system. The skills for Vulkan and Metal say which format goes with which curve.

A wide gamut file: render into a `WritableBitmap` with `Rgba8DisplayP3`, and save it as PNG. A bitmap with floats is saved as sRGB with 16 bits, and `ToBitmap` always gives sRGB.
