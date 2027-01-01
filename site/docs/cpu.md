---
title: Without a GPU
---
# Without a GPU

With `XenoAtom.Drawing` alone you can draw a picture into a file, even on a server without a display.

```csharp
picture.ToBitmap(new(640, 360)).Save("picture.png");
```

You can also draw straight from a `PictureRecorder`. Here the file has twice as many pixels in each direction and a white background.

```csharp
var twice = new RenderOptions
{
    Background = Colors.White,
    Transform = Matrix3x2F64.CreateScale(2),
};
recorder.ToBitmap(new(1280, 720), twice).Save("large.png");
```

Without a background, the PNG is transparent where you drew nothing. See [Image files](image-files.md) for other formats and for writing to a stream.

![A music player drawn without a GPU, with paper lanterns over a lake and a list of songs on glass](../img/gallery/music-player.png)

## Many frames

```csharp
var renderer = new BitmapRenderer();
var target = new WritableBitmap(
    new Size32(1280, 720),
    BitmapFormat.Rgba8Srgb,
    BitmapAlpha.Opaque);
var recorder = new PictureRecorder();
var options = new RenderOptions { Background = Colors.White };

// For each frame
recorder.Clear();
DrawFrame(recorder);
RenderResult result = renderer.Render(target, recorder, options);
```

Keep the renderer, the target and the recorder. They can draw the next frame without allocating memory. A `BitmapRenderer` has nothing to dispose.

- **With a background**, you can skip clearing the bitmap. The renderer writes every pixel, even for an empty picture.
- **Without one**, each frame adds to what you drew before.
- **With an [area](redraw.md)** and a background, you can keep most of the frame and draw only what changed.

To read the pixels, use `target.LockRead()`. Release the lock before the next frame. To keep a frame while you draw another, take a copy with `target.Snapshot()`. To write it into a file, call `target.Save("frame.png")`.

## Pixels of your own

```csharp
var buffer = new BitmapSpan(
    size,
    BitmapFormat.Bgra8Srgb,
    BitmapAlpha.PremultipliedEncoded,
    pixels);
var renderer = new BitmapRenderer();
renderer.Render(buffer, picture, new RenderOptions { Background = Colors.Transparent });
```

A `BitmapSpan` lets you draw into memory you already have, such as the pixels of a transparent window. Match the format and alpha to the window. If rows have padding, pass the row stride in bytes as the last argument.

## Reading writable bitmaps directly

```csharp
var renderer = new BitmapRenderer { ReadsWritableBitmapsDirectly = true };
renderer.Render(target, picture, new RenderOptions { Background = Colors.Black });
```

By default, `BitmapRenderer` copies each `WritableBitmap` in a picture before drawing and keeps that copy between frames. Turn on `ReadsWritableBitmapsDirectly` when you already keep large bitmaps in memory and composite them at full size without paying for a second copy of their pixels.

- **Use it** when drawing large off-screen `WritableBitmap` buffers at 1:1 into a display or target buffer and other threads can wait until the frame finishes.
- **Do not use it** when background threads write to or read from the bitmaps concurrently and cannot wait for a full frame, when frames take long to draw, or when another thread locks several `WritableBitmap` instances at once.
- **Locking and deadlocks.** A `WritableBitmap` lock is exclusive, so both writers and other readers (`LockRead`, `Snapshot`, other renderers) on other threads wait until the frame ends. Referenced bitmaps (and a `WritableBitmap` target) are locked in a fixed global order so concurrent renderers never deadlock with each other. Callbacks invoked during rendering (such as a custom `GlyphSource`) must not lock any `WritableBitmap` used by the frame. If a picture draws into a `WritableBitmap` that it also shows, that target bitmap is still copied.
- **Reduced levels are lazy.** Drawing at full size keeps zero cached image bytes. Drawing smaller allocates only the needed reduced levels, which `RenderStatistics.ImageCache` reports.
- **`VulkanRenderer` and `MetalRenderer`** always upload bitmaps to their own GPU textures and do not have this option.

## Threads and servers

```csharp
var renderer = new BitmapRenderer { MaxThreads = 1 };
```

By default, the thread that calls `Render` draws the picture. For larger jobs, threads from the thread pool help it. `MaxThreads` includes the calling thread. Changing it gives you exactly the same pixels.

On a server with many requests at once, try one thread per picture. Give each worker a renderer and a target of its own. Only one thread at a time can call a renderer. All workers can share a finished `Picture`.

If you get the picture from somebody else, [limit its work](rendering.md#pictures-you-do-not-trust) and check the [result](rendering.md#when-something-is-missing) before you send the file.

## Cancel a frame

```csharp
var renderer = new BitmapRenderer();
using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
stop.CancelAfter(TimeSpan.FromSeconds(2));
try
{
    renderer.Render(
        target,
        picture,
        new RenderOptions { Background = Colors.White },
        stop.Token);
}
catch (OperationCanceledException error) when (error.CancellationToken == stop.Token)
{
    return; // discard this frame
}
```

Pass the token after the options. Here either the caller or a timer can stop the frame. The renderer checks during preparation and drawing. Code you supply, such as a glyph source, can still run to the end.

Once you catch the exception, all workers have stopped writing. You can use the renderer again. The target can have both old and new pixels.

- Skip `EndFrame` if you use a [redraw history](redraw.md).
- Draw the area again with its background. If you had none, restore the original pixels first.
- With `ContinuesTarget`, discard the canvas.

## Pictures you also draw on the GPU

The [options](rendering.md) are the same. Give a [`TextureImage`](vulkan.md#textures-of-your-program) a `Fallback` bitmap so both renderers can draw it.

When you compare the results in a test, allow for rounding. A `BitmapRenderer` mixes colors in floats and rounds at the end. On the GPU, an 8-bit target can round after each shape.
