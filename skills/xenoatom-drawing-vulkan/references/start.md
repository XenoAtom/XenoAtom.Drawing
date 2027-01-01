# A start without a stutter

The driver compiles a pipeline when a picture first needs it. That can take long enough to miss frames.

## Save the pipelines

```csharp
string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MyProgram");
string file = Path.Combine(folder, "pipelines.bin");

using var manager = GraphicsManager.Create();
using var device = manager.GetBestAdapter().CreateDevice(new GraphicsDeviceOptions
{
    PipelineCacheData = File.Exists(file) ? File.ReadAllBytes(file) : default,
});

// ... until the window closes, then:
Directory.CreateDirectory(folder);
File.WriteAllBytes(file + ".new", device.GetPipelineCacheData());
File.Move(file + ".new", file, overwrite: true);
```

The device ignores data of another GPU or driver, and damaged data. Keep the file where only the user can write.

## Prepare in the background

```csharp
Task prepared = renderer.PrepareAsync(picture, swapchain.OutputDescription, options, cancellationToken);
```

- Take the format from the swapchain, not from its `Framebuffer`, which is only there between `Acquire` and `Present`.
- Call it on the thread of the renderer, before an animation or a page that is new. The compilation runs in the background.
- Frames can be drawn meanwhile. They compile what they need themselves.
- Use the same options as later: format, blend space and output choose the pipelines.
- The short overload `PrepareAsync(picture)` takes the format and the options of the last frame.

## Order of a fast start

1. Create the window, and show it.
2. Load fonts and decode images on other threads. Put them into an `ImageSlot` when they are ready.
3. Create the device with the saved pipelines.
4. Draw the first frame with what is there.

`manager.GetBestAdapter()` takes the fastest GPU. On a laptop with two, `manager.Adapters` lists them, if you prefer the one that saves energy.
