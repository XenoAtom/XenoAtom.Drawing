---
title: What a frame did
---
# What a frame did

Ask a renderer how much work its last frame was, to find out why it is slow or to test that it stays small.

```csharp
var renderer = new BitmapRenderer { CollectsStatistics = true };
renderer.Render(target, picture);
if (renderer.LastStatistics is { } frame)
{
    Console.WriteLine($"{frame.DrawCalls} draw calls, {frame.Layers} layers, {frame.Clips} clips");
    Console.WriteLine($"{frame.DrawnPixels} of {frame.TargetPixels} pixels");
}
```

A `VulkanRenderer` has the same two properties. The statistics are plain values: you can keep them, compare them and read them in every frame without an allocation. While `CollectsStatistics` is off, frames are as fast as without it.

## What is promised and what can change

`RenderStatistics` contains two kinds of numbers:

- **Stable frame identity and pixel coverage:** `FrameNumber`, `TargetSize`, `TargetPixels`, `Area` and `DrawnPixels`. Every renderer keeps these meanings across versions.
- **Diagnostic work and cache counters:** `DrawCalls`, `Layers`, `Clips`, `NewGlyphs`, `NewShapes`, `ImageCache`, `ShapeCache` and `LayerCache`. These describe internal work of the current renderer, not what is in your picture. Their exact values can change between versions as culling, batching and caching evolve.

Future versions may add new init-only properties to `RenderStatistics` and `CacheStatistics`.

| To find out | Look at |
| :--- | :--- |
| Whether you draw more of the window than has changed | `DrawnPixels` and `TargetPixels`, or the rectangles in `Area` |
| Whether layers or clips cost time | `Layers` and `Clips` |
| Whether paths and text are made again | `NewShapes` and `NewGlyphs`. If you draw the same `Picture` again, both are usually 0 with a GPU |
| How much drawing work the renderer issued | `DrawCalls` |
| Whether a budget is too small | `Evicted` in `ImageCache`, `ShapeCache` and `LayerCache` |

The diagnostic numbers are about work, not about your picture. A shape that another one hides may not count. A layer that only moves its content needs no pixels of its own, so it does not count either.

Each call of `Render` is a frame, and so is each drawing into a [surface](surfaces.md). `FrameNumber` tells them apart.

## Differences between CPU and GPU

The two renderers work in different ways, so compare diagnostic numbers only from the same renderer and version:

| Member | `VulkanRenderer` (GPU) | `BitmapRenderer` (CPU) |
| :--- | :--- | :--- |
| `DrawCalls` | Batched GPU draw calls (many shapes share one call) | Individual visible shapes, images, glyphs, backdrops and blurred pictures |
| `NewShapes` | Newly tiled shapes (cached between frames, usually 0 when repeated) | Shapes tiled in this frame (edges are not cached between frames) |
| `ImageCache` | GPU textures for bitmaps, live images and picture images | CPU copies of writable bitmaps, reduced direct-read levels, picture images and HDR pyramids |
| `ShapeCache` | GPU path edges, tiles, glyph atlas entries, color glyphs and cell lists | CPU small-glyph images and color-glyph paintings |
| `LayerCache` | GPU render targets and pages (one entry per target) | CPU spare blur and filter pool (0 or 1 entry) |

## The caches

```csharp
if (renderer.LastStatistics is { } frame)
{
    var shapes = frame.ShapeCache;
    Console.WriteLine($"{shapes.Bytes >> 20} MB in {shapes.Entries} shapes and glyphs, {shapes.Evicted} thrown out");
}
```

The three caches are the ones that [CacheBudgets](performance.md#choose-a-budget) limits. `Bytes` matches what the budget counts, while `Entries` and `Evicted` depend on each renderer's internal cache layout. If you have set a budget and `Evicted` stays above 0 while you draw the same picture, try a larger one.

The memory of the whole device also has your own textures and buffers. `GraphicsDevice.GetMemoryStatistics` reports it.

## Compare the numbers in a test

Without a GPU, the numbers are the same on every computer for a given version. So a test can check that a blinking caret draws only its own pixels:

```csharp
var renderer = new BitmapRenderer { CollectsStatistics = true };
renderer.Render(target, picture, new RenderOptions { Area = new Rect32(10, 10, 12, 30) });
if (renderer.LastStatistics?.DrawnPixels != 2 * 20)
{
    throw new InvalidOperationException("The caret draws too much.");
}
```

For tests that should survive library upgrades, assert on `DrawnPixels`, `TargetPixels`, `Area`, or relative bounds (such as fewer new glyphs or layers) rather than exact `DrawCalls` or cache entry counts. Set `MaxThreads` to 1 if you also compare the caches, because more threads need more memory.

## The time of the GPU

The GPU can measure how long it takes for a frame. Not every driver can do this, so ask first:

```csharp
renderer.MeasuresGpuTime = renderer.CanMeasureGpuTime;

// In each frame
renderer.Render(commands, swapchain.Framebuffer, picture);
Span<GpuFrameTime> times = stackalloc GpuFrameTime[8];
foreach (var time in times[..renderer.ReadGpuTimes(times)])
{
    Console.WriteLine($"Frame {time.FrameNumber}: {time.Time.TotalMilliseconds:F2} ms");
}
```

`ReadGpuTimes` never waits. The GPU draws a frame after you submit it, so its time comes some frames later. With some drivers, it is not there at once even if you have waited for the GPU. Then call `ReadGpuTimes` again a moment later. `FrameNumber` says which frame it was. To find its statistics again, keep them by the same number.

- **Each time comes once.** The renderer keeps the last 64 for you. A late time can come after the one of a newer frame.
- **Some frames have no time**, for example if you never submit their commands.
- **It is the time of the picture.** What you draw yourself is not in it, and neither is most of the work to prepare new images and glyphs.
- **Other programs count too.** If they use the GPU at the same moment, the time gets longer.

Measuring ends the rendering pass around the picture. On a GPU that draws in tiles, as in a Mac, this can cost a little time. Turn it off when nobody looks at the numbers.
