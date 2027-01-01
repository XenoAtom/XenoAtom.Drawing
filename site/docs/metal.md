---
title: With Metal
---
# With Metal

On a Mac, a `MetalRenderer` draws your picture into a bitmap, a window, or a surface that another library shows.

```csharp
using XenoAtom.Drawing;
using XenoAtom.Drawing.Metal;

var recorder = new PictureRecorder();
recorder.FillEllipse(new RectF64(20, 20, 220, 120), Colors.Coral);

using var renderer = new MetalRenderer();
renderer
    .RenderToBitmap(recorder, new(240, 140), new RenderOptions { Background = Colors.White })
    .Save("metal.png");
```

You need `XenoAtom.Drawing.Metal`, a Mac with Apple silicon, and macOS 26 or later. There is no driver to install. A virtual Mac on such a computer works too, as in many CI services, but it cannot measure GPU times.

| Your program | Take |
| :--- | :--- |
| Runs only on such Macs, uses Metal, or shows its pictures in another library on macOS | `XenoAtom.Drawing.Metal` |
| Has one code for Windows, Linux and all Macs | [`XenoAtom.Drawing.Vulkan`](vulkan.md) |

Both draw the same pictures. A program can have both packages and choose when it starts.

The compiler warns with `CA1416` where code that uses `MetalRenderer` could run on another system:

- **If your program runs only on such Macs,** add `[assembly: SupportedOSPlatform("macos26.0")]` from `System.Runtime.Versioning`.
- **If it runs on other systems too,** ask `OperatingSystem.IsMacOSVersionAtLeast(26)` before you create the renderer. Ask for Apple silicon as well: `RuntimeInformation.ProcessArchitecture == Architecture.Arm64`.

