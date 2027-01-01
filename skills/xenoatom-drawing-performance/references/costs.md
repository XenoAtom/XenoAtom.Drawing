# What costs what

From cheap to expensive, for the same number of pixels:

| Feature | Cost | Notes |
| :--- | :--- | :--- |
| Rectangle, rounded rectangle, ellipse, line | Very small | Thousands per frame, also when they all change |
| `DrawShadow` | Very small | Hardly depends on the blur |
| Text of a kept layout | Very small | Small upright letters share images |
| Images at any size | Small | The first frame uploads |
| Gradients, patterns | Small | |
| Rectangular clip | Almost none | |
| A kept path that moves by whole pixels | Small | The GPU keeps its work |
| A new path, or one that turns or grows | By its edges | Use a `PictureImage` if it is huge |
| Clip by a path or a round rectangle | Small to medium | |
| A layer with an opacity around one shape | None | The shape gets the opacity |
| `Layer(1)`, also with a matrix | None | With blend modes or glass inside, it is a real layer |
| A layer around several shapes | Its pixels, twice | Put a clip around it |
| A blend mode | A layer, often with a copy of what is below | |
| `IsSeamless`, `IsCutOnce`, a mask | A layer, and more per edge | Only where needed |
| Blur, drop shadow of a layer | Several steps over its area | `BlurQuality.Fast`, small areas |
| Backdrop | A copy and a blur, for each stacked pane | |
| Plane with perspective | An image | |
| Noise, light, large convolutions | Much per pixel | Keep the result in a `PictureImage` |

On your side: shaping a new text costs more than drawing it. Decoding a photo takes milliseconds: use another thread. `GeometryPath.Parse` and `SvgPicture.Load` belong to the start.

## Choose what to keep

| Content | Keep as |
| :--- | :--- |
| Static vector content | `Picture` |
| Static, expensive, or turning as a whole | `PictureImage` |
| Pixels that you add to, as in a paint program | `DrawingSurface` |
| Pixels that you compute | `WritableBitmap` |
| Everything else | Record again in each frame |

Do not put each control of a user interface into its own `PictureImage`: many textures cost more than the shapes, and text gets soft.

## Opaque is faster

Fill large areas with opaque colors. With a depth buffer in the swapchain, the GPU skips what an opaque shape hides. Set `RenderOptions.Background` and do not draw a rectangle for it, unless a blend mode or glass has to see it.
