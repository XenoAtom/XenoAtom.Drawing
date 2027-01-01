---
name: xenoatom-drawing-vulkan
description: Draws XenoAtom.Drawing pictures with the GPU on Windows, Linux and macOS with XenoAtom.Drawing.Vulkan (VulkanRenderer, GraphicsDevice, Swapchain). Use for a window with SDL3 or native handles, frame loops, resize, offscreen textures, sharing textures with a 3D scene, video planes, HDR windows, pipeline caches and lost devices. For Mac-only programs with Metal use xenoatom-drawing-metal.
---
# XenoAtom.Drawing with Vulkan

```csharp
using XenoAtom.Drawing;
using XenoAtom.Drawing.Vulkan;
using XenoAtom.Graphics;

using var manager = GraphicsManager.Create();
using var device = manager.GetBestAdapter().CreateDevice();
using var renderer = new VulkanRenderer(device); // keep all three for the whole program

var recorder = new PictureRecorder();
recorder.FillEllipse(new RectF64(20, 20, 220, 120), Colors.Coral);
renderer.RenderToBitmap(recorder, new(240, 140), new RenderOptions { Background = Colors.White }).Save("gpu.png");
```

Packages: `XenoAtom.Drawing`, `XenoAtom.Drawing.Vulkan`. It needs a driver for Vulkan 1.3. On a Mac the package brings MoltenVK.

`XenoAtom.Graphics` comes with it and has the device, command buffers, textures and swapchains. The names of formats are `PixelFormat.R8_G8_B8_A8_UNorm_SRgb`.

## One frame of a window

```csharp
var status = swapchain.Acquire();                                      // waits for the display
if (status is SwapchainStatus.Success or SwapchainStatus.Suboptimal)
{
    commands.Begin();
    renderer.Render(commands, swapchain.Framebuffer, recorder, options); // records, does not submit
    commands.End();
    device.Submit(commands, swapchain);
    status = swapchain.Present();                                      // look at this status too
}
```

## What goes wrong most often

- Basics, from the skill `xenoatom-drawing`: `new RectF64(left, top, right, bottom)`, or `RectF64.FromSize(left, top, width, height)`. `FillRect`, `FillRoundedRect`, `FillEllipse`, `Fill(path, …)`, `StrokeLine`. The matrix is the last argument.
- `Render` records the frame into your command buffer, and nothing of it is drawn before `Submit`. What it prepares, such as tiles and new images, it can submit itself at once.
- **The size of a swapchain is in pixels of the screen**, not in points. Scale the content with `RenderOptions.Transform`.
- **A swapchain without `ColorSrgb = true` needs `BlendSpace.EncodedSrgb`** to be fast. With `ColorSrgb`, take the default.
- Give the swapchain `PixelFormat.R32_Float` as its depth. The GPU then skips what opaque shapes hide.
- Resize after `Suboptimal` and `OutOfDate`. Create a new one after `SurfaceLost`.
- `RenderToBitmap` waits for the GPU and copies. Never use it to show a window.
- A renderer, like a command buffer, belongs to one thread at a time.
- Dispose in this order: swapchain, renderer, device, manager, and then the window.
- Both namespaces for the GPU have a `TextureImage` and a `VideoImage`. Import only the one that you use.

## You want to

| To | Read |
| :--- | :--- |
| A complete window with SDL3 | [references/example-window.md](references/example-window.md) |
| Connect to another window library, resize, lost surfaces | [references/window.md](references/window.md) |
| Draw into a texture | [references/offscreen.md](references/offscreen.md) |
| Choose formats and blend spaces | [references/formats.md](references/formats.md) |
| Wide gamut and HDR | [references/hdr.md](references/hdr.md) |
| Show a texture of a scene or an engine in a picture | [references/textures.md](references/textures.md) |
| Video and decoded planes | [references/video.md](references/video.md) |
| Several command buffers, threads, windows | [references/threads.md](references/threads.md) |
| Start without a stutter | [references/start.md](references/start.md) |
| Survive a lost device | [references/lost-device.md](references/lost-device.md) |
| macOS, drivers, validation, a fallback to the CPU | [references/systems.md](references/systems.md) |

Redrawing only what changed, and GPU times: the skill `xenoatom-drawing-performance`.

More depth, as Markdown: `https://raw.githubusercontent.com/XenoAtom/XenoAtom.Drawing/main/site/docs/vulkan.md`. The device itself: `https://raw.githubusercontent.com/XenoAtom/XenoAtom.Graphics/main/doc/readme.md`.
