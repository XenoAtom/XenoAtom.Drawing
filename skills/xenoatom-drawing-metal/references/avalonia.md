# In Avalonia on macOS

Avalonia 12 draws an `IOSurface` in its compositor. So a picture appears without a copy.

`interop` comes from `await compositor.TryGetCompositionGpuInterop()`, and `drawingSurface` from `compositor.CreateDrawingSurface()`, shown in a `CompositionSurfaceVisual`.

<!-- does not compile: it needs the package of Avalonia -->
```csharp
var surface = new SurfaceTexture(renderer.Device, new Size32(1280, 720));
var sharedEvent = renderer.Device.NewSharedEvent();
await using var semaphore = interop.ImportSemaphore(new PlatformHandle(
    sharedEvent.Handle, KnownPlatformGraphicsExternalSemaphoreHandleTypes.MetalSharedEvent));
await using var image = interop.ImportImage(
    new PlatformHandle(surface.Surface.Handle, KnownPlatformGraphicsExternalImageHandleTypes.IOSurfaceRef),
    new PlatformGraphicsExternalImageProperties
    {
        Width = surface.Size.Width,
        Height = surface.Size.Height,
        Format = PlatformGraphicsExternalImageFormat.B8G8R8A8UNorm,
        TopLeftOrigin = true,
    });

// For each frame: the value goes up by two
using (new AutoreleasePool())
{
    var commands = renderer.CommandQueue.CommandBuffer();
    commands.EncodeWaitForEventValue(sharedEvent.AsMTLEventProtocol, value);
    renderer.Render(commands, surface.Texture, picture, options);
    commands.EncodeSignalEventValue(sharedEvent.AsMTLEventProtocol, value + 1);
    commands.Commit();
}
await drawingSurface.UpdateWithTimelineSemaphoresAsync(image, semaphore, value + 1, semaphore, value + 2);
value += 2;
```

- **End the pool before the `await`.**
- `value` starts at 0.
- At the end: dispose the image and the semaphore, then `ObjCRuntime.objc_release(new(sharedEvent.Handle))` and `surface.Dispose()`.
- **For a transparent picture,** create the surface with `MTLPixelFormat.MTLPixelFormatBGRA8Unorm`, and draw with `BlendSpace.EncodedSrgb` and `Background = Colors.Transparent`.
- Resize: create a new surface and import it. The size is in pixels: the bounds times `RenderScaling`.
- Use a `RedrawHistory` to skip the update when nothing changed.

Simpler, for small or seldom changed content on any system: draw with a `BitmapRenderer` into a `WritableBitmap` with `Bgra8Srgb`, and copy its rows into a `WriteableBitmap` of Avalonia, with `AlphaFormat.Opaque` for an opaque target.
