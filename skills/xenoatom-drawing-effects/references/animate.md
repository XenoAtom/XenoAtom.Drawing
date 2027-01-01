# Animate effects

Options of a layer are plain values: pass other ones in each frame.

```csharp
using (recorder.Layer(new LayerOptions { Opacity = amount, Blur = 20 * (1 - amount) },
    Matrix3x2F64.CreateTranslation(0, 30 * (1 - amount))))
{
    recorder.Draw(picture);
}
```

Filters are objects that never change. Do not make new ones in each frame. Keep the chain, and pass the new numbers as `FilterChange`:

```csharp
private static readonly BlurFilter s_blur = new(0);
private static readonly DropShadowFilter s_filter = new(new SizeF64(0, 2), 6, Colors.Black) { Input = s_blur };

void DrawAt(double time)
{
    using (recorder.Layer(
        new LayerOptions { Filter = s_filter },
        [
            new FilterChange(s_blur, 8 * time),
            new FilterChange(s_filter, new SizeF64(0, 2 + 6 * time), 6, Colors.Black.WithAlpha(0.5)),
        ]))
    {
        recorder.Draw(picture);
    }
}
```

| Step | What a `FilterChange` sets |
| :--- | :--- |
| `BlurFilter` | blur |
| `DropShadowFilter` | offset, blur, color |
| `ColorMatrixFilter` | matrix |
| `FloodFilter` | color |
| `OffsetFilter` | offset |
| `MorphologyFilter` | radius |
| `DisplacementFilter` | scale |
| `NoiseFilter` | frequency |
| `ArithmeticFilter` | the four factors |
| Both lights | the `LightSource` |
| Any step | its region, as a `RectF64` |

- The recorder copies the numbers. Nothing is allocated.
- The steps must be parts of the filter of this layer.
- A curve, a kernel or a seed cannot change this way.
- A kept `Picture` in the layer saves the recording, but its shapes are drawn again. If they are expensive, draw a `PictureImage` in the layer: then only the filter runs again.
- With a `RedrawHistory`, a change of a filter draws the area that the filter can reach.

Ease the time, not the filter: `amount = 1 - Math.Pow(1 - t, 3)` for a movement that slows down. Take `t` from a clock.
