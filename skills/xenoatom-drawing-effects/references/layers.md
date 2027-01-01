# Layers

```csharp
using (recorder.Layer(0.5))                                               // only an opacity
{
    recorder.Draw(picture);
}
using (recorder.Layer(new LayerOptions { Opacity = 0.9, Blur = 4 }))      // more options
{
    recorder.Draw(picture);
}
```

| `LayerOptions` | What it does to the finished group |
| :--- | :--- |
| `Opacity` | 0 to 1 |
| `Blur` | Twice the standard deviation |
| `ColorMatrix`, `TintColor` | New colors |
| `Filter` | A chain of steps |
| `BlendMode` | How it goes onto what is below |
| `BlendSpace` | How colors mix **inside** |
| `BackdropFilter`, `BackdropArea` | Glass below the content, which fades with it |
| `IsCutOnce` | The clip around it cuts the group, not each shape |
| `IsSeamless` | No lines between shapes that share an edge |
| `IsLuminanceMask` | For masks |
| `IsOpenToBackdrops` | Glass inside sees through this layer |

The order is fixed: `Blur`, `ColorMatrix`, `TintColor`. For another one use a `Filter` without these three.

Layers can nest. 0.5 inside 0.5 is 0.25. `Layer(1)` groups without a change: blend modes inside then see only the group.

## Move the layer

A matrix moves the group, and the content keeps its coordinates:

```csharp
var place = Matrix3x2F64.CreateScale(0.9, 0.9, card.Center) * Matrix3x2F64.CreateTranslation(0, 20);
using (recorder.Layer(new LayerOptions { Opacity = 0.9 }, place))
{
    recorder.Draw(picture);
}
```

The content stays sharp, because it is drawn at the final scale. For an animation change only the matrix and the opacity.

## Dirty round corners

A clip cuts each shape by itself. Where two colors meet at a round corner, the lower one shines through. Cut the group instead, as `overflow: hidden`:

```csharp
using (recorder.Clip(new RoundedRectF64(card, 16)))
using (recorder.Layer(new LayerOptions { IsCutOnce = true }))
{
    recorder.FillRect(card, Colors.Black);
    recorder.DrawImage(photo, card);
}
```

## Lines between neighbors

Polygons of a map or a chart that touch at a slanted edge show a thin line of the background. Draw them in a layer with `IsSeamless = true`. Both must have exactly the same points along the edge. Put only those shapes into it: it costs more.

## What is free

- `Layer(1)` without other options, also with a matrix, unless blend modes or glass are inside.
- An opacity around a single shape or image.

Everything else needs memory for its pixels and draws them twice. Put a `Clip` around a layer that reaches outside of the window.

Text in a layer never has the colored edges for LCD screens.
