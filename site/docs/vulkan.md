---
title: With Vulkan
---
# With Vulkan

A `VulkanRenderer` draws your picture into a bitmap, a window or a texture.

```csharp
using var manager = GraphicsManager.Create();
using var device = manager.GetBestAdapter().CreateDevice();
using var renderer = new VulkanRenderer(device);

renderer.RenderToBitmap(picture, new(1280, 720)).Save("picture.png");
```

You need `XenoAtom.Drawing.Vulkan` and a driver for Vulkan 1.3. The package brings [XenoAtom.Graphics](https://github.com/XenoAtom/XenoAtom.Graphics) for the device and its commands.

`RenderToBitmap` waits for the GPU and copies the pixels back. For a window, keep the device and the renderer and draw straight into the window.

## Draw into a window

Open a window with a library such as SDL3. Give its native handles to a `SwapchainSource`. Here is the Windows version, with the device and renderer from above.

```csharp
var source = SwapchainSource.CreateWin32(
    windowHandle,
    System.Runtime.InteropServices.NativeLibrary.GetMainProgramHandle());
using var swapchain = device.CreateSwapchain(new SwapchainDescription(
    source, 1280, 720, PixelFormat.R32_Float, syncToVerticalBlank: true) { ColorSrgb = true });
using var commands = device.CreateCommandBuffer();
var options = new RenderOptions
{
    Background = Colors.White,
    Transform = Matrix3x2F64.CreateScale(scaleOfTheScreen),
};

// For each frame
var status = swapchain.Acquire();
if (status is SwapchainStatus.Success or SwapchainStatus.Suboptimal)
{
    recorder.Clear();
    DrawFrame(recorder);

    commands.Begin();
    renderer.Render(commands, swapchain.Framebuffer, recorder, options);
    commands.End();
    device.Submit(commands, swapchain);
    var shown = swapchain.Present();
}
```

- On Linux use `CreateXlib` or `CreateWayland`. On macOS give `CreateMetalLayer` the `CAMetalLayer` of your view.
- Give the swapchain the size of the window in **screen pixels**. `R32_Float` is the depth buffer, which helps the GPU skip hidden shapes.
- `Render` sets the framebuffer and records commands. You submit them and present the image.
- Check **both** `Acquire` and `Present`. Resize after `Suboptimal` or `OutOfDate`, and replace the swapchain after `SurfaceLost`.

[Drawing only what changed](redraw.md#a-window-with-a-swapchain) has the whole loop. The [Gallery sample](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/samples/Gallery/GalleryWindow.cs) shows how to get the handles and the size from SDL3.

Keep the window and its layer alive until you dispose of the swapchain and the device.

### When a frame was on the screen

A window can tell you when its last frames appeared, for example to keep a video and its sound together. Create the device with `EnablePresentTiming`, and read the times after `Present`:

```csharp
using var manager = GraphicsManager.Create();
using var device = manager.GetBestAdapter().CreateDevice(
    new GraphicsDeviceOptions { EnablePresentTiming = true });

// After Present
Span<PresentTiming> timings = stackalloc PresentTiming[8];
var count = window.ReadPresentTimings(timings);
foreach (var timing in timings[..count])
{
    var age = System.Diagnostics.Stopwatch.GetElapsedTime(timing.Timestamp);
}
```

Here `window` is the `SurfaceSwapchain` from `CreateSwapchain`. Not every system knows these times: `window.TimingStage` is then `None`. Use your own clock there.

[What a frame did](statistics.md#the-time-of-the-gpu) says how long the GPU took to draw it.

## Vulkan on macOS

On a Mac with Apple silicon and macOS 26, [XenoAtom.Drawing.Metal](metal.md) draws without this layer in between. Take Vulkan for other Macs, or to have the same code on all systems.

The package includes MoltenVK for Apple silicon and Intel Macs. It runs Vulkan on Metal without any installation. If you ship MoltenVK, include its Apache-2.0 license with your application licenses. You can find it in `licenses/LICENSE` in the `XenoAtom.Interop.moltenvk` package.

With MoltenVK, redraw the whole window each frame. `ImageAge` is always zero, so [redraw history](redraw.md#a-window-with-a-swapchain) does this for you. You cannot wait for the display (`CanWaitForPresent` is false). A request for premultiplied window alpha falls back to inherited alpha.

For validation layers or the KosmicKrisp driver, install the [Vulkan SDK](https://vulkan.lunarg.com/). Run its setup script in the shell that starts your program, using the version you installed.

```sh
source ~/VulkanSDK/1.4.370.0/setup-env.sh
dotnet run
```

If you launch from an editor, give it the same environment. See the [driver search order in XenoAtom.Graphics](https://github.com/XenoAtom/XenoAtom.Graphics/blob/main/doc/readme.md#getting-started).

If you supply your own loader and driver, leave MoltenVK out of the build and publish outputs by setting this in the application project.

```xml
<PropertyGroup>
  <XenoAtomGraphicsMoltenVK>false</XenoAtomGraphicsMoltenVK>
</PropertyGroup>
```

## Draw into a texture

```csharp
var description = TextureDescription.Texture2D(1280, 720, 1, 1,
    PixelFormat.R8_G8_B8_A8_UNorm_SRgb, TextureUsage.RenderTarget | TextureUsage.Sampled);
using var texture = device.CreateTexture(description);
using var framebuffer = device.CreateFramebuffer(new FramebufferDescription(null, texture));

commands.Begin();
renderer.Render(
    commands,
    framebuffer,
    picture,
    new RenderOptions { Background = Colors.White });
commands.End();
device.Submit(commands);
```

`RenderTarget` lets you draw into the texture. `Sampled` lets you read it in another draw.

## Formats

Give the framebuffer one color target with one sample per pixel. With the [blend space](rendering.md#blending) in the table and the default output, the GPU can mix colors directly in the target.

| `PixelFormat` | `BlendSpace` | Matching bitmap |
| :--- | :--- | :--- |
| `R8_G8_B8_A8_UNorm_SRgb` | `Linear` | `Rgba8Srgb` |
| `B8_G8_R8_A8_UNorm_SRgb` | `Linear` | `Bgra8Srgb` |
| `R8_G8_B8_A8_UNorm`, `B8_G8_R8_A8_UNorm` | `EncodedSrgb` | `Rgba8Srgb`, `Bgra8Srgb` |
| `R10_G10_B10_A2_UNorm`, `B10_G10_R10_A2_UNorm` | `EncodedSrgb` | `Rgb10Srgb` for opaque `R10` |
| `R16_G16_B16_A16_UNorm`, `R5_G6_B5_UNorm` | `EncodedSrgb` | |
| `R16_G16_B16_A16_Float` | `Linear` | `RgbaF16Linear` |
| `R32_G32_B32_A32_Float`, `R11_G11_B10_Float` | `Linear` | |

Other combinations can need a conversion at the end. Text gets gray edges whenever the renderer must draw into an intermediate texture, for example with `IsPrecise` on an 8-bit target.

For `ContinuesTarget`, use a matching pair from the table. Give the texture both uses from the example, one layer and one level. Keep its own format.

## Wide gamut and HDR

```csharp
var source = SwapchainSource.CreateWin32(
    windowHandle,
    System.Runtime.InteropServices.NativeLibrary.GetMainProgramHandle());
var description = new SwapchainDescription(
    source,
    1280,
    720,
    PixelFormat.R32_Float,
    syncToVerticalBlank: true)
{
    PreferredFormat = new SwapchainFormat(
        PixelFormat.R16_G16_B16_A16_Float,
        SwapchainColorSpace.ScRgb),
};
```

Create the swapchain with this description. The screen may offer another format. After `Acquire`, check `ActiveFormat` and match [`RenderOptions.Output`](rendering.md#wide-gamut-and-hdr) to what you got.

| `ActiveFormat.ColorSpace` | What to set |
| :--- | :--- |
| `DisplayP3` | `Primaries = ColorPrimaries.DisplayP3` |
| `ScRgb` on Windows | `Curve = OutputCurve.ScRgb` and the white level of the display |
| `ScRgb` on macOS with KosmicKrisp, without HDR metadata | `Curve = OutputCurve.Linear` |
| `Rec2020Pq` or `Rec2020Hlg` | `ColorPrimaries.Rec2020`, the matching `Pq` or `Hlg` curve and an opaque background |

For an ordinary sRGB window, leave `Output` unset.

Get the current HDR headroom from the window system. Update it when the window changes screens or the brightness changes.

The tests check the numbers. These settings still need a visual check on real wide-gamut and HDR screens.

## Textures of your program

```csharp
var view = new TextureImage(sceneTexture, BitmapAlpha.Opaque);
recorder.DrawImage(view, new RectF64(0, 0, 640, 360));
var picture = recorder.Finish();

// In each frame, after Acquire
commands.Begin();
DrawScene(commands, sceneFramebuffer);
renderer.Render(commands, swapchain.Framebuffer, picture, options);
commands.End();
device.Submit(commands, swapchain);
swapchain.Present();
```

Here `sceneFramebuffer` draws into `sceneTexture`. Each frame shows the new scene in the same picture. Keep the texture alive while you use the picture. The picture cannot draw into the texture it reads.

- Use a 2D texture with `TextureUsage.Sampled`, one layer and one sample per pixel. For an array, give a view of one layer.
- `R8_G8_B8_A8_UNorm_SRgb` and `R16_G16_B16_A16_Float` work both to draw into and to read. Not every target format can be read.
- For transparency use `PremultipliedLinear` if you multiplied by alpha in linear light, or `PremultipliedEncoded` if you multiplied after encoding.
- Supply each mip level after each change. For linear light, or opaque pixels and linear products in an sRGB format, use `commands.GenerateMipmaps(sceneTexture)` with `TextureUsage.GenerateMipmaps` and a format that supports it.
- With `IsSrgbEncoded` and a format without sRGB, average decoded linear light and encode the result. For `PremultipliedEncoded`, unpremultiply, decode and premultiply before averaging; afterwards unpremultiply, encode and premultiply the result (or write transparent black when alpha is zero).
- Give `Fallback` a bitmap if you also draw [without a GPU](cpu.md). It keeps its own colors and alpha.

For opaque encoded numbers, use an sRGB format or view, or set `IsSrgbEncoded = true`, including for 10-bit textures whose alpha bits may be zero.

Textures use sRGB primaries by default. Set `Primaries = ColorPrimaries.DisplayP3` for Display P3, with either alpha convention or opaque pixels, including linear floats. This does not choose the transfer curve: formats without sRGB still mean linear light unless you use `IsSrgbEncoded` for opaque normalized numbers or `PremultipliedEncoded` for normalized products.

A [redraw history](redraw.md) counts the texture as changed in every frame. For a scene that can pause, set `UsesExplicitInvalidation = true` and call `view.Invalidate()` when you draw a new scene.

## Several command buffers

```csharp
using var scene = device.CreateCommandBuffer(); // keep both command buffers

// In each frame, after Acquire
scene.Begin();
DrawScene(scene, sceneFramebuffer);
scene.End();

commands.Begin();
renderer.Render(commands, swapchain.Framebuffer, picture, options);
commands.End();
device.Submit(new SubmitDescription
{
    CommandBuffers = [scene, commands],
    Swapchain = swapchain,
});
swapchain.Present();
```

You can record the scene and the picture on different threads. Give each thread its own command buffer and use each renderer on one thread at a time. Submit all buffers for the window together, in the order you want them to run.

## A faster start

Save the pipelines the driver compiled and use them again at the next start.

```csharp
var folder = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "MyProgram");
var file = Path.Combine(folder, "pipelines.bin");
using var manager = GraphicsManager.Create();
using var device = manager.GetBestAdapter().CreateDevice(new()
{
    PipelineCacheData = File.Exists(file) ? File.ReadAllBytes(file) : default,
});

// Draw until the window closes
Directory.CreateDirectory(folder);
File.WriteAllBytes(file + ".new", device.GetPipelineCacheData());
File.Move(file + ".new", file, overwrite: true);
```

Keep the file where only the user can write. The device ignores a damaged file or one for another GPU or driver.

Before an animation, call `renderer.PrepareAsync(picture)` on the rendering thread. It prepares pipelines in the background for the format and options of the last frame.

## When the device is lost

Catch `GraphicsDeviceLostException` around the loop for all windows of the device.

1. Stop all threads that use the device. Dispose of its resources, then the device and the manager.
2. Create a new manager, device, renderer and swapchains. Invalidate each redraw history.
3. Recreate textures and [GPU surfaces](surfaces.md). Record the pictures that use them again.

Keep your other pictures, bitmaps, fonts and paths. The new renderer can draw them as they are.
