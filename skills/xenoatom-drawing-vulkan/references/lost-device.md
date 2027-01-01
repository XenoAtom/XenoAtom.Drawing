# A lost device

A driver update, a crash of the GPU, or an external GPU that is unplugged: then calls throw `GraphicsDeviceLostException`. Everything on that device is gone, also in all other windows.

What survives: `Picture`, `Bitmap`, `GeometryPath`, fonts, layouts, gradients. What does not: textures, `TextureImage`, `DrawingSurface`, `SurfaceSnapshot`, the renderer and swapchains.

```csharp
void Run(Func<GraphicsDevice, VulkanRenderer, bool> runWindows) // false: the user closed the program
{
    var failures = 0;
    while (true)
    {
        try
        {
            using var manager = GraphicsManager.Create();
            using var device = manager.GetBestAdapter().CreateDevice();
            using var renderer = new VulkanRenderer(device);
            if (!runWindows(device, renderer)) // creates and disposes its swapchains and textures
            {
                return;
            }
        }
        catch (GraphicsDeviceLostException) when (++failures < 4)
        {
            Thread.Sleep(500 * failures); // a new driver needs a moment
        }
    }
}
```

In the new loop:

1. Create swapchains for the same windows.
2. Call `history.Invalidate()` for each window.
3. Create textures and surfaces again, and record the pictures that show them.

Stop other threads that use the device before you dispose it. If it fails again and again, draw with the `BitmapRenderer`. It takes the same pictures, except those that show a texture, a video from textures or a surface of the device: give a `TextureImage` a `Fallback`, or record without them.

## Other errors

| Exception | Meaning |
| :--- | :--- |
| `GraphicsException` | No driver, no adapter, or a call of Vulkan failed |
| `ArgumentException` from `Render` | The target cannot be used: samples, uses or format |
| `InvalidOperationException` from `Render` | The state is wrong, such as a command buffer without `Begin` |

`RenderResult.IsComplete` is `false` when parts were left out because of a limit. The frame is still valid.