The package brings [Pomme](https://github.com/xoofx/Pomme) for the types of Metal. Each one is only a pointer. If you have an object from another library, wrap its pointer: `new MTLTextureProtocol(pointer)`.

## Draw into a window

Give your view a `CAMetalLayer`, and draw into its textures:

```csharp
layer.SetDevice(renderer.Device);
layer.SetPixelFormat(MTLPixelFormat.MTLPixelFormatBGRA8Unorm_sRGB);
layer.SetDrawableSize(new() { width = 1280, height = 720 }); // in pixels of the screen
var options = new RenderOptions
{
    Background = Colors.White,
    Transform = Matrix3x2F64.CreateScale(scaleOfTheScreen),
};

void ShowFrame()
{
    recorder.Clear();
    DrawFrame(recorder);

    using var pool = new AutoreleasePool();
    var drawable = layer.NextDrawable(); // waits until the display can take a frame
    if (drawable.Handle == 0)
    {
        return; // none was free, try again
    }
    var commands = renderer.CommandQueue.CommandBuffer();
    renderer.Render(commands, drawable.Texture(), recorder, options);
    commands.PresentDrawable(drawable.AsMTLDrawableProtocol);
    commands.Commit();
}
```

- **Take the command buffer from the queue of the renderer.** To use a queue of your own, create the renderer with it: `new MetalRenderer(queue)`.
- **End your encoders before `Render`.** You can add others after it.
- **Commit each command buffer once,** and do not call `enqueue` before `Render`.
- **Put an `AutoreleasePool` around each frame.** Without it, the drawables are not given back in time.
- **Draw the whole window in each frame.** A [redraw history](redraw.md) still tells you when nothing has changed, so that you can skip the frame.

The [Gallery sample](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/samples/Gallery/MetalPresenter.cs) has a complete window with SDL3.

## Formats

The target is a 2D texture with one level and one sample, and `MTLTextureUsageRenderTarget`. The renderer brings its own depth, which uses no memory unless a frame has hundreds of thousands of shapes.

| `MTLPixelFormat` | `BlendSpace` without a conversion |
| :--- | :--- |
| `BGRA8Unorm_sRGB`, `RGBA8Unorm_sRGB`, `RGBA16Float`, `RGBA32Float`, `RG11B10Float` | `Linear` |
| `BGRA8Unorm`, `RGBA8Unorm`, `BGR10A2Unorm`, `RGB10A2Unorm`, `RGBA16Unorm`, `B5G6R5Unorm` | `EncodedSrgb` |

For [wide gamut and HDR](rendering.md#wide-gamut-and-hdr), the color space of the layer and `RenderOptions.Output` must agree:

| Window | Format and color space of the layer | `Output` |
| :--- | :--- | :--- |
| Display P3 | `BGRA8Unorm_sRGB`, `kCGColorSpaceDisplayP3` | `Primaries = ColorPrimaries.DisplayP3` |
| HDR in linear light | `RGBA16Float`, `kCGColorSpaceExtendedLinearSRGB` | `Curve = OutputCurve.Linear`, and the headroom of the `NSScreen` |
| HDR with PQ | `BGR10A2Unorm`, `kCGColorSpaceITUR_2100_PQ` | `ColorPrimaries.Rec2020` and `OutputCurve.Pq` |

For both kinds of HDR, call `layer.SetWantsExtendedDynamicRangeContent(true)`.

## Textures of your program

```csharp
var view = new TextureImage(sceneTexture, BitmapAlpha.Opaque);
recorder.DrawImage(view, new RectF64(0, 0, 640, 360));

// In each frame, in one command buffer
DrawScene(commands, sceneTexture);
renderer.Render(commands, target, recorder, options);
```

The texture needs `MTLTextureUsageShaderRead`. Draw the scene with the queue of the renderer, so that the picture shows it when it is complete. The picture cannot draw into a texture that it reads.

Everything else is as [with Vulkan](vulkan.md#textures-of-your-program): the alpha, the levels, and `UsesExplicitInvalidation` for a scene that can pause.

## Share a surface

An `IOSurface` is memory that several libraries and processes use without a copy. `SurfaceTexture` makes one that you can draw into:

```csharp
using var surface = new SurfaceTexture(renderer.Device, new Size32(1280, 720));

using (new AutoreleasePool())
{
    var commands = renderer.CommandQueue.CommandBuffer();
    renderer.Render(commands, surface.Texture, picture, options);
    commands.Commit();
    commands.WaitUntilCompleted();
}
Show(surface.Surface.Handle); // the IOSurfaceRef, for who shows it

void Show(nint ioSurface)
{
}
```

- **To use a surface that you got,** pass its `IOSurfaceRef` or `CVPixelBufferRef` to the constructor. Its pixel format gives the one of the texture. If it has none, or if you want another one, also pass an `MTLPixelFormat`.
- **To draw it in a picture,** use `new TextureImage(surface.Texture, alpha)`.
- **The others must wait for your commands.** Metal only orders the commands of one queue. Instead of `WaitUntilCompleted`, you can signal an `MTLSharedEvent`.
- **Use two or three surfaces in turns** if you draw again while the last one is still on the screen.

### In Avalonia

Avalonia 12 imports the surface and the event. Get `interop` from `Compositor.TryGetCompositionGpuInterop()`, and `drawingSurface` from `CreateDrawingSurface()`:

<!-- does not compile: it needs the package of Avalonia -->
```csharp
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

// At the end
ObjCRuntime.objc_release(new(sharedEvent.Handle));
```

- **End the pool before the `await`.** The code after it can run on another thread, and a pool belongs to one.
- **If the surface is transparent,** create it with `MTLPixelFormat.MTLPixelFormatBGRA8Unorm`, and draw with `BlendSpace.EncodedSrgb`. Avalonia expects colors that were multiplied by their alpha after encoding.

## Video

A decoder, a camera or a screen capture of macOS gives a `CVPixelBuffer`. A `VideoImage` shows it without a copy:

```csharp
VideoImage? video = null;
var slot = new ImageSlot(new Size32(1920, 1080));
recorder.DrawImage(slot, new RectF64(0, 0, 640, 360));

void ShowFrame(CVBufferRef pixelBuffer)
{
    if (video is not null && video.CanShow(pixelBuffer))
    {
        video.SetPixelBuffer(renderer.Device, pixelBuffer);
        return;
    }
    video = VideoImage.FromPixelBuffer(renderer.Device, pixelBuffer); // the first frame, or another format
    slot.SetContent(video);
}
```

- **The size and the colors** come from the pixel buffer, also for HDR.
- **You can release the pixel buffer at once.** The video keeps it until the GPU has read it. Give a pool with a fixed size three more.
- **Ask the decoder for `420v`, or for `x420` with 10 bits.** Metal cannot read the compressed formats with 10 bits.
- **Frames with red, green and blue** go into a `SurfaceTexture`. Set the `TextureImage.Primaries` to match the capture: sRGB is the default, and `ColorPrimaries.DisplayP3` preserves Display P3 colors.

For an opaque 10-bit Display P3 capture, wrap its `BGR10A2Unorm` texture with both settings. The stored alpha bits can be zero:

```csharp
// sceneTexture is the texture of the capture's SurfaceTexture.
var capture = new TextureImage(sceneTexture, BitmapAlpha.Opaque)
{
    Primaries = ColorPrimaries.DisplayP3,
    IsSrgbEncoded = true,
};
recorder.DrawImage(capture, new RectF64(0, 0, 640, 360));
```

`IsSrgbEncoded` decodes opaque normalized numbers before filtering. Use it only with opaque normalized textures; an `_sRGB` format decodes them already. For transparency, use `PremultipliedEncoded` when the colors were multiplied after encoding. Floats remain linear, as do opaque normalized formats without sRGB when this setting is false.

## A faster start

macOS compiles a shader when a picture first needs it, and keeps it for the next start of your program. Before an animation, let another thread do it:

```csharp
await renderer.PrepareAsync(picture, MTLPixelFormat.MTLPixelFormatBGRA8Unorm_sRGB, options);
```

## When the GPU fails

```csharp
var failureCount = renderer.FailureCount;

// Before each frame of a window
if (renderer.FailureCount != failureCount)
{
    failureCount = renderer.FailureCount;
    history.Invalidate(); // The window needs all of its pixels again
}
```

The GPU works after your code, so no exception says that it could not complete a frame. `FailureCount` grows instead. Draw the whole window again, and the content of each [drawing surface](surfaces.md). A window that waits for events does not ask, so wake it with `AddCompletedHandler` of the command buffer when its status is an error.

If `IsDeviceLost` is true, the renderer throws a `MetalDeviceLostException`. Dispose of it and create a new one with a new queue. Your pictures, bitmaps, fonts and paths still work.
