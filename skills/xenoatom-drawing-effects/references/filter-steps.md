# All filter steps

| Step | CSS or SVG | Arguments and properties |
| :--- | :--- | :--- |
| `BlurFilter` | `blur()`, `feGaussianBlur` | `(2 × deviation)`, or a `SizeF64`. `Edges`, `Quality` |
| `DropShadowFilter` | `drop-shadow()`, `feDropShadow` | `(offset, 2 × deviation, color)`. `Quality` |
| `ColorMatrixFilter` | `grayscale()` and others, `feColorMatrix` | `(matrix)` |
| `ColorCurveFilter` | `feComponentTransfer` | `Red`, `Green`, `Blue`, `Alpha`, each a `ColorCurve` |
| `BlendFilter` | `feBlend`, `feComposite` with an operator | `(mode, below)`. `in` is `Input`, `in2` is `below` |
| `ArithmeticFilter` | `feComposite operator="arithmetic"` | `(k1, k2, k3, k4, below)` |
| `MergeFilter` | `feMerge` | `(lowest, …, top)` |
| `OffsetFilter` | `feOffset` | `(offset)` |
| `CropFilter` | The subregion `x y width height` | `(region)` |
| `TileFilter` | `feTile` | Repeats the `Region` of its input |
| `MorphologyFilter` | `feMorphology` | `(radius)`. `IsDilation = true` for thicker |
| `ConvolutionFilter` | `feConvolveMatrix` | `(columns, rows, factors…)` in the order of SVG. `Divisor`, `Bias`, `Edges`, `PreservesAlpha`, `Target` |
| `DisplacementFilter` | `feDisplacementMap` | `(map, scale)`. `ChannelX`, `ChannelY` |
| `FloodFilter` | `feFlood` | `(color)` |
| `NoiseFilter` | `feTurbulence` | `(frequency)`. `IsFractal` for `fractalNoise`, `OctaveCount`, `Seed`, `IsStitched` |
| `PictureFilter` | `feImage` | `(picture)` |
| `DiffuseLightFilter` | `feDiffuseLighting` | `(light)`. `SurfaceScale`, `Strength`, `Color` |
| `SpecularLightFilter` | `feSpecularLighting` | `(light)`. `SurfaceScale`, `Strength`, `Exponent`, `Color` |
| `LayerFilter.Source` | `SourceGraphic` | |
| `new ColorMatrixFilter(ColorMatrix.AlphaOnly)` | `SourceAlpha` | |

Every step has `BlendSpace` and `Region`, and most have `Input`.

`ColorCurve`: `CreateTable` is `type="table"`, `CreateSteps` is `discrete`, `CreateLine(slope, start)` is `linear`, `CreatePower(factor, exponent, start)` is `gamma`.

`LightSource`: `CreateDistant(azimuthDegrees, elevationDegrees)`, `CreatePoint(position, height)`, `CreateSpot(position, height, target, targetHeight, exponent)`. The height of the surface is the **alpha** of the input. Angles of light are in degrees.

```csharp
// Sharpen
var sharp = new ConvolutionFilter(3, 3,
    0, -1, 0,
    -1, 5, -1,
    0, -1, 0)
{
    PreservesAlpha = true,
};

// Find edges
var edges = new ConvolutionFilter(3, 3,
    -1, -1, -1,
    -1, 8, -1,
    -1, -1, -1)
{
    PreservesAlpha = true,
};
```

A kernel works on pixels of the target, so its effect depends on the scale of the screen. To fix it, apply the filter in a `PictureImage` with a size you choose. `kernelUnitLength` of SVG has no property here for the same reason.
