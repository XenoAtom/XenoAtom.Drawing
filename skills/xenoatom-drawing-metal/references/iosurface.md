# Share pixels: `IOSurface`

Memory that several libraries, processes and the window system use without a copy. `SurfaceTexture` makes one that you can draw into.

```csharp
using var surface = new SurfaceTexture(renderer.Device, new Size32(1280, 720)); // BGRA8Unorm_sRGB

using (new AutoreleasePool())
{
    var commands = renderer.CommandQueue.CommandBuffer();
    renderer.Render(commands, surface.Texture, recorder, new RenderOptions { Background = Colors.White });
    commands.Commit();
    commands.WaitUntilCompleted(); // the others must not read earlier
}
nint ioSurface = surface.Surface.Handle; // the IOSurfaceRef for the other library
```

| To | |
| :--- | :--- |
| Use a surface that you got | `new SurfaceTexture(device, ioSurface)`, with an `IOSurfaceRef` or a `CVBufferRef` (`CVPixelBufferRef`) |
| Choose the format | The overload with an `MTLPixelFormat` |
| Draw it in a picture | `new TextureImage(surface.Texture, alpha)` |
| Show it in a `CALayer` | Set the surface as the `contents` of the layer |

- **Wait, or signal.** Metal orders only the commands of one queue. Without `WaitUntilCompleted`, signal an `MTLSharedEvent` after `Render`:

```csharp
MTLSharedEventProtocol ready = renderer.Device.NewSharedEvent(); // once
ulong frameNumber = 0;

void RenderAndSignal(SurfaceTexture shared)
{
    using var pool = new AutoreleasePool();
    var commands = renderer.CommandQueue.CommandBuffer();
    renderer.Render(commands, shared.Texture, picture, options);
    commands.EncodeSignalEventValue(ready.AsMTLEventProtocol, ++frameNumber); // the reader waits for this value
    commands.Commit();
}
```

- **Two or three surfaces in turns**, when the last one can still be on the screen.
- **Transparent content** for the window system and most libraries: `MTLPixelFormatBGRA8Unorm` with `BlendSpace.EncodedSrgb`.
- `SurfaceTexture` keeps the surface until `Dispose`.
- To another process, send the `IOSurface` with its mach port or XPC. Its number alone does not open it, unless the surface is global.
