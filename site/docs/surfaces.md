---
title: Surfaces
---
# Surfaces

A `DrawingSurface` keeps pixels between draws so you can paint incrementally. Use it for a paint app, an HTML canvas or a growing chart.

```csharp
using var surface = renderer.CreateSurface(new Size32(640, 480));

// Show the surface. This picture is recorded once.
var page = new PictureRecorder();
page.DrawImage(surface.View, new RectF64(0, 0, 640, 480));
Picture window = page.Finish();

// Add a stroke, and erase a part of it
var stroke = new PictureRecorder();
stroke.FillRect(new RectF64(10, 10, 130, 30), Colors.Teal);
surface.Render(stroke);

stroke.Clear();
stroke.ClearRect(new RectF64(50, 20, 70, 40));
surface.Render(stroke);
```

`Render` adds a recording to the pixels that are there. Call `Clear()` before the next recording, or you add the old one again.

![One koi in a pond, then two more fish, and finally water lilies and ripples](../img/gallery/surfaces.png)

`VulkanRenderer`, `MetalRenderer` and `BitmapRenderer` can create a surface. Use a surface only with the renderer that created it, on one thread at a time.

## Options

| `SurfaceOptions` | What it does |
| :--- | :--- |
| `IsOpaque` | The surface starts black instead of transparent, and erasing shows black |
| `BlendSpace` | Which numbers are mixed. For an HTML canvas, use `EncodedSrgb` or `EncodedDisplayP3` |
| `IsFloat16` | Eight bytes for each pixel instead of four, for HDR and exact colors |

```csharp
var options = new SurfaceOptions { BlendSpace = BlendSpace.EncodedSrgb };
using var canvas = renderer.CreateSurface(new Size32(300, 150), options);
```

## Show it, or keep a moment

- **`surface.View`** is an image of what is there now. It is always the same object, so a picture can keep it.
- **`surface.Snapshot()`** keeps the pixels of this moment. It is cheap: pixels are copied only when you draw again.

A surface cannot draw its own view into itself. Take a snapshot first:

```csharp
using var surface = renderer.CreateSurface(new Size32(640, 480));
surface.Render(picture);

using var saved = surface.Snapshot();
var copy = new PictureRecorder();
copy.DrawImage(saved, new RectF64(320, 0, 960, 480));
surface.Render(copy);
```

Dispose a snapshot when no picture needs it any more. Dispose both before the renderer.

## Read and write pixels

`Write` replaces a rectangle without blending. `BeginRead` takes the pixels of this moment:

```csharp
using var surface = renderer.CreateSurface(new Size32(640, 480));
var area = new Rect32(10, 20, 12, 21);
byte[] row = [255, 0, 0, 255, 0, 0, 255, 255];
surface.Write(area, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, row);

using var read = surface.BeginRead(area, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
var result = new byte[row.Length];
read.CopyTo(result);
```

- **On a GPU, `BeginRead` does not wait.** Look at `IsCompleted`, or call `CopyTo`, which waits if it must.
- **You can go on drawing** before you call `CopyTo`, also from another thread.
- **For `ImageData` of a canvas,** use `Rgba8Srgb` with `BitmapAlpha.Straight`.
- **For rows with gaps,** pass the number of bytes from one row to the next.

## When something goes wrong

- **A recording is too large.** `Render` returns a [result](rendering.md#when-something-is-missing). If `IsComplete` is `false`, the surface still has its old pixels. Look at `PictureRecorder.RecordedBytes`, and draw what you have before you record more.
- **The device is lost.** The pixels are gone, also those of snapshots. Create [a new device](vulkan.md#when-the-device-is-lost) and a new surface, and draw the content again.

When a surface is idle, call `surface.Trim()` to free temporary cache memory.
