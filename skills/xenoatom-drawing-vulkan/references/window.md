# Any window library

You need the native handles, the size in pixels of the screen, and the scale.

| System | `SwapchainSource` |
| :--- | :--- |
| Windows | `CreateWin32(hwnd, hinstance)` |
| X11 | `CreateXlib(display, window)` |
| Wayland | `CreateWayland(display, surface)` |
| macOS | `CreateMetalLayer(layer)`, the `CAMetalLayer` of the view |

```csharp
var source = SwapchainSource.CreateWin32(windowHandle, System.Runtime.InteropServices.NativeLibrary.GetMainProgramHandle());
SurfaceSwapchain swapchain = device.CreateSwapchain(new SwapchainDescription(
    source, 1280, 720, PixelFormat.R32_Float, syncToVerticalBlank: true)
{
    ColorSrgb = true,
});
```

The window must live longer than the swapchain and the device.

## What to do with a status

Check **both** `Acquire` and `Present`.

| `SwapchainStatus` | After `Acquire` | After `Present` |
| :--- | :--- | :--- |
| `Success` | Draw | Shown |
| `Suboptimal` | Draw, and resize before the next frame | Shown, resize |
| `OutOfDate` | Do not draw. Resize, try again | Not shown. Resize, draw again |
| `SurfaceLost` | Dispose the swapchain, create a new one | The same |

After `SurfaceLost`, ask `swapchain.IsWindowInUse` once it is disposed. If it is `true`, the device must be disposed before the window can have a new swapchain.

## Resize

```csharp
bool PrepareSize(uint width, uint height)
{
    if (width == 0 || height == 0)
    {
        return false; // minimized: draw nothing
    }
    if (width != swapchain.Width || height != swapchain.Height || swapchain.State == SwapchainState.NeedsResize)
    {
        swapchain.Resize(width, height);
        history.Invalidate(); // the new images are empty
    }
    return swapchain.State != SwapchainState.NeedsResize;
}
```

- Call it before `Acquire`. On Windows and macOS, all calls of a swapchain belong on the thread of the window: the driver can send messages to it.
- The size of `swapchain.Framebuffer` can differ from what you asked for. Use `swapchain.Width` and `Height`.
- When only the scale of the screen changes, change `RenderOptions.Transform`. `RedrawHistory` sees it.

## Waiting

With `syncToVerticalBlank: true`, `Acquire` and `Present` wait until the display can take a frame. Do not add a timer of your own. To skip a frame, do not call `Acquire`.

## When a frame was on the screen

```csharp
using var manager = GraphicsManager.Create();
using var timed = manager.GetBestAdapter().CreateDevice(new GraphicsDeviceOptions { EnablePresentTiming = true });

// After Present, on a SurfaceSwapchain of this device
Span<PresentTiming> timings = stackalloc PresentTiming[8];
foreach (PresentTiming timing in timings[..window.ReadPresentTimings(timings)])
{
    TimeSpan age = System.Diagnostics.Stopwatch.GetElapsedTime(timing.Timestamp);
}
```

If `window.TimingStage` is `None`, the system does not know. Use your own clock.
