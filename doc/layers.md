# Layers: many shapes as one

An opacity that each shape has for itself shows how a picture is made: where two of them lie on top of each other, the lower one shines through. A layer draws them as one picture first, and then this picture as a whole:

```csharp
using (recorder.Layer(0.5f))
{
    recorder.FillEllipse(new RectF64(0, 0, 100, 100), Colors.Red);
    recorder.FillRect(new RectF64(50, 50, 150, 150), Colors.Blue);
}
```

![Left: both shapes with an opacity of a half, and the circle shines through the square. Right: a layer with this opacity around both](img/layers.png)

What is recorded until the end of the scope is in the layer. `LayerOptions` say how the finished picture is drawn, and their default changes nothing.

- **Layers can be in each other**, and pictures with layers can be in layers. An opacity of 0.5 in one of 0.5 gives 0.25.
- **A clip around a layer cuts the finished picture**, a clip in it only the shapes that it is around. The scopes can be mixed: the end of a scope ends the ones in it.
- **A layer has no size.** It is as large as what is in it.
- With an opacity of 0 or `NaN`, the layer is empty, and nothing of it is drawn. A [blend mode](#blend-modes) that changes the pixels where a layer is empty still does.
- **Text in a layer is gray**, also if the rest of the picture has [LCD text](vulkan.md#colors-and-formats): a pixel of a layer has only one alpha for its three colors.
- **With an opacity of 1 and no other option, there is no layer,** unless a [blend mode](#blend-modes) or a [backdrop](effects.md#frosted-glass) in it needs it as its group. Without a layer, text keeps its colors for LCDs, and a clip around it cuts each shape for itself.

`recorder.Draw(picture)` is no layer. It gives the same pixels as the commands of the picture at this place. To fade a picture, put a layer around it.

## Blend modes

`BlendMode` says how the finished layer is mixed with what the picture has drawn below it. A shadow in the color of its surroundings multiplies them:

```csharp
recorder.FillRect(new RectF64(0, 0, 200, 100), Colors.Gold);
using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.Multiply }))
{
    recorder.FillEllipse(new RectF64(20, 20, 120, 80), Colors.LightSkyBlue);
}
```

The modes are the ones of SVG and CSS. The source is the layer, and the destination is what is below it. Here, the source is a circle, and the destination a square:

![A blue circle over an orange square, with each of the modes](img/blend-modes.png)

| Mode | What remains | Changes pixels where the layer is empty |
| :--- | :--- | :--- |
| `SourceOver` | the source over the destination, as without a mode | no |
| `DestinationOver` | the destination over the source | no |
| `SourceAtop` | the source, only where the destination is, over the destination | no |
| `DestinationOut` | the destination, where the source is not | no |
| `Xor` | each one where the other is not | no |
| `Destination` | the destination: the layer is not drawn | no |
| `Clear` | nothing | **yes** |
| `Source` | the source | **yes** |
| `SourceIn`, `SourceOut` | the source, where the destination is or is not | **yes** |
| `DestinationIn` | the destination, where the source is: a [mask](#masks) | **yes** |
| `DestinationAtop` | the destination, only where the source is, over the source | **yes** |
| `Plus` | the sum of both: light on light | no |
| `Multiply`, `Screen`, `Overlay`, `Darken`, `Lighten`, `ColorDodge`, `ColorBurn`, `HardLight`, `SoftLight`, `Difference`, `Exclusion` | both, and a mix of each of red, green and blue where both are | no |
| `Hue`, `Saturation`, `Color`, `Luminosity` | both, and a mix of the whole colors where both are | no |

- **A clip around the layer says how far a mode reaches.** `Clear` without a clip removes everything that the picture has drawn. Where the edge of the clip or of a shape covers a half of a pixel, a half of the change is made.
- **A layer is a group.** A mode in it sees only what this layer has drawn before, and never what is below the layer. So `recorder.Layer(1)` around some shapes with modes keeps them to themselves. `recorder.Draw(picture)` is no group.
- **What was in the target before the picture is not below it,** and neither is the `Background` of the `RenderOptions`. The picture is finished first, and then drawn over them. A program that wants to blend with a 3D scene draws the scene as a [`TextureImage`](images.md) at the start of the picture.
- **The numbers are the ones that the frame mixes:** linear light, or the numbers of sRGB with `BlendSpace.EncodedSrgb`. A browser mixes the numbers of sRGB, so take this one for the look of the web. In linear light, `Overlay` and the others that compare with a half see less light than expected: a middle gray of sRGB is 0.21 there.
- **`Plus` is limited after the sum**, to what the target can have. Two halves of a pixel that add up to more than white are white.
- **Colors outside of sRGB** have numbers below 0 or above 1, which a target with floats can keep: `Overlay`, `ColorDodge`, `ColorBurn`, `HardLight`, `SoftLight`, `Hue`, `Saturation`, `Color` and `Luminosity` limit both colors to 0 to 1 before they mix them, and all other modes keep such numbers.

### Masks

A mask is a layer with `DestinationIn`, the last one in the layer that it cuts. Only its alpha counts. This list fades out at its lower end:

```csharp
using (recorder.Clip(new RectF64(0, 0, 200, 300)))
using (recorder.Layer(1))
{
    recorder.Draw(list);
    using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.DestinationIn }))
    {
        recorder.FillRect(new RectF64(0, 0, 200, 300), new LinearGradient(new(0, 250), new(0, 300), Colors.Black, Colors.Transparent));
    }
}
```

The layer around both keeps the mask away from what was drawn before the list. A mask that is one rectangle or one image over all that the clip shows, as here, needs no memory of its own. A mask can also have any other content, such as a text or several shapes. For an edge without a gradient, a [clip by a path](drawing.md#clips) is faster.

A mask of SVG shows what is below its bright parts. For this, give the mask the matrix that makes its alpha from its brightness:

```csharp
using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.DestinationIn, ColorMatrix = ColorMatrix.LuminanceToAlpha }))
{
    recorder.Draw(mask);
}
```

## Shapes that share an edge

Two shapes that share an edge have a seam between them, a thin line of the background. Where each covers a half of a pixel, the first one leaves a half of the background, and the second one a half of that. In a map or a chart, this can be seen. In a layer with `IsSeamless`, shapes that share an edge leave no seam between them:

```csharp
using (recorder.Layer(new LayerOptions { IsSeamless = true }))
{
    recorder.Fill(new PathBuilder().AddPolygon(new(0, 0), new(70, 0), new(30, 100), new(0, 100)).Build(), Colors.Teal);
    recorder.Fill(new PathBuilder().AddPolygon(new(70, 0), new(100, 0), new(100, 100), new(30, 100)).Build(), Colors.Orange);
}
```

![Two shapes on black, six times larger. Left: a dark line between them. Right: the same in a seamless layer, without the line](img/seams.png)

In such a layer, a pixel has 16 samples. A shape gives its color to the samples that it covers, and none is left between two shapes with the same edge. This takes more time than another layer, so put only the shapes into it that share edges.

- **The edges must be the same:** the same points, and the same curves between them. The direction does not matter. A shape and what is around it in a [`ClipOut`](drawing.md#clips) of the same shape have no seam either.
- **An edge has 17 steps** in place of 256. Small text only knows how much of a pixel it covers, and keeps its smooth edges.
- **It costs more than another layer:** a pixel looks at all shapes that are near it, from the front to the back, until nothing behind them can be seen. On an Apple M4 Pro, a map that fills a window of 3072 × 2048 pixels takes 3.3 ms of the GPU in place of 0.6 ms. Many transparent shapes on top of each other cost the most. If something in the frame changes, the processor also sorts the shapes again, which takes about 1 ms for this map.
- **Another layer in it** is one picture with smooth edges, as an image is. So there are seams between the shapes of two different layers.

## What a layer costs

A renderer needs memory for the pixels of a layer, and draws them twice. So use a layer where shapes overlap, and give the opacity to the paints where they do not. These cost nothing:

- one with an opacity of 1 and no other option, unless something in it needs it as its group,
- one with a single shape or image, and no clip in it: the shape gets the opacity itself, and there is nothing to have a seam with. The GPU also draws it directly with a blend mode, unless this changes the pixels around the shape. A [blur or other colors](effects.md) need the layer.

If only a part of a large layer can be seen, such as a page that scrolls, put a clip around it. Pixels outside of it are not drawn. [Drawing with the GPU](vulkan.md#layers) says how that renderer keeps layers.
