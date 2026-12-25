# Layers: many shapes as one

An opacity that each shape has for itself shows how a picture is made: where two of them lie on top of each other, the lower one shines through. A layer draws them as one picture first, and then this picture as a whole:

```csharp
using (recorder.Layer(0.5f))
{
    recorder.FillEllipse(new RectF64(0, 0, 100, 100), Colors.Red);
    recorder.FillRect(new RectF64(50, 50, 150, 150), Colors.Blue);
}
```

What is recorded until the end of the scope is in the layer. `LayerOptions` say how the finished picture is drawn, and their default changes nothing.

- **Layers can be in each other**, and pictures with layers can be in layers. An opacity of 0.5 in one of 0.5 gives 0.25.
- **A clip around a layer cuts the finished picture**, a clip in it only the shapes that it is around. The scopes can be mixed: the end of a scope ends the ones in it.
- **A layer has no size.** It is as large as what is in it.
- With an opacity of 0 or `NaN`, nothing of the layer is drawn.
- **Text in a layer is gray**, also if the rest of the picture has [LCD text](vulkan.md#colors-and-formats): a pixel of a layer has only one alpha for its three colors. With an opacity of 1, a layer changes nothing, this neither.

`recorder.Draw(picture)` is no layer. It gives the same pixels as the commands of the picture at this place. To fade a picture, put a layer around it.

## Shapes that share an edge

Two shapes that share an edge have a seam between them, a thin line of the background. Where each covers a half of a pixel, the first one leaves a half of the background, and the second one a half of that. In a map or a chart, this can be seen. In a layer with `IsSeamless`, shapes that share an edge leave no seam between them:

```csharp
using (recorder.Layer(new LayerOptions { IsSeamless = true }))
{
    recorder.Fill(new PathBuilder().AddPolygon(new(0, 0), new(70, 0), new(30, 100), new(0, 100)).Build(), Colors.Teal);
    recorder.Fill(new PathBuilder().AddPolygon(new(70, 0), new(100, 0), new(100, 100), new(30, 100)).Build(), Colors.Orange);
}
```

In such a layer, a pixel has 16 samples. A shape gives its color to the samples that it covers, and none is left between two shapes with the same edge. This takes much more time than another layer, so do not use it for a window that changes in each frame.

- **The edges must be the same:** the same points, and the same curves between them. The direction does not matter. A shape and what is around it in a [`ClipOut`](drawing.md#clips) of the same shape have no seam either.
- **An edge has 17 steps** in place of 256. Small text only knows how much of a pixel it covers, and keeps its smooth edges.
- **It costs much more than another layer:** its content is drawn four times, and each pixel needs memory for its samples. On an Apple M4 Pro, a map that fills a window of 3072 × 2048 pixels takes 13 ms of the GPU in place of 0.8 ms. Put only the shapes that share edges into it.
- **Another layer in it** is one picture with smooth edges, as an image is. So there are seams between the shapes of two different layers.

## What a layer costs

A renderer needs memory for the pixels of a layer, and draws them twice. So use a layer where shapes overlap, and give the opacity to the paints where they do not. These cost nothing:

- a layer with an opacity of 1 and no other option,
- a layer with one shape or one image: this gets the opacity itself, and there is nothing to have a seam with.

If only a part of a large layer can be seen, such as a page that scrolls, put a clip around it. Pixels outside of it are not drawn. [Drawing with the GPU](vulkan.md#layers) says how that renderer keeps layers.
