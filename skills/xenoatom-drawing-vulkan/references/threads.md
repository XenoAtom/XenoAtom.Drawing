# Threads, command buffers and windows

| Object | Threads |
| :--- | :--- |
| `GraphicsDevice` | Several, also `Submit`. Not its disposal |
| `VulkanRenderer`, `CommandBuffer`, `PictureRecorder` | One at a time |
| `Swapchain` | One at a time. **On Windows and macOS the one of the window** |
| `Picture`, `Bitmap`, `GeometryPath`, `TextLayout`, `Gradient` | All |

So the usual program does everything on the thread of the window. It is fast enough: recording and `Render` take a few milliseconds.

To keep the window free, record pictures for textures, thumbnails or exports on other threads, each with a renderer and a command buffer of its own. `Finish()` gives a `Picture` that all can draw.

## The scene and the picture in parallel

```csharp
using CommandBuffer scene = device.CreateCommandBuffer(); // keep both

// In each frame, after Acquire
Parallel.Invoke(
    () =>
    {
        scene.Begin();
        DrawScene(scene, sceneFramebuffer);
        scene.End();
    },
    () =>
    {
        commands.Begin();
        renderer.Render(commands, swapchain.Framebuffer, picture, options);
        commands.End();
    });
device.Submit(new SubmitDescription
{
    CommandBuffers = [scene, commands], // they run in this order
    Swapchain = swapchain,
});
swapchain.Present();
```

Submit all command buffers of a frame together, so that the picture sees the finished scene.

## Several windows

One device and one renderer for all: images, shapes and pipelines are shared. Each window has its own swapchain, `RedrawHistory` and recorder.

```csharp
void ShowAll(List<(Swapchain Swapchain, Picture Picture, RenderOptions Options)> windows)
{
    foreach (var item in windows)
    {
        if (item.Swapchain.Acquire() is SwapchainStatus.Success or SwapchainStatus.Suboptimal)
        {
            commands.Begin();
            renderer.Render(commands, item.Swapchain.Framebuffer, item.Picture, item.Options);
            commands.End();
            device.Submit(commands, item.Swapchain);
            item.Swapchain.Present();
        }
    }
}
```

- `Present` with `syncToVerticalBlank` can wait for each window. Skip the ones without changes.
- A command buffer can be used again after its `Submit`. There is no need to wait for the GPU.
- Renders of several pictures can go into one command buffer, one after the other.

## End

```csharp
void Close()
{
    device.WaitForIdle();
    swapchain.Dispose();
    commands.Dispose();
    renderer.Dispose();
    device.Dispose();
}
```
