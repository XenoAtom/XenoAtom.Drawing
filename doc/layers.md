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

## What a layer costs

A renderer needs memory for the pixels of a layer, and draws them twice. So use a layer where shapes overlap, and give the opacity to the paints where they do not. These cost nothing:

- a layer with an opacity of 1,
- a layer with one shape or one image: this gets the opacity itself.

If only a part of a large layer can be seen, such as a page that scrolls, put a clip around it. Pixels outside of it are not drawn. [Drawing with the GPU](vulkan.md#layers) says how that renderer keeps layers.
