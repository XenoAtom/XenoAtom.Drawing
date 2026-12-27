# Drawing with the GPU

`XenoAtom.Drawing.Vulkan` draws with Vulkan 1.3. [XenoAtom.Graphics](https://github.com/XenoAtom/XenoAtom.Graphics) gives the device, the swapchain and the command buffers, and comes with the package. A `VulkanRenderer` records the commands for a picture.

## Into a window

Open a window with a library that gives you its native handles. Pass them to `SwapchainSource.CreateWin32` on Windows, or `CreateXlib` or `CreateWayland` on Linux. On macOS, pass the `CAMetalLayer` of the view to `CreateMetalLayer`. Keep the window and its layer alive until you dispose of the swapchain and the device.

```csharp
SwapchainSource source = SwapchainSource.CreateWin32(windowHandle, System.Runtime.InteropServices.NativeLibrary.GetMainProgramHandle());

using var manager = GraphicsManager.Create();
using var device = manager.GetBestAdapter().CreateDevice();
using var swapchain = device.CreateSwapchain(new SwapchainDescription(source, 1280, 720, PixelFormat.R32_Float, syncToVerticalBlank: true) { ColorSrgb = true });
using var commands = device.CreateCommandBuffer();
using var renderer = new VulkanRenderer(device);
var recorder = new PictureRecorder();

// For each frame
if (swapchain.Acquire() is SwapchainStatus.Success or SwapchainStatus.Suboptimal)
{
    recorder.Clear();
    DrawFrame(recorder);

    commands.Begin();
    renderer.Render(commands, swapchain.Framebuffer, recorder, new RenderOptions { Background = Colors.White, Transform = Matrix3x2F64.CreateScale(scaleOfTheScreen) });
    commands.End();
    device.Submit(commands, swapchain);
    swapchain.Present();
}
```

- **The size of the swapchain is in pixels** of the screen. If the window gets another size, or `Acquire` or `Present` returns something else than `Success`, call `swapchain.Resize`. [Drawing only what has changed](redraw.md#drawing-a-part-of-a-frame) has a whole loop with this.
- **`PixelFormat.R32_Float` is a depth, and `ColorSrgb` a format with sRGB.** The picture is the same without them, but [takes longer](performance.md).
- `Render` takes a recorder or a finished `Picture`, and [`RenderOptions`](rendering.md#options). It sets the framebuffer itself, so nothing has to be called between `Begin` and `Render`.
- The sample [`Gallery`](../samples/Gallery/GalleryWindow.cs) uses [SDL3](https://github.com/edwardgushchin/SDL3-CS) for the window. It asks SDL for the size in pixels when the window changes size or moves to another screen.

## What it needs

A device with Vulkan 1.3. On Windows and Linux, the driver of the GPU has it. macOS has no Vulkan of its own: install the [Vulkan SDK](https://vulkan.lunarg.com/), whose driver KosmicKrisp translates Vulkan to Metal. Its script sets the variables `VULKAN_SDK`, which says where Vulkan is, and `VK_DRIVER_FILES`, which chooses the driver:

```sh
source ~/VulkanSDK/<version>/setup-env.sh
dotnet run
```

## Into a bitmap or a texture

`RenderToBitmap` draws a picture into a [`Bitmap`](images.md), which can be saved:

```csharp
using var manager = GraphicsManager.Create();
using var device = manager.GetBestAdapter().CreateDevice();
using var renderer = new VulkanRenderer(device);

var twice = new RenderOptions { Background = Colors.White, Transform = Matrix3x2F64.CreateScale(2) };
renderer.RenderToBitmap(picture, new(1280, 720), twice).Save("picture.png");
```

Each call creates a texture and waits for the GPU, so this is for files and tests, and not for frames.

With a command buffer of your own, draw into a texture, and copy it to one that the CPU can read:

```csharp
var description = TextureDescription.Texture2D(1280, 720, 1, 1, PixelFormat.R8_G8_B8_A8_UNorm_SRgb, TextureUsage.RenderTarget);
using var texture = device.CreateTexture(description);
using var framebuffer = device.CreateFramebuffer(new FramebufferDescription(null, texture));
using var staging = device.CreateTexture(description with { Usage = TextureUsage.Staging });

commands.Begin();
renderer.Render(commands, framebuffer, picture, new RenderOptions { Background = Colors.White });
commands.CopyTexture(texture, staging);
commands.End();
device.Submit(commands).Wait();

var pixels = device.Map<byte>(staging, MapMode.Read);
var bitmap = new Bitmap(new Size32(1280, 720), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, pixels.Span, (int)pixels.MappedResource.RowPitch);
device.Unmap(staging);
```

Another program can show the texture, or this one as a [`TextureImage`](#textures-of-the-application).

## Formats

A framebuffer has one color target with one sample per pixel. Others throw an `ArgumentException`.

| `PixelFormat` of the target | Its numbers | With `BlendSpace.Linear` | With `BlendSpace.EncodedSrgb` | `BitmapFormat` with the same pixels |
| :--- | :--- | :--- | :--- | :--- |
| `R8_G8_B8_A8_UNorm_SRgb` | sRGB | **direct** | converted | `Rgba8Srgb` |
| `B8_G8_R8_A8_UNorm_SRgb` | sRGB | **direct** | converted | `Bgra8Srgb` |
| `R8_G8_B8_A8_UNorm` | sRGB | converted | **direct** | `Rgba8Srgb` |
| `B8_G8_R8_A8_UNorm` | sRGB | converted | **direct** | `Bgra8Srgb` |
| `R10_G10_B10_A2_UNorm`, `B10_G10_R10_A2_UNorm` | sRGB | converted | **direct** | `Rgb10Srgb` (for `R10`), only if it is opaque |
| `R16_G16_B16_A16_UNorm`, `R5_G6_B5_UNorm` | sRGB | converted | **direct** | |
| `R16_G16_B16_A16_Float` | linear light | **direct** | converted | `RgbaF16Linear` |
| `R32_G32_B32_A32_Float`, `R11_G11_B10_Float` | linear light | **direct** | converted | |

- **[Drawing over old pixels](rendering.md#drawing-over-old-pixels)** with `ContinuesTarget` always needs a **direct** format, even for an empty picture. Give a 2D texture with `TextureUsage.RenderTarget | TextureUsage.Sampled`, one layer, one level and its own format, not a view with another format. Otherwise `Render` throws an `ArgumentException`. The old pixels are the ones at the time the GPU runs the commands. Only a picture with modes or backdrops at its root needs an extra read. The modes that read a copy share its texture, however many such passes follow each other.
- **A copy preserves the colors beside a draw.** For `R16_G16_B16_A16_UNorm` and `R32_G32_B32_A32_Float`, the renderer uses the target's own format for the frame. Before a backdrop blurs these pixels, it copies the ones it needs to a layer with 16-bit floats. Only that layer needs linear filtering.
- ***Converted*** means that the GPU cannot mix like this in the target. The picture is then drawn into a target of the renderer with 16-bit floats, and converted once at its end. This needs 12 bytes for each pixel, and for 3072 × 2048 pixels 0.15 to 0.3 ms on an Apple M4 Pro. Text is gray there.
- **`BlendSpace.EncodedDisplayP3`** draws directly only into a normalized target without sRGB whose `Output` has `ColorPrimaries.DisplayP3` and `OutputCurve.Srgb` (including a Display P3 [`DrawingSurface`](surfaces.md)). Any other target uses the conversion pass.
- **Some GPUs, such as the GeForce RTX 4070, blend into a target with sRGB at half speed.** This is the price of mixing linear light. For a transparent shape over 3840 × 2160 pixels, it is about 0.1 ms instead of 0.05 ms. A format without sRGB and `BlendSpace.EncodedSrgb` avoid it, but colors are then mixed as in a browser.
- **The alpha of the bitmap** is `Opaque` if the `Background` is. Otherwise it is `PremultipliedLinear` for a format with sRGB or linear light, and `PremultipliedEncoded` for the others.
- A texture of your own can have an sRGB view: create it with `TextureUsage.MutableFormat`, and set `Format` in the `FramebufferAttachmentDescription`.
- LCD text needs a device with `GraphicsFeatures.DualSourceBlend`.

## Wide gamut and HDR

Request a wide-gamut or HDR format on the swapchain with `PreferredFormat`, check `ActiveFormat` after `Acquire`, and pass the matching [`OutputColor`](rendering.md#wide-gamut-and-hdr) in `RenderOptions.Output`:

```csharp
SwapchainSource source = SwapchainSource.CreateWin32(windowHandle, System.Runtime.InteropServices.NativeLibrary.GetMainProgramHandle());
var wanted = new SwapchainFormat(PixelFormat.R16_G16_B16_A16_Float, SwapchainColorSpace.ScRgb);
using var hdrSwapchain = device.CreateSwapchain(new SwapchainDescription(source, 1280, 720, PixelFormat.R32_Float, syncToVerticalBlank: true)
{
    ColorSrgb = true,
    PreferredFormat = wanted,
});

if (hdrSwapchain.Acquire() is SwapchainStatus.Success or SwapchainStatus.Suboptimal)
{
    var output = hdrSwapchain.ActiveFormat switch
    {
        { ColorSpace: SwapchainColorSpace.DisplayP3 } => new OutputColor { Primaries = ColorPrimaries.DisplayP3 },
        { ColorSpace: SwapchainColorSpace.ScRgb } => new OutputColor { Curve = OutputCurve.ScRgb, WhiteLevel = 203, Headroom = 4 },
        { ColorSpace: SwapchainColorSpace.Rec2020Pq } => new OutputColor { Primaries = ColorPrimaries.Rec2020, Curve = OutputCurve.Pq },
        _ => default,
    };

    commands.Begin();
    renderer.Render(commands, hdrSwapchain.Framebuffer, recorder, new RenderOptions { Background = Colors.Black, Output = output });
    commands.End();
    device.Submit(commands, hdrSwapchain);
    hdrSwapchain.Present();
}
```

- **Formats and curves:** see the [format rule](rendering.md#wide-gamut-and-hdr).
- **Cost of the last pass:** with `default`, there is no working target and no extra pass. With a non-default `Output`, the renderer draws into a 16-bit float working target with depth (or 32-bit float for a 32-bit float target) and runs one conversion pass at the end, created lazily on first use. On an Apple M4 Pro with KosmicKrisp at 3072 × 2048 pixels:

| Mode at 3072 × 2048 | Working target | Full frame GPU delta | 64 × 64 `Area` total GPU |
| :--- | :--- | ---: | ---: |
| Display P3, 8-bit (`B8_G8_R8_A8_UNorm_SRgb`) | 16-bit float + depth, 72.5 MiB (12 bytes/px) | +0.11 ms (p10), +0.13 ms (median) | 0.034 ms (+0.000 ms) |
| Linear, 16-bit float (`Headroom = 4`) | 16-bit float + depth, 72.5 MiB (12 bytes/px) | +0.13 ms (p10), +0.17 ms (median) | 0.034 ms (+0.000 ms) |
| Rec. 2020 `Pq`, 10-bit (`R10_G10_B10_A2_UNorm`) | 16-bit float + depth, 72.5 MiB (12 bytes/px) | +0.32 ms (p10) | 0.036 ms (+0.000 ms) |

Partial redraws (`Area`) restrict both passes to the dirty rectangle.

### Where each platform reports display colors

Vulkan does not report the live SDR white level or display headroom, so the application reads them from the windowing system and passes them in `OutputColor`. Changing `WhiteLevel` or `Headroom` updates push constants only and allocates no managed memory.

| Platform | Swapchain `PreferredFormat` | `OutputColor` | Where the application reads `WhiteLevel` and `Headroom` |
| :--- | :--- | :--- | :--- |
| Windows (HDR) | `R16_G16_B16_A16_Float` + `ScRgb` | `Curve = OutputCurve.ScRgb`, `WhiteLevel`, `Headroom` | `AdvancedColorInfo.SdrWhiteLevelInNits` and `MaxLuminanceInNits / SdrWhiteLevelInNits` |
| Windows (PQ) | `R10_G10_B10_A2_UNorm` + `Rec2020Pq` | `Primaries = ColorPrimaries.Rec2020`, `Curve = OutputCurve.Pq`, `WhiteLevel`, `Headroom` | Same as above; pass mastering metadata via `Swapchain.TrySetHdrMetadata` |
| Windows (SDR) | Default sRGB, or `DisplayP3` if listed | `default`, or `Primaries = ColorPrimaries.DisplayP3` | `WhiteLevel` and `Headroom` not needed (`OutputCurve.Srgb`) |
| macOS (EDR) | `R16_G16_B16_A16_Float` + `ScRgb` (without HDR metadata) | `Curve = OutputCurve.Linear`, `Headroom` | `NSScreen.maximumExtendedDynamicRangeColorComponentValue` (`1.0` = normal screen white) |
| macOS (P3 SDR) | `B8_G8_R8_A8_UNorm_SRgb` + `DisplayP3` | `Primaries = ColorPrimaries.DisplayP3` | None needed |
| Wayland | `color-management-v1` + matching `SwapchainFormat` | Matching `Primaries`, `Curve`, `Headroom` | `wp_image_description_info_v1`: `target_luminance.max_lum / luminances.reference_lum` (estimate) |
| X11 | Default sRGB (or `DisplayP3` if listed) | `default` | No standard live HDR headroom API |

None of these rows has been tried on a real wide-gamut or HDR screen yet. On macOS with KosmicKrisp, do not call `Swapchain.TrySetHdrMetadata` on an `ScRgb` swapchain unless you want macOS system tone mapping where 1.0 means 1 cd/m²; without metadata, 1.0 is normal screen white (`OutputCurve.Linear`). On KosmicKrisp, `Pq` and `Hlg` swapchains also need `R16_G16_B16_A16_Float` for extended range.

## Textures of the application

A `TextureImage` is a texture of the application as an image, for a 3D view, or a picture that was drawn into a texture. It works everywhere where a `Bitmap` does:

```csharp
var view = new TextureImage(sceneTexture, BitmapAlpha.Opaque);
recorder.DrawImage(view, new RectF64(0, 0, 640, 360));
recorder.FillEllipse(new RectF64(660, 0, 860, 200), new ImagePattern(view));

// For each frame, with the same picture
commands.Begin();
DrawScene(commands, sceneFramebuffer);
renderer.Render(commands, swapchain.Framebuffer, picture, options);
```

- **The pixels** are the ones that the texture has when the GPU executes the commands of `Render`. Write to it with commands that come before: in the same command buffer, or in one that is submitted earlier. No barrier is needed.
- **When it changes:** a [`RedrawHistory`](redraw.md) draws it again in each frame, because nobody knows when the application writes to it. For a texture that changes less often, such as a 3D view that can be paused, set `UsesExplicitInvalidation`, and call `Invalidate` for each new frame.
- **The colors**: a format with sRGB is decoded, and all others have linear light. If an 8-bit texture has encoded numbers but no format with sRGB, create it with `TextureUsage.MutableFormat` and give a `TextureView` with this format.
- **The alpha** is `Opaque`, `PremultipliedLinear` or `PremultipliedEncoded`. With `Opaque`, nothing looks at the alpha of the texture, which can be anything, as in many 3D scenes. The second is what a renderer draws into a transparent texture whose format has sRGB or floats. The third is for another program that has [multiplied the colors after they were encoded](images.md#pixels-of-other-libraries), such as a page with WebGL. It uses sRGB numbers even in a format without sRGB, except for floats, which hold linear light. To exchange a color channel and alpha for encoded products, use a view without sRGB.
- **The [smaller copies](images.md#smaller-copies)** for `LinearMipmap` are the levels of the texture or view. With one level, it looks as with `Linear`. With several, write every level before drawing and update them after each change. For opaque pixels or products in linear light, use `TextureUsage.GenerateMipmaps` and `CommandBuffer.GenerateMipmaps` if the format supports it.
- **For encoded products**, make each smaller level in linear light. Divide each color by alpha, decode it and multiply by alpha. Average these products and the alpha. Divide by the new alpha, encode and multiply by the new alpha. At zero alpha use transparent black. For example, black and white with alpha 128 average to gray 188 in sRGB, stored as 94 after multiplication.
- **The planes of a video decoder** have no red, green and blue. A [`VideoImage`](images.md#video) converts them.
- **The texture belongs to the application.** Keep it as long as pictures with it are drawn, then dispose it. Recordings that need it keep it alive, and a renderer that has drawn it with `Opaque` can keep its memory until the renderer draws its next frame or is disposed. The `TextureImage` itself needs no disposal.

A renderer that cannot read the texture, because it has another device or because the texture is disposed, draws the bitmap in `Fallback`, stretched to the size of the texture. Without one, `Render` throws a `NotSupportedException` or an `ObjectDisposedException` before it records anything. A picture cannot show the texture into which it is drawn: this throws an `ArgumentException`.

The texture is 2D and has `TextureUsage.Sampled` and one sample per pixel. Its format has red, green and blue: 8 bits, `R10_G10_B10_A2_UNorm`, `R5_G6_B5_UNorm`, `R16_G16_B16_A16_Float`, `R11_G11_B10_Float`, or compressed with BC1, BC2, BC3 or BC7.

## Recordings

`Render` records the picture and does not submit it. Only what it prepares goes to the GPU at once, with commands of its own: tiles, images, and the pixels of each [`PictureImage`](images.md#a-picture-as-an-image). One that shows a texture of the application is drawn by your commands, so it has the pixels that the texture has then. When the command buffer is submitted does not matter: at once, some frames later, more than once, or never. The renderer writes to no place that a recording still reads. A command buffer that is kept keeps the memory that it reads, so reset or dispose it when nobody needs it any more. A renderer can be disposed while the GPU still draws its commands.

One thread at a time can use a renderer. Afterwards, the command buffer still has the framebuffer, with the viewport, the scissor and the render area of all its pixels, but other pipelines and resources.

## A faster start

The first frame of a program has to create pipelines. On an Apple M4 Pro, a small program that is published with NativeAOT needs about 270 ms until its first frame is there, and 90 ms of them are for the pipelines. An image in the frame needs more of them. With the JIT, the program needs about 410 ms. With the pipelines of an earlier run, the 90 ms become 5 ms. So save them at the end, and give them to the device at the next start:

```csharp
var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MyProgram", "pipelines.bin");
using var manager = GraphicsManager.Create();
using var device = manager.GetBestAdapter().CreateDevice(new() { PipelineCacheData = File.Exists(file) ? File.ReadAllBytes(file) : default });

using (var renderer = new VulkanRenderer(device))
{
    // Create the swapchain, and draw until the window is closed
}

Directory.CreateDirectory(Path.GetDirectoryName(file)!);
File.WriteAllBytes(file + ".new", device.GetPipelineCacheData());
File.Move(file + ".new", file, overwrite: true); // So there is never half a file
```

- **A file that does not fit is ignored:** one of another GPU, of another driver or of an older version of XenoAtom.Graphics, and also a damaged one, because the data ends with a hash. The start is then as slow as without a file, and the end writes a new one.
- **Keep the file where only the user can write.** The hash finds damage, but not a change that somebody makes on purpose, and the driver trusts the data.
- **The very first start of a new program is the slowest one**, because the system and the driver have never seen its shaders. It took 2.5 to 3 seconds here, and only once. What needs no device can happen on another thread meanwhile: [finding the fonts](fonts.md#fonts-by-their-name), loading images, and recording the first picture.

The first frame with a layer, a [filter](effects.md#several-steps), another blend mode, a plane, a video, a [gain map or HDR roll-off](images.md#gain-maps-and-hdr-roll-off) needs a few pipelines more. If it is part of an animation, let another thread create them before, for the picture of this frame, or for a small one that has the same:

```csharp
var sample = new PictureRecorder();
using (sample.Layer(new LayerOptions { Filter = new BlurFilter(20), BlendMode = BlendMode.Multiply }))
{
    sample.FillRect(new(0, 0, 1, 1), Colors.White);
}
Task ready = renderer.PrepareAsync(sample.Finish());
```

- **Nobody has to wait for the task.** A frame that comes earlier creates what is missing, and its pixels are the same.
- **Call it after a first frame,** because it also prepares what the target of the last one needs, such as the curve of an HDR screen. The next frame should have the same format and the same options.
- **Or give it the target:** the `OutputDescription` of the next frame, and its options. This prepares the very first frame too. It is also the way for a program that draws into a window and into a [`DrawingSurface`](surfaces.md): the last frame can be the one of the surface.
- **All in the picture counts,** also what nobody can see, and what its [image slots](images.md#images-that-are-replaced) show now.
- **All filters share three pipelines:** one for blurs, one for colors, offsets and mixing, and one for all that reads the pixels around a pixel, and for noise. Many blend modes share one too, such as all from `Overlay` on.

## When the device is lost

A GPU can be reset by its driver, get a new driver, or be unplugged. Then `Submit`, `Present`, a wait for the GPU, or `Render` throws a `GraphicsDeviceLostException`, and so does every later frame. All windows that share the device lose it together. Catch the exception around the loop that draws them all with one renderer. Stop every worker that uses the device before disposing its resources.

```csharp
var histories = new[] { new RedrawHistory(), new RedrawHistory() };
while (!DrawFrames(histories))
{
    // The device was lost. The next round has a new one.
}

static bool DrawFrames(RedrawHistory[] histories)
{
    using var manager = GraphicsManager.Create(); // A new one too: the list of GPUs can have changed
    using var device = manager.GetBestAdapter().CreateDevice();
    try
    {
        using var renderer = new VulkanRenderer(device);
        // Create a swapchain and command buffers for each window.
        // Draw the windows in turn until all are closed.
        return true;
    }
    catch (GraphicsDeviceLostException)
    {
        foreach (var history in histories)
        {
            history.Invalidate();
        }
        return false;
    }
}
```

- **Pictures, paths, glyphs, gradients and bitmaps stay.** They belong to no device, so the new renderer draws the same ones. Its first frame takes longer, because it copies the images again and cuts the paths again.
- **A [`TextureImage`](#textures-of-the-application) goes with the device of its texture.** Create both again, and record the pictures that show it again.
- **Invalidate every history,** even for a hidden window. Its new swapchain has none of the old pixels. A [GPU surface](surfaces.md#the-view-and-a-snapshot) loses its pixels too.
- `Dispose` works as always, in the usual order: the device last.

## Limits

Shapes and numbers never make `Render` throw. An image that is not there can: a [texture of the application](#textures-of-the-application), or a [`WritableBitmap`](images.md#pictures-with-a-writablebitmap) that the same thread still reads or writes. What does not fit is not drawn, and the rest of the frame is. The [`RenderResult`](rendering.md#when-something-is-missing) has the kind of each limit that was reached:

| What | Limit | Kind |
| :--- | :--- | :--- |
| Shapes in a frame | 4 million, or more if the device has buffers with more than 128 MB | `Shapes` |
| Tiles of 16 × 16 pixels at the edges of paths in a frame | 8 million, in the same way | `Shapes` |
| Gradients, shadows, images and layers in a frame | 2 million, in the same way. At most 524,288 of them can be shadows | `Shapes` |
| Clips in each other that are not straight rectangles | 64. A clip that is completely inside of the ones around it does not count | `Nesting` |
| New clips by a path in a frame | 32 MB, with 8 bytes for each square of 16 × 16 pixels in their bounds | `Shapes` |
| Layers in each other | 64, and a blur counts as several | `Nesting` |
| Blend modes and backdrops on top of each other | 4,096 extra passes in a row per frame. Draws beside each other can share a pass | `Blending` |
| All layers of a frame | 64 times the pixels of the target, or 67,108,864 if this is more. A layer that needs a texture of its own counts as 65,536 at least. One as large as a 4K target needs 66 MB. A pixel of a [`ConvolutionFilter`](effects.md#several-steps) with more than 64 factors counts once for every 64 of them. | `LayerPixels` |
| [Seamless layers](layers.md#shapes-that-share-an-edge) in a frame | 32 MB for the lists of their shapes, or more textures in one layer than a pass can read (256 or the device limit, whichever is lower). The layer can have seams | `SeamlessLayers` |
| Pixels of an image in one direction, as a pattern or in nine parts | The limit of the device, at least 4,096 and mostly 16,384 (two thirds of that for a photo with a gain map). A larger one is drawn from a smaller copy | `ImageSize` |
| Pixels of a [`VideoImage`](images.md#video) in one direction | The limit of the device. A larger one is not drawn | `Memory` |
| Pixels of a [`PictureImage`](images.md#a-picture-as-an-image) | 16,777,216, and in one direction the limit of the device. A larger one is drawn with fewer | `ImageSize` |

Only **new clip grids** count against the limit for path clips. When `RenderLimitKinds.Shapes` reports missing clips, a second frame can finish if the renderer kept the grids it made. With a small [shape budget](memory.md#choosing-budgets), each frame can omit the same clips and report the same limit. Raise the budget or draw fewer clips instead of retrying until the frame is complete.

The time of a frame has no limit of its own: many shapes over the whole window can keep the GPU busy for seconds, and the system can then take the [device](#when-the-device-is-lost) away. So draw the [pictures of strangers](rendering.md#pictures-of-strangers) with a limit for their work (`Work`).

If the GPU has no memory for an image or a layer, this one is not drawn, and the next frame tries again. The same is true for small glyphs that are new in a frame, if their outlines have too many edges together. The kind is `Memory`. An image that only lacks its [smaller copies](images.md#smaller-copies) is drawn without them, and a [very large one](images.md#very-large-images) from a smaller copy that has a place. Then `ReducedBy` has this kind.
