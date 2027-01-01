# A `CAMetalLayer`

Any window library works that gives you the layer of a view: `new CAMetalLayer(pointer)`.

```csharp
void Prepare(Size32 pixels)
{
    layer.SetDevice(renderer.Device);
    layer.SetPixelFormat(MTLPixelFormat.MTLPixelFormatBGRA8Unorm_sRGB);
    layer.SetFramebufferOnly(true);    // nobody reads the pixels: faster. Not with ContinuesTarget
    layer.SetDrawableSize(new() { width = pixels.Width, height = pixels.Height });
}
```

- The drawable size is in pixels: the size in points times `backingScaleFactor`. Set it when the size or the screen changes.
- Use the layer and the renderer on one thread. It need not be the main thread.

## Redraw

A drawable does not promise to hold an earlier frame. So no `Area`, but skip frames without changes:

```csharp
void ShowFrame()
{
    recorder.Clear();
    DrawFrame(recorder);
    history.Update(recorder, options);
    if (!history.HasChanges(size))
    {
        return;
    }
    using var pool = new AutoreleasePool();
    var drawable = layer.NextDrawable();
    if (drawable.Handle == 0)
    {
        return; // none was free: try again soon
    }
    var commands = renderer.CommandQueue.CommandBuffer();
    RenderResult result = renderer.Render(commands, drawable.Texture(), recorder, options with { History = history });
    commands.PresentDrawable(drawable.AsMTLDrawableProtocol);
    commands.Commit();
    history.EndFrame(result);
}
```

To draw less than the window for small changes in a very large one, draw with an `Area` into a texture of your own, and copy it to the drawable with a blit encoder. Measure first: it is seldom worth it.

## Commands of your own

```csharp
var pass = renderer.CommandQueue.CommandBuffer();
DrawScene(pass, sceneTexture);                 // your encoders, each ended
renderer.Render(pass, target, recorder, options);
// more encoders of yours can follow, then
pass.Commit();
```

- Commit a command buffer once. Never use it again.
- To order work with another queue, use an `MTLSharedEvent`.
- Your queue instead of the one of the renderer: `new MetalRenderer(queue)`. The renderer does not own it.

## A transparent window

Set the layer to not opaque, use `BGRA8Unorm` with `BlendSpace.EncodedSrgb` and `Background = Colors.Transparent`. The window system expects colors that are multiplied after encoding.

## End

Dispose the renderer after the last `Commit`. Then release the view and close the window.
