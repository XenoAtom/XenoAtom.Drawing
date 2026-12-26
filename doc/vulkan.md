# Drawing with the GPU

`XenoAtom.Drawing.Vulkan` draws a `Picture` with Vulkan. [XenoAtom.Graphics](https://github.com/XenoAtom/XenoAtom.Graphics) gives the device, the window and the command buffers, and a `VulkanRenderer` records the commands for the picture. See [Drawing](drawing.md) for how to make one.

```csharp
using var manager = GraphicsManager.Create();
using var device = manager.GetBestAdapter().CreateDevice();
using var swapchain = device.CreateSwapchain(new SwapchainDescription(source, 1280, 720, PixelFormat.R32_Float, true) { ColorSrgb = true });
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

`Render` takes a finished `Picture`, or a recorder for a frame that nobody needs later. `RenderOptions.Background` replaces what is in the framebuffer: a color for a window, or `default(Color)` for one with transparency. Without it, the picture is drawn over what is there. By default, a unit of the picture is a pixel; `RenderOptions.Transform` changes that. All renderers have the same `RenderOptions`, so they are in `XenoAtom.Drawing`.

`Render` sets the framebuffer itself, so nothing has to be called between `Begin` and `Render`.

## What it needs

A device with Vulkan 1.3 is needed. Nothing else is, but [XenoAtom.Graphics](https://github.com/XenoAtom/XenoAtom.Graphics) says which optional features it turns on, and the renderer is faster with `StorageImageExtendedFormats`, which almost every device has. With `GraphicsDeviceOptions.PreferStandardClipSpaceYDirection`, a picture looks the same.

On Windows and Linux, the driver of the GPU has Vulkan. macOS has no Vulkan of its own: install the [Vulkan SDK](https://vulkan.lunarg.com/), whose driver KosmicKrisp translates Vulkan to Metal. Its script sets the variables `VULKAN_SDK`, which says where Vulkan is, and `VK_DRIVER_FILES`, which chooses the driver:

```sh
source ~/VulkanSDK/<version>/setup-env.sh
dotnet run
```

A window cannot be drawn to on macOS yet, but files and textures can.

## A picture in a file

`RenderToBitmap` draws a picture into a [`Bitmap`](images.md), which can be saved:

```csharp
using var manager = GraphicsManager.Create();
using var device = manager.GetBestAdapter().CreateDevice();
using var renderer = new VulkanRenderer(device);

var twice = new RenderOptions { Background = Colors.White, Transform = Matrix3x2F64.CreateScale(2) };
renderer.RenderToBitmap(picture, 1280, 720, twice).Save("picture.png");
```

Without a `Background`, the file is transparent where the picture draws nothing. Each call creates a texture and waits for the GPU, so this is for files and tests, and not for frames. `ToBitmap` of a picture or a recorder does the same without a GPU. It does not draw everything yet: for a layer or a backdrop with a blur, it throws a `NotImplementedException`.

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

A texture with another format needs the `BitmapFormat` with the same pixels:

| `PixelFormat` of the texture | `BitmapFormat` | `BitmapAlpha` |
| :--- | :--- | :--- |
| `R8_G8_B8_A8_UNorm_SRgb` | `Rgba8Srgb` | `Opaque`, or `PremultipliedLinear` |
| `B8_G8_R8_A8_UNorm_SRgb` | `Bgra8Srgb` | `Opaque`, or `PremultipliedLinear` |
| `R16_G16_B16_A16_Float` | `RgbaF16Linear` | `Opaque`, or `PremultipliedLinear` |
| `R8_G8_B8_A8_UNorm` | `Rgba8Srgb` | `Opaque` |
| `B8_G8_R8_A8_UNorm` | `Bgra8Srgb` | `Opaque` |
| `R10_G10_B10_A2_UNorm` | `Rgb10Srgb` | `Opaque` |

The bitmap is `Opaque` if the `Background` is. A transparent picture needs one of the first three formats: in the others, its colors are multiplied by their alpha after they were encoded for sRGB, and a `Bitmap` has them multiplied before.

## Four things that make it fast

1. **A depth target.** The example asks the swapchain for one with `PixelFormat.R32_Float`. The picture is the same without it, but with it the GPU skips everything that lies below an opaque shape. That can halve its time or better. The renderer clears it and nobody else needs its content.
2. **A color target with sRGB.** The example asks for it with `ColorSrgb`. See [the formats](#colors-and-formats) for what happens otherwise.
3. **A `Background` in the options,** and not a rectangle as the first shape. The GPU clears the target with it, so it need not load the old pixels, and the color costs nothing for each pixel. If the picture has [layers](#layers), `ClearColorTarget` before `Render` would need a pass of its own.
4. **Objects that stay.** Keep the renderer, and keep each `GeometryPath`, `Bitmap` and `GlyphRun` that you draw again. See below.

## What stays on the GPU

This part says what makes the next frame fast. [Memory](memory.md) has a table with all limits.

The renderer cuts each path and each stroke into tiles of 16 × 16 pixels, and keeps them on the GPU. If a later frame draws the same `GeometryPath` object, it finds them, as long as only this has changed:

- the color, the clip, and what is drawn before and after it,
- the place, **by whole pixels**. A list that scrolls by 7 pixels needs nothing new. If it scrolls by 7.3 pixels, all its paths are cut again, so round the scroll position to pixels of the screen.

Another scale, another rotation, another stroke, or another path object with the same points gives new tiles.

Glyphs are kept once for all texts. They are found again by the `GlyphSource` object, the number of the glyph, its size on the screen and its place within a pixel. The renderer does not keep a font alive. There are two kinds:

- **Small glyphs** are images: up to 64 pixels for the size of the font, in a text that is upright or turned by quarters. Their places are rounded, to quarters of a pixel along the line and to whole pixels across it. So a letter has four images at most for each size, orientation, fit and subpixel order, and all lines of a text look the same. If a text scrolls by parts of a pixel, its lines jump by a pixel, each at another moment. This is one more reason to round the scroll position.
- **Larger glyphs, and the ones of a text with another rotation,** have tiles like a path, at their exact place.

**Glyphs with colors of their own,** such as emoji, are recorded as a `Picture` the first time, and drawn like one: a bitmap as an image, and outlines as paths with a color or a gradient. An outline in another one is a clip, and a group with a [blend mode](layers.md#blend-modes) or inside of an outline is a [layer](#layers). Small ones have their places rounded like the letters beside them. A transparent text makes each of them transparent as a whole, in a [layer](#layers) if it has several parts. Nothing is recorded again for another opacity, so a text with emoji can fade. Their gradients change in linear light in every frame, and their parts are blended like all other shapes, also with `BlendSpace.EncodedSrgb`. [Parts in the color of the text](glyphs.md#paintings) have one color, also if a gradient paints the text.

When the same `GlyphRun` object comes back, the renderer can keep the list of its images and copy it on later frames, also after a move by whole pixels. This is for runs of up to 1,024 glyphs whose images all fit in the atlas.

It does not matter whether the frame is recorded again or the same picture is drawn twice, or in which picture a path is. Rectangles, rounded rectangles, ellipses and lines have no tiles: the GPU computes them from a formula, also when they change in each frame.

The coverage of a tile that comes back is kept too, in a texture of 1 to 16 MB, with the images of the small glyphs. If a glyph does not fit, or the device cannot write the atlas, the renderer draws it with tiles at the same rounded place, in grayscale. For LCD text, the texture grows before the frame is recorded, so its letters are only gray if even the largest one is full. What no frame has drawn for some time is forgotten. If the tiles of a frame need more than 64 MB, only the ones of the last frame are kept.

If a frame has many new paths, threads of the thread pool help to cut them.

In the memory of the processor, the renderer keeps lists with the shapes of a frame and with the tiles. They have the size that the largest frame has needed until `Dispose`. Each of them can get as large as the largest [buffer](#limits), but few frames need more than some megabytes: in all of them together, a shape takes a few hundred bytes, and a tile about 50.

A clip by a path has tiles of its own, which stay in the same way. What is drawn in it is compared with them before it goes to the GPU: what is outside costs nothing there, and what is completely inside costs as much as without the clip.

**Images.** The first frame with a `Bitmap` copies its pixels to the GPU, which converts them and makes the smaller copies for `LinearMipmap`. This takes 1.4 ms for 1,024 icons of 64 × 64 pixels, and about 10 ms for a photo of 4096 × 4096, on an Apple M4 Pro. Later frames find the image if the `Bitmap` object is the same, whatever else has changed. Of a `WritableBitmap`, only the area that has changed is copied.

- Images with up to 256 pixels in each direction share textures, and larger ones have a texture each. One draw call can have many textures, so a frame with many different images still needs very few.
- The textures have up to 256 MB. Beyond that, the images that nobody has drawn for the longest time leave, but never those of the frame.
- The renderer does not keep a bitmap alive. When a program lets go of one, its place on the GPU becomes free some time later.

**Pipelines.** The first frame for a new format of the target creates the pipelines that it needs. In a new process, this frame takes about 60 ms on an Apple M4 Pro, and about 115 ms if it has an image. [The pipelines of an earlier run](#a-faster-start) save nearly all of it. Then a thread of the thread pool creates the pipelines that can draw everything. So the first gradient, image or clip by a path does not stop an animation: its frame uses these, and the same thread creates the faster ones for the frames after it. It also creates the ones for large transparent areas, such as a layer or a dimmed window. With them, a rectangle of whole pixels that is at least as large as 512 × 512 takes about a third less time with one color, 11 to 29 % less with a gradient, and 34 to 47 % less with an image. Shadows always use the ones that can draw everything, so that one shadow does not make all other shapes slower. No other pipelines are created, and `Dispose` waits for the one that is being created, but begins no more. The first layer and the first use of a blend mode have pipelines of their own, and their frame creates them.

## Drawing only what has changed

With `RenderOptions.Area`, a frame only draws some rectangles of its target: a caret that blinks, or a row of a list below the mouse. The pixels in them are those of a complete frame, and all others stay as they are. Only a path that is new can differ by [one step in single pixels](#the-quality-of-the-edges), as in any frame. A [`RedrawHistory`](drawing.md#what-has-changed) finds the rectangles:

```csharp
var history = new RedrawHistory();
var needsResize = false; // Set it when the window gets another size

// When the window needs its pixels again, as WM_PAINT of Windows says
void OnPaint() => history.Invalidate();

// For each frame
void ShowFrame(uint width, uint height)
{
    if (needsResize)
    {
        swapchain.Resize(width, height);
        history.Invalidate();
    }

    recorder.Clear();
    DrawFrame(recorder);
    var options = new RenderOptions { Background = Colors.White };
    history.Update(recorder, options);
    var size = new Size32((int)swapchain.Width, (int)swapchain.Height);
    if (!history.HasChanges(size)) // The window already shows this
    {
        return;
    }

    var status = swapchain.Acquire();
    if (status is SwapchainStatus.Success or SwapchainStatus.Suboptimal)
    {
        var area = history.GetArea(size, swapchain.ImageAge); // What this image lacks: it can have an older frame
        commands.Begin();
        renderer.Render(commands, swapchain.Framebuffer, recorder, options with { Area = area });
        commands.End();
        device.Submit(commands, swapchain);
        status = swapchain.Present();
        if (status is SwapchainStatus.Success or SwapchainStatus.Suboptimal)
        {
            history.EndFrame();
        }
    }
    needsResize = status != SwapchainStatus.Success;
}
```

- **The picture is the one of the whole window,** in every frame. The renderer leaves out what does not touch the area.
- **The history does not see that a window has lost its pixels.** Call `Invalidate` after a `Resize`, for a new swapchain, and when the system wants the pixels again. Otherwise the frame is left out, and the window stays wrong until something in the picture changes. The sample `Gallery` has [a loop](../samples/Gallery/PagePresenter.cs) that also replaces a swapchain whose surface is lost.
- **A frame that is left out does not wait for the display,** as `Acquire` and `Present` do. If nothing moves, sleep until the next message of the window or the next tick of a timer.
- **The target must still have an earlier frame.** Do not clear it. If the content of an image is undefined, its `ImageAge` is 0, and the area is everything. A texture of the application always has the last frame, so its age is 1.
- **An area needs a `Background`.** Without it, the picture would be drawn over its own old pixels, so `Render` throws an `ArgumentException`. The background can be transparent. A new bitmap, as `RenderToBitmap` and `ToBitmap` create it, is transparent outside of the area, and needs no `Background` for it.
- An empty area records nothing. What is outside of the target does not count.
- A [backdrop](effects.md#frosted-glass) with a blur reads the pixels around it. Where the area touches one, the renderer draws all that this backdrop reads again, which takes longer. The target still only changes in the area. A [seamless layer](layers.md) that has a blend mode or a backdrop in it is drawn completely too.
- An area needs no additional memory, and a complete frame after it is as fast as one after another complete frame.

**What it saves,** in time of the GPU for a window of 3072 × 2048 pixels on an Apple M4 Pro:

| What has changed | Complete frame | Only the area |
| :--- | ---: | ---: |
| A caret in an editor | 0.24 ms | 0.12 ms |
| A row of a list | 0.33 ms | 0.13 ms |
| A card of a dashboard | 0.36 ms | 0.13 ms |
| Half of the window | 0.24 ms | 0.22 ms |

It saves the most if a box around all rectangles has at most a quarter of the pixels. With more, it depends on the picture. For half of the window, a page of controls took 0.30 ms instead of 0.47 ms. A page of text took about as long as a complete frame, and so did a page with [frosted glass](effects.md#frosted-glass), whose blur is drawn again.

So a program can pass the area in every frame, however large it is. Compared with a complete frame, the most that we measured was 0.02 ms more for the GPU, with 90 % of the page of text, and 0.04 ms more for the CPU. The comparison of two pictures takes less than 0.01 ms.

## Layers

A [layer](layers.md) is drawn into a texture with 16-bit floats, and this is then drawn like an image. The renderer sorts the work of a frame, so that it changes the target as rarely as possible: all layers that are equally deep in each other share a texture and are drawn together. A frame with a thousand small layers changes the target once more than one without.

- A texture needs 8 bytes for each pixel, and all textures of one size share a depth with 4 bytes. It can be used again in the same frame, and stays for the next ones. After 120 calls of `Render` that did not need it, it is freed.
- Only what a clip around the layer shows needs pixels, and nothing outside of the target does.
- A [seamless layer](layers.md#shapes-that-share-an-edge) has a texture like any other one, without samples. The processor sorts its shapes into lists, one for each square of 16 × 16 pixels, and the shader goes through the list of a pixel from the front to the back. As long as nothing in the frame changes, the lists stay, and they are freed as the textures are. With an [area](#drawing-only-what-has-changed), they only have the shapes in it.
- Paths and small glyphs in a layer stay on the GPU as all others do, also if the layer moves by whole pixels or its opacity changes.

**[Blend modes](layers.md#blend-modes)** have a price that depends on the mode:

- **A picture that has one outside of any layer** is drawn into a texture of the size of the target first, with 16-bit floats, and has no LCD text. Put a layer with an opacity of 1 around the part that needs the mode, and the rest of the picture is drawn as before.
- **The modes up to `Screen`, and `Exclusion`, are mixed by the GPU itself**, and cost as much as a layer without a mode. If the device cannot mix with two colors of a shader, `Clear`, `Source`, `SourceIn`, `SourceOut`, `DestinationIn`, `DestinationAtop` and `Multiply` belong to the others.
- **The others read what is below them.** The GPU cannot do this while it draws, so the target is interrupted, and the pixels of the layer are copied. Layers beside each other share one interruption, and layers on top of each other need one each. If nothing was drawn below them yet, they need none.
- In a seamless layer, each mode interrupts it.

**[Blur and colors](effects.md#blur)** are more layers, one around the other:

- **A matrix or a color alone** costs as much as a layer without them.
- **A small blur is two layers more**, one for each direction. A large one works with copies of half the size, a quarter and so on, which are a layer each. All blurs of a frame that are as large as each other share the changes of the target, and each step counts as one of the 64 layers that can be in each other.
- **What is outside of the target, or of a clip, also reaches in**, so it needs pixels. If a blur is so large that this would be more than twice the target, its content is drawn with fewer pixels.
- **An animation of the blur has no jumps**, also where the number of copies changes.
- **A [backdrop](effects.md#frosted-glass)** has the same steps, and reads what is below it as a blend mode does: the picture, or the layer around it, is drawn into a texture first and interrupted. Backdrops beside each other share the interruption and their steps. One that sees another one needs its own.

## Recordings

`Render` records the picture and does not submit it. Only the tiles and the images that it prepares go to the GPU at once, with commands of its own. When the command buffer is submitted does not matter: at once, some frames later, more than once, or never. The renderer writes to no place that a recording still reads. A command buffer that is kept keeps the memory that it reads, so reset or dispose it when nobody needs it any more. A renderer can be disposed while the GPU still draws its commands.

One thread at a time can use a renderer. Afterwards, the command buffer still has the framebuffer, with the viewport, the scissor and the render area of all its pixels, but other pipelines and resources.

## Textures of the application

A `TextureImage` is a texture of the application as an image, for a 3D view, a video, or a picture that was drawn into a texture. It works everywhere where a `Bitmap` does:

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
- **The colors**: a format with sRGB is decoded, and all others have linear light. If an 8-bit texture has encoded numbers but no format with sRGB, create it with `TextureUsage.MutableFormat` and give a `TextureView` with this format.
- **The alpha** is `Opaque` or `PremultipliedLinear`. With `Opaque`, nothing looks at the alpha of the texture, which can be anything, as in many 3D scenes. The second is what a renderer draws into a transparent texture whose format has sRGB or floats. Another program has often [multiplied the colors after they were encoded](images.md#pixels-of-other-libraries): convert them before, because neither value is right for them.
- **Smaller copies** for `LinearMipmap` are the levels of the texture or view. With one level, it looks as with `Linear`. With several, write every level before drawing and update them after each change. For a format that supports it, create the texture with `TextureUsage.GenerateMipmaps` and call `CommandBuffer.GenerateMipmaps` to do this.
- **The texture belongs to the application.** Keep it as long as pictures with it are drawn, then dispose it. Recordings that need it keep it alive, and a renderer that has drawn it with `Opaque` can keep its memory until the renderer draws its next frame or is disposed. The `TextureImage` itself needs no disposal.

A renderer that cannot read the texture, because it has another device or because the texture is disposed, draws the bitmap in `Fallback`, stretched to the size of the texture. Without one, `Render` throws a `NotSupportedException` or an `ObjectDisposedException` before it records anything. A picture cannot show the texture into which it is drawn: this throws an `ArgumentException`.

The texture is 2D and has `TextureUsage.Sampled` and one sample per pixel. Its format has red, green and blue: 8 bits, `R10_G10_B10_A2_UNorm`, `R5_G6_B5_UNorm`, `R16_G16_B16_A16_Float`, `R11_G11_B10_Float`, or compressed with BC1, BC2, BC3 or BC7.

## A faster start

On an Apple M4 Pro, a program that draws a card with a gradient, a shadow and text needs about 270 ms until its first frame. 91 ms of it are for two pipelines. With the pipelines of an earlier run, this takes about 5 ms. So save them at the end, and give them to the device at the next start:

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
- **The very first start of a new program is the slowest one.** The system and the driver have never seen its shaders, and there is no file yet. It took 2.5 to 3 seconds here, and only once.

## When the device is lost

A GPU can be reset by its driver, get a new driver, or be unplugged. Then `Submit`, `Present`, a wait for the GPU, or `Render` throws a `GraphicsDeviceLostException`, and so does every later frame. Nothing repairs this device. Dispose it with everything that was created from it, the renderer too, and begin again with a new one:

```csharp
while (!DrawFrames())
{
    // The device was lost. The next round has a new one.
}

static bool DrawFrames()
{
    using var manager = GraphicsManager.Create(); // A new one too: the list of GPUs can have changed
    using var device = manager.GetBestAdapter().CreateDevice();
    using var renderer = new VulkanRenderer(device);
    try
    {
        // Create the swapchain, and draw until the window is closed
        return true;
    }
    catch (GraphicsDeviceLostException)
    {
        return false;
    }
}
```

- **Pictures, paths, glyphs, gradients and bitmaps stay.** They belong to no device, so the new renderer draws the same ones. Its first frame takes longer, because it copies the images again and cuts the paths again.
- **A [`TextureImage`](#textures-of-the-application) goes with the device of its texture.** Create both again, and record the pictures that show it again.
- **A `RedrawHistory` does not know about it.** Call its `Invalidate`, because the images of the new swapchain are empty.
- `Dispose` works as always, in the usual order: the device last.

## Colors and formats

Transparent colors and the edges of shapes are mixed in **linear light**, because it is accurate: half of white over black gives half of the light, `#bcbcbc`. Browsers and most programs mix the numbers of sRGB instead, which gives `#808080`. For content that must look as there, take `new RenderOptions { BlendSpace = BlendSpace.EncodedSrgb }`. An image is scaled in linear light in both cases, and a gradient has its own [`Interpolation`](paints.md#how-colors-are-mixed). Thin dark lines on a white ground look lighter in linear light, and bright ones on a dark ground stronger.

**Text** would have the same fault, so the renderer corrects the weight of glyphs. Black text on white and white text on black then look as in a browser. The renderer does not know what is below a text, and assumes the opposite of its color. For a text in a middle gray, that can be either, and nothing changes. `TextWeightCorrection` of the `RenderOptions` goes from 1, the default, to 0 for none. Only glyphs are corrected: a text that you convert to paths is thinner or bolder.

| `TextWeightCorrection` | Black on white, and white on black |
| :--- | :--- |
| 1, the default | ![Both have the same weight](img/text-weight-1.png) |
| 0 | ![Black text is thin, and white text is bold](img/text-weight-0.png) |

**Small text.** At 12 pixels, an x of most fonts is between 6 and 7 pixels high, so its top edge would be gray and blurred. In upright text of 4 to 20 pixels, the renderer moves the heights of x and H to whole pixels, by 0.6 pixels at most. From 8 to 14 pixels they are whole. Toward both ends the change gets smaller, so that a text that grows does not jump there. The letters stand on whole pixels too, but their widths and places along the line stay as they are, so no line gets longer. Glyphs without these heights do not change, such as Chinese, Arabic or Devanagari ones. With `new RenderOptions { IsSmallTextFitted = false }`, all outlines are exact. Use it while the size of a small text is animated, because the heights change by whole pixels.

| Text with 12 pixels | Each pixel six times as large |
| :--- | :--- |
| As it is by default | ![The tops of small letters are sharp](img/text-small-fitted.png) |
| `IsSmallTextFitted = false` | ![The tops of small letters are gray](img/text-small-exact.png) |
| `SubpixelOrder = SubpixelOrder.Rgb` | ![The sides of the letters have colors](img/text-small-lcd.png) |

**LCD text.** Each pixel of most screens has a red, a green and a blue part side by side. With `SubpixelOrder.Rgb` or `Bgr` in the `RenderOptions`, small text uses them, so it is sharper on a screen with few pixels, at the price of slightly colored edges. The default is gray text, because only the program knows its screen. Choose an order if both is true:

- Everything below the text is opaque. With an opaque `Background`, a window is.
- The framebuffer goes to the screen as it is: not a texture that is drawn again at another size, or moved by parts of a pixel.

Text is gray if its baseline is not horizontal, if it is slanted or larger than 64 pixels, or if the device has no `GraphicsFeatures.DualSourceBlend`. It is also gray when drawn into a working target first, for [conversion](#colors-and-formats) or with `IsPrecise` on a non-float target. A letter that a clip cuts in the middle of a pixel is gray too.

| Format of the target | What it gets | Linear light | Numbers of sRGB |
| :--- | :--- | :--- | :--- |
| `R8_G8_B8_A8_UNorm_SRgb`, `B8_G8_R8_A8_UNorm_SRgb` | sRGB | **direct** | converted |
| `R8_G8_B8_A8_UNorm`, `B8_G8_R8_A8_UNorm`, `R10_G10_B10_A2_UNorm`, `R16_G16_B16_A16_UNorm`, `R5_G6_B5_UNorm` | sRGB | converted | **direct** |
| `R16_G16_B16_A16_Float`, `R32_G32_B32_A32_Float`, `R11_G11_B10_Float` | linear light | **direct** | converted |

*Converted* means that the GPU cannot mix like this in the target. Then the picture is drawn into a target of the renderer with 16-bit floats, and converted once at its end. This needs 12 bytes for each pixel, and for 3072 × 2048 pixels 0.15 to 0.3 ms on an Apple M4 Pro. The renderer frees such a target when 120 calls of `Render` in a row did not use it, as after a window was closed or got another size. The picture is mixed with a `Background` in the way that the options say. Without one, the finished picture is mixed with what was there before in the numbers that the target has: for one without sRGB, in the numbers of sRGB.

A texture of your own can have an sRGB view: create it with `TextureUsage.MutableFormat`, and set `Format` in the `FramebufferAttachmentDescription`.

**What 8 bits cost.** A target with 8 bits rounds after each draw. This cannot be seen with some layers, but it can with many that are almost transparent: 32 black layers with an opacity of 1/255 over white change nothing at all, where 241 is right. Some GPUs also round the alpha to 8 bits before they mix, which Vulkan allows: on an RTX 4070, very dark colors were up to 4 steps off. `new RenderOptions { IsPrecise = true }` takes the way through 16-bit floats for every target, and gives 240 or 241. Gradients have a [pattern against bands](paints.md#no-bands).

**What a transparent target gets.** Its colors are multiplied by their alpha. With 8 bits, a color can be one step larger than its alpha for each gradient or shadow in this pixel, because the pattern against bands changes the color and not the alpha. In an sRGB format, any color can be larger, because its steps are not those of the alpha. So limit the result to 1 after you divide a color by its alpha.

Colors outside of sRGB, such as the ones of Display P3, stay as they are in a target with floats. Other targets get the nearest color that they have: each number is clipped to the range from 0 to 1 before it is mixed.

## The quality of the edges

An edge has 256 levels, not the 5 of a target with 4 samples per pixel. The coverage of a pixel is the area of the shape in it. For a path it is rounded to 8 bits, whether it comes from the edges or from the atlas, so a picture that does not change keeps its pixels. One small change is possible: when a path is drawn for the first time, another shader computes its edges than for the next frames, and a GPU can round differently in the two. Then single pixels on these edges differ by one step of 8 bits. These are the exceptions from the exact area:

- Curves become short lines, a tenth of a pixel away from them at most. So a pixel on a curve can have a coverage that is wrong by up to about 0.1. The lines of glyphs are finer: a twentieth of a pixel for text up to 64 pixels, and from there it grows with the size to the tenth at 128 pixels.
- Where contours of a path overlap **within** one pixel, 16 samples decide. Their mean error is 0.025.
- Formula shapes: circles with a radius of 5 pixels or more are within 0.01, and turned rectangles within 0.03. Circles with a radius of 1 pixel are within 0.08, and round ends of lines thinner than half a pixel within 0.14.
- Where the edge of a shape and the edge of a clip meet in one pixel, 16 samples say how much of the one is in the other. Their mean error is 0.02, and the largest 0.13. A clip that is a straight rectangle is exact, and so is a shape in a clip with the same path and matrix.

Two shapes that share an edge are blended one after the other, as in every renderer that does not keep samples: a little of the background shines through between them. Draw one shape a little below the other, put both into one path, or into a [seamless layer](layers.md#shapes-that-share-an-edge).

## Limits

Shapes and numbers never make `Render` throw. An image that is not there can: a [texture of the application](#textures-of-the-application), or a [`WritableBitmap`](images.md#pictures-with-a-writablebitmap) with new pixels that the same thread still reads or writes. An exception of a `GlyphSource` of your own reaches the caller too. [What draws nothing](drawing.md#what-draws-nothing) is the same for all renderers. This one has some limits of its own:

- What does not fit into the largest buffer that a shader of the device can read is not drawn, and the rest of the picture is. Each device has at least 128 MB, which is enough for 4 million shapes or 8 million tiles in a frame.
- A picture can draw another one many times, and that one too, so a small file can stand for billions of shapes. A frame stops after as many commands as there can be shapes in it, at most 16 million. Each glyph counts as one, and the ones that nobody sees count too, except the glyphs of a run that is completely outside.
- What is in more than 64 clips that are not straight rectangles is not drawn, because each pixel would have to look at all of them. A clip does not count if it is completely inside of the ones around it, and neither do the ones that hide nothing. Straight rectangles have no limit.
- A clip by a path needs 8 bytes for each square of 16 × 16 pixels in its bounds, also for the empty ones. If all new ones of a frame need more than 32 MB, what is in the last ones is not drawn in this frame.
- Layers can be 64 deep in each other, and all layers of a frame can have 64 times the pixels of the target. What is deeper or beyond that is not drawn. A layer as large as a 4K target (3840 × 2160) needs 66 MB, and all layers of that size share a depth with 33 MB. The inner layers of a seamless layer are all in memory at the same time, those of other layers are not. So give inner layers only the size that they need.
- The lists of all seamless layers in a frame have at most 4,194,304 entries, which are 32 MB. A shape has one for each square of 16 × 16 pixels that it touches, and a large one has one for each 256 × 256 pixels. A layer whose lists do not fit is drawn like any other one, so with seams, and after 4 of these, so are the ones after them. There can also be a seam between shapes with images, if a layer has more images than the device can give to one draw call.
- Blend modes can interrupt a frame 256 times after each other. In layers beside each other, they do so together, and hundreds of them count as one. What needs one more is not drawn.
- A frame has at most as many gradients, shadows, images and layers as fit into that buffer, which is 2 million with 128 MB. An image in nine parts counts as ten. At most 524,288 of them can be shadows. The frame ends with the last one that fits.
- A bitmap that exceeds the smaller of the device limit and 65,535 pixels in either direction is drawn from a smaller copy, with a half, a quarter or less of its size. Each device has at least 4096 pixels in each direction, and most have 16,384. The copy is made before a source rectangle is chosen, so a pixel at its edge can already contain colors from outside it.
- An image is not drawn if the GPU has no memory for it, and neither is a layer or what needs a copy of the pixels below it. The rest of the frame is there, and the next frame tries again.
- A frame with more than 65,534 shapes and a depth of 16 bits, or with more than 8 million shapes and another depth, is drawn without the help of the depth.

A [part of a frame](#drawing-only-what-has-changed) can stay below a limit that the complete frame exceeds: the 256 interruptions, or the 4,194,304 entries in the lists of seamless layers. Then it shows what the complete frame leaves out, or has no seams where that one has them.

A framebuffer has one color target with one sample per pixel. Others throw an `ArgumentException`.
