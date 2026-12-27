# Layers: many shapes as one

If each shape has an opacity of its own, the lower ones shine through where two of them lie on top of each other. A layer draws them as one picture first, and then this picture as a whole:

```csharp
using (recorder.Layer(0.5))
{
    recorder.FillEllipse(new RectF64(0, 0, 100, 100), Colors.Red);
    recorder.FillRect(new RectF64(50, 50, 150, 150), Colors.Blue);
}
```

![Left: both shapes with an opacity of a half, and the circle shines through the square. Right: a layer with this opacity around both](img/layers.png)

What is recorded until the end of the scope is in the layer. `LayerOptions` say how the finished picture is drawn:

| `LayerOptions` | What it does to the finished picture | More about it |
| :--- | :--- | :--- |
| `Opacity` | Multiplies its alpha | |
| `BlendMode` | Mixes it with what is below it | [Blend modes](#blend-modes) |
| `Blur`, `ColorMatrix`, `IsLuminanceMask`, `TintColor` | Change its pixels, in this order | [Effects](effects.md), [Masks](#masks) |
| `Filter` | Changes its pixels with steps in any order, instead of `Blur`, `ColorMatrix` and `TintColor` | [Several steps](effects.md#several-steps) |
| `BackdropFilter`, `BackdropArea` | Put a changed copy of what is below the layer into it, as its first thing | [Glass in a layer](effects.md#glass-in-a-layer) |
| `IsOpenToBackdrops` | Lets a backdrop in the layer also see what is below the layer | [Glass in an open layer](effects.md#glass-in-an-open-layer) |
| `IsCutOnce` | Lets a clip around the layer cut it as one | [below](#one-cut-for-a-group) |
| `IsSeamless` | Leaves no seams between its shapes | [Shapes that share an edge](#shapes-that-share-an-edge) |

- **Layers can be in each other.** An opacity of 0.5 in one of 0.5 gives 0.25.
- **A clip around a layer cuts the finished picture**, and a clip in it only the shapes that it is around.
- **A layer has no size.** It is as large as what is in it.
- **To fade a picture, put a layer around it.** `recorder.Draw(picture)` is no layer: it gives the same pixels as the commands of the picture at this place.
- **A layer has no [LCD text](rendering.md#text-for-lcd-screens)**, also if the rest of the picture has it. The edges of its text are smooth in the usual way.
- **With an opacity of 1 and no other option, there is no layer,** also if it has [a matrix](#a-layer-with-a-matrix) or a `BackdropFilter`. Text then keeps its colors for LCDs, and a clip around it cuts each shape for itself. Only if something in it has a blend mode or is a [backdrop](effects.md#frosted-glass), such a layer is their group.

## One cut for a group

A clip cuts each shape for itself. At a round corner, a pixel can be half in the clip. One shape then leaves a half of the ground there. Two on top of each other only leave a quarter, and the lower one shines through. With `IsCutOnce`, the clip cuts the finished group, as a browser does with `overflow: hidden`:

```csharp
using (recorder.Clip(new RoundedRectF64(new RectF64(0, 0, 200, 120), 16)))
using (recorder.Layer(new LayerOptions { IsCutOnce = true }))
{
    recorder.FillRect(new RectF64(0, 0, 200, 120), Colors.Black);
    recorder.FillRect(new RectF64(0, 0, 200, 40), Colors.White);
}
```

This costs [as much as any layer](#what-a-layer-costs), and text in it is gray. So use it where shapes with different colors lie on top of each other at the edge of a clip. A web engine sets it for the group of an element with round corners and `overflow: hidden`, and only if more than one thing in it reaches the edge.

## A layer with a matrix

A matrix moves, turns or scales the finished layer. What is in it keeps its numbers:

```csharp
var place = Matrix3x2F64.CreateRotation(0.1) * Matrix3x2F64.CreateTranslation(300, 120);
using (recorder.Layer(new LayerOptions { Opacity = 0.9 }, place))
{
    recorder.FillRoundedRect(new RoundedRectF64(new RectF64(0, 0, 200, 120), 12), Colors.White);
    recorder.FillRect(new RectF64(0, 40, 200, 42), Colors.Teal);
}
```

- **It gives the same pixels as a picture with this layer** that is drawn with the matrix, but needs no picture. So it is the simple way for content that is new in each frame.
- **The clips and the [blur](effects.md#blur) in the layer are in its units.** A clip around it is not.
- **Edges and text stay sharp at each scale,** because the shapes are drawn with the pixels of the target. The finished layer is not enlarged like an image.
- **For content that moves, change only the matrix.** Then a [`RedrawHistory`](redraw.md#what-counts-as-a-change) has one change to find, and not one for each shape.
- **A matrix alone costs nothing.** Without another option, the shapes are drawn at their new places, and text keeps its colors for LCDs.

## Blend modes

`BlendMode` says how the finished layer is mixed with what the picture has drawn below it:

```csharp
recorder.FillRect(new RectF64(0, 0, 200, 100), Colors.Gold);
using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.Multiply }))
{
    recorder.FillEllipse(new RectF64(20, 20, 120, 80), Colors.LightSkyBlue);
}
```

The modes are the ones of SVG and CSS. The source is the layer, here a circle, and the destination is what is below it, here a square:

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

- **A clip around the layer says how far a mode reaches.** `Clear` without a clip removes everything that the picture has drawn.
- **By default a mode only sees what its own picture or layer has drawn before.** So `recorder.Layer(1)` around some shapes with modes keeps them to themselves. `recorder.Draw(picture)` does not.
- **With [`ContinuesTarget`](rendering.md#drawing-over-old-pixels),** the modes of the picture see the old target pixels too. A `Background` is never below a mode. To blend with a separate 3D scene, draw the scene as a [`TextureImage`](vulkan.md#textures-of-the-application) at the start of the picture.
- **The numbers are the ones that the frame mixes:** linear light by default. For the look of a browser, take `BlendSpace.EncodedSrgb` in the `RenderOptions`. In linear light, a middle gray is 0.21, so `Overlay` and the others that compare with a half give another result than in a browser.
- **Colors outside of sRGB** are limited to 0 to 1 by `Overlay`, `ColorDodge`, `ColorBurn`, `HardLight`, `SoftLight`, `Hue`, `Saturation`, `Color` and `Luminosity`. The other modes keep them, if the target can.

### Masks

A mask is a layer with `DestinationIn`, the last one in the layer that it cuts. Only its alpha counts. This list fades out at its lower end:

```csharp
using (recorder.Clip(new RectF64(0, 0, 200, 300)))
using (recorder.Layer(1)) // keeps the mask away from what was drawn before the list
{
    recorder.Draw(list);
    using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.DestinationIn }))
    {
        recorder.FillRect(new RectF64(0, 0, 200, 300), new LinearGradient(new(0, 250), new(0, 300), Colors.Black, Colors.Transparent));
    }
}
```

![A list that fades out at both ends, a photo with a soft edge, a forest that becomes an evening, the word DUNES, and strokes of a brush](img/gallery/masks.png)

For an edge without a gradient, a [clip by a path](drawing.md#clips) is faster.

A mask of SVG shows what is below its bright parts. With `IsLuminanceMask`, the alpha of the mask is multiplied by its brightness:

```csharp
using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.DestinationIn, IsLuminanceMask = true }))
{
    recorder.Draw(mask);
}
```

## Shapes that share an edge

Two shapes that share an edge have a thin line of the background between them: where each covers a half of a pixel, a quarter of the background is left. This can be seen in a map or a chart. In a layer with `IsSeamless`, there is no such line:

```csharp
using (recorder.Layer(new LayerOptions { IsSeamless = true }))
{
    recorder.Fill(new PathBuilder().AddPolygon(new(0, 0), new(70, 0), new(30, 100), new(0, 100)).Build(), Colors.Teal);
    recorder.Fill(new PathBuilder().AddPolygon(new(70, 0), new(100, 0), new(100, 100), new(30, 100)).Build(), Colors.Orange);
}
```

![Two shapes on black, six times larger. Left: a dark line between them. Right: the same in a seamless layer, without the line](img/seams.png)

- **The edges must be the same:** the same points, and the same curves between them, in any direction.
- **It costs more than another layer**, so put only the shapes into it that share edges. On an Apple M4 Pro, a map that fills a window of 3072 × 2048 pixels takes 3.3 ms of the GPU in place of 0.6 ms.
- **An edge has 17 steps** in place of 256.
- **Another layer in it** is one picture with smooth edges, as an image is. So there are seams between the shapes of two different layers.
- **A blend mode or a backdrop in it** can leave a seam between a shape before it and one after it, wherever they are. Draw it after the seamless layer.

## What a layer costs

A renderer needs memory for the pixels of a layer, and draws them twice. So use a layer where shapes overlap, and give the opacity to the paints where they do not. These cost nothing:

- one with an opacity of 1 and no other option except a matrix, but not with `IsCutOnce`. With a `BackdropFilter`, only the steps of this one cost something,
- one with a single shape or image, also with clips around it in the layer: the shape gets the opacity itself. So a photo with round corners can fade in without a layer. With a blend mode, a blur or other colors it can need the layer.

**Put a clip around a large layer of which only a part can be seen**, such as a page that scrolls. Pixels outside of the clip are not drawn. [Fast frames](performance.md#what-layers-cost) says more about the costs with the GPU.
