# Fast without a GPU

`BitmapRenderer` uses SIMD and several threads. Keep it, the target and the recorder.

| Do | Why |
| :--- | :--- |
| `BitmapAlpha.Opaque` for the target and for images without transparency | No blending for most pixels |
| Draw images at their own size, on whole pixels, in the format of the target | They are copied |
| Put text over one color | The finished colors of the letters are looked up |
| Draw only the changes with a `RedrawHistory` | The cost goes with the pixels |
| Keep a bitmap that is drawn small | It keeps its smaller copies |
| Match the format of the window, usually `Bgra8Srgb` | No conversion afterwards |
| `BlurQuality.Fast` for large blurs | Several times faster |

Expensive without a GPU: full screen blurs, many nested layers, noise and light filters, `BlendSpace` on many small layers.

## Threads

```csharp
var renderer = new BitmapRenderer { MaxThreads = 1 };
```

- By default, threads of the pool help with large pictures. `MaxThreads` counts the calling one. The pixels are the same for any number.
- **A server with many requests:** one renderer, target and recorder per worker, with `MaxThreads = 1`. Then requests do not fight for threads.
- **One large picture:** leave the default.
- A renderer works for one thread at a time. A finished `Picture` can be drawn by all.

A pool for a web server:

```csharp
var renderers = new System.Collections.Concurrent.ConcurrentBag<BitmapRenderer>();

byte[] RenderPng(Picture page, Size32 pixels, CancellationToken stop)
{
    if (!renderers.TryTake(out BitmapRenderer? worker))
    {
        worker = new BitmapRenderer(new CacheBudgets { Images = 32L << 20 }) { MaxThreads = 1 };
    }
    try
    {
        var bitmap = new WritableBitmap(pixels, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        worker.Render(bitmap, page, new RenderOptions { Background = Colors.White }, stop);
        return bitmap.Snapshot().Encode(PngEncodeOptions.Default, stop);
    }
    finally
    {
        renderers.Add(worker); // also right after a cancellation
    }
}
```

## Large writable bitmaps

The renderer copies each `WritableBitmap` that a picture shows, so that other threads wait only for the copy. When you compose large ones at their own size and nobody else needs them during the frame, save the copy:

```csharp
var composer = new BitmapRenderer { ReadsWritableBitmapsDirectly = true };
```

Then they stay locked for the whole frame. Do not use it if another thread locks several of them at once, or if code that runs during the frame, such as a `GlyphSource` of yours, locks one.
