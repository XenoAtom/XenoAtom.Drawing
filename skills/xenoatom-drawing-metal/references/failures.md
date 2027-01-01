# Start and failures

## Start without a stutter

macOS compiles a shader when a picture first needs it, and keeps it for the next start. Before an animation:

```csharp
await renderer.PrepareAsync(picture, MTLPixelFormat.MTLPixelFormatBGRA8Unorm_sRGB, options, cancellationToken);
```

- Call it on the thread of the renderer. It compiles in the background, and frames can be drawn meanwhile.
- Use the options of the later frames. The short overload takes the ones of the last frame.

## A frame that failed

The GPU works after your code, so there is no exception. `FailureCount` grows by one for each command buffer that failed.

```csharp
int failures = renderer.FailureCount;

bool NeedsAllPixels() // ask before each frame, and before you decide that none is needed
{
    if (renderer.FailureCount == failures)
    {
        return false;
    }
    failures = renderer.FailureCount;
    return true; // history.Invalidate(), and draw each DrawingSurface again
}
```

A window that sleeps does not ask. So wake it in a completion handler of the command buffer: [example-window.md](example-window.md) does it.

Usual causes: your own commands in the same buffer, too much memory, or a frame that took too long.

## A lost device

After some failures the system refuses all work of the process. Then `IsDeviceLost` is `true`, and the renderer throws:

```csharp
MetalRenderer RenderOrReplace(MetalRenderer current, Action<MetalRenderer> showFrame)
{
    try
    {
        showFrame(current);
        return current;
    }
    catch (MetalDeviceLostException)
    {
        current.Dispose();
        history.Invalidate();
        return new MetalRenderer(); // with a new queue
    }
}
```

Bitmaps, fonts, paths and the pictures with them still work. Surfaces, textures and `TextureImage` objects must be made again, and the pictures that show them too. Set the device of the layer again.

`MetalException` is the base class: a texture or a pipeline could not be created.

## Find errors of your own commands

Start with the validation of Metal: `MTL_DEBUG_LAYER=1 dotnet run`.
