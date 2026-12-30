---
title: Layers and blending
---
# Layers and blending

A layer draws several shapes as one group, then places the result into the picture.

```csharp
using (recorder.Layer(0.5))
{
    recorder.FillEllipse(new RectF64(0, 0, 100, 100), Colors.Red);
    recorder.FillRect(new RectF64(50, 50, 150, 150), Colors.Blue);
}
```

![Left: two shapes with half of their opacity, and the circle shines through the square. Right: a layer with this opacity around both](../img/layers.png)

Without the layer, the circle would shine through the square. With it, both fade as one.

![Butterflies, a row of vans that fade in, two gems, and a window that waits](../img/gallery/layers.png)

## What a layer can do

`LayerOptions` say how the finished picture is drawn:

| Option | What it does |
| :--- | :--- |
| `Opacity` | Makes the picture more transparent |
| `BlendMode` | [Mixes it](#blend-modes) with what is below |
| `BlendSpace` | Mixes the colors in it [as a browser does](#the-colors-of-a-browser), or as light |
| `Blur`, `ColorMatrix`, `TintColor`, `Filter` | [Change its pixels](effects.md) |
| `BackdropFilter` | Puts [frosted glass](effects.md#glass-that-fades) below its content |
| `IsCutOnce` | Lets a clip [cut the group as one](#round-corners-around-a-group) |
| `IsSeamless` | Leaves [no seams](#shapes-that-share-an-edge) between its shapes |

- A layer has no size. It is as large as its content.
- `Blur` comes first, then `ColorMatrix`, then `TintColor`. For another order, use a `Filter` without these three.
- A `BackdropFilter` needs a `BackdropArea`.
- Layers can nest. An opacity of 0.5 inside 0.5 gives 0.25.
- `recorder.Draw(picture)` is not a layer. To fade a picture, put a layer around it.
- Text in a layer has gray edges, never the colored ones for [LCD screens](rendering.md).

## Move a whole layer

A layer can take a matrix while its content keeps its own coordinates:

```csharp
var place = Matrix3x2F64.CreateRotation(0.1) * Matrix3x2F64.CreateTranslation(300, 120);
using (recorder.Layer(new LayerOptions { Opacity = 0.9 }, place))
{
    recorder.FillRoundedRect(new RoundedRectF64(new RectF64(0, 0, 200, 120), 12), Colors.White);
    recorder.FillRect(new RectF64(0, 40, 200, 42), Colors.Teal);
}
```

Edges and text stay sharp at each scale. For an animation, change only the matrix: then [a frame that draws only what changed](redraw.md) has less to compare.

## Blend modes

```csharp
recorder.FillRect(new RectF64(0, 0, 200, 100), Colors.Gold);
using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.Multiply }))
{
    recorder.FillEllipse(new RectF64(20, 20, 120, 80), Colors.LightSkyBlue);
}
```

The modes are the ones of CSS and SVG. In this picture, the source is the circle and the destination is the heart or the photo:

![A heart, a circle and a photo with each of the 28 modes](../img/gallery/blend-modes.png)

| Mode | What remains |
| :--- | :--- |
| `SourceOver` | The source over the destination. The default |
| `DestinationOver` | The destination over the source |
| `SourceAtop` | The source, only where the destination is |
| `DestinationOut` | The destination, where the source is not |
| `Xor` | Each one where the other is not |
| `Destination` | The destination alone |
| `Clear`, `Source`, `SourceIn`, `SourceOut`, `DestinationIn`, `DestinationAtop` | As their names say. **They also clear pixels beside the source** |
| `Plus` | The sum: light on light |
| `Multiply`, `Screen`, `Overlay`, `Darken`, `Lighten`, `ColorDodge`, `ColorBurn`, `HardLight`, `SoftLight`, `Difference`, `Exclusion` | A mix of each of red, green and blue |
| `Hue`, `Saturation`, `Color`, `Luminosity` | A mix of the whole colors |

- **Put a clip around a mode that clears.** Without one, `Clear` removes everything.
- **A mode sees what was drawn before in the same layer.** `Draw(picture)` is no layer, so the modes in a picture see that too. `recorder.Layer(1)` around a group keeps its modes to itself.

## The colors of a browser

A frame mixes transparent colors as light, unless its [options](rendering.md#blending) say something else. A browser mixes the numbers of sRGB. With `BlendSpace`, one layer can do that in a frame that mixes light:

```csharp
using (recorder.Layer(new LayerOptions { BlendSpace = BlendSpace.EncodedSrgb }))
{
    recorder.FillRect(new RectF64(0, 0, 100, 100), Colors.Black);
    recorder.FillRect(new RectF64(20, 20, 80, 80), Colors.White.WithAlpha(0.5f)); // #808080, and not #bcbcbc
}
```

- **It counts for everything in the layer,** also for its blur, its filter and the layers in it. A layer in it can choose another one.
- **The finished layer is mixed as what is around it.** If the layer has a background of its own, all of it looks as in a browser. Where it is transparent, soft edges and shadows do not.
- **It is free** if the layer already mixes as what is around it.
- **Without a GPU, it costs more** than a plain layer. Put one around the part that needs it, not one around each small shape.

## Masks

A mask is a `DestinationIn` layer drawn last in a group. What it covers stays, and the rest disappears. This list fades out at the bottom:

```csharp
using (recorder.Clip(new RectF64(0, 0, 200, 300)))
using (recorder.Layer(1)) // the mask changes only this group
{
    recorder.Draw(list);
    using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.DestinationIn }))
    {
        recorder.FillRect(
            new RectF64(0, 0, 200, 300),
            new LinearGradient(new(0, 250), new(0, 300), Colors.Black, Colors.Transparent));
    }
}
```

![A list that fades out at both ends, a photo with a soft edge, a forest that becomes an evening, the word DUNES, and strokes of a brush](../img/gallery/masks.png)

Only the alpha of the mask counts. In SVG, bright parts of a mask show and dark ones hide. For that, set `IsLuminanceMask` too.

If the edge needs no fade, a [clip](drawing.md#clips) is faster.

## Round corners around a group

A clip cuts each shape separately. At a rounded corner, a shape underneath can bleed through the edge pixels. `IsCutOnce` clips the finished group instead, like `overflow: hidden` in CSS:

```csharp
using (recorder.Clip(new RoundedRectF64(new RectF64(0, 0, 200, 120), 16)))
using (recorder.Layer(new LayerOptions { IsCutOnce = true }))
{
    recorder.FillRect(new RectF64(0, 0, 200, 120), Colors.Black);
    recorder.FillRect(new RectF64(0, 0, 200, 40), Colors.White);
}
```

Use it only where shapes with different colors meet at the same corner.

## Shapes that share an edge

Two shapes side by side can show a thin line of the background between them. In a map or a chart, use `IsSeamless`:

```csharp
using (recorder.Layer(new LayerOptions { IsSeamless = true }))
{
    recorder.Fill(
        new PathBuilder()
            .AddPolygon(new(0, 0), new(70, 0), new(30, 100), new(0, 100))
            .Build(),
        Colors.Teal);
    recorder.Fill(
        new PathBuilder()
            .AddPolygon(new(70, 0), new(100, 0), new(100, 100), new(30, 100))
            .Build(),
        Colors.Orange);
}
```

![Two shapes on black, six times larger. Left: a dark line between them. Right: the same in a seamless layer, without the line](../img/seams.png)

Both shapes must share the exact same vertices along their common edge. Because this layer costs more, include only the shapes that need it.

## What a layer costs

A layer needs memory for its pixels, and they are drawn twice. These are free:

- a layer with opacity 1 and no other option, even with a matrix
- a layer that only gives an opacity to one shape or image: the shape gets the opacity itself

A blend mode or glass inside a layer can still need it as a group.

Put a clip around a large layer that is only partly visible, such as a page that scrolls. [Speed and memory](performance.md) has more.
