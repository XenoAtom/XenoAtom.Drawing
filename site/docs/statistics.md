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

## What the numbers say

| To find out | Look at |
| :--- | :--- |
| Whether you draw more of the window than has changed | `DrawnPixels` and `TargetPixels`, or the rectangles in `Area` |
| Whether layers or clips cost time | `Layers` and `Clips` |
| Whether paths and text are made again | `NewShapes` and `NewGlyphs`. If you draw the same `Picture` again, both are usually 0 with a GPU |
| How many commands the GPU gets | `DrawCalls` |
| Whether a budget is too small | `Evicted` in `ImageCache`, `ShapeCache` and `LayerCache` |

The numbers are about work, not about your picture. A shape that another one hides may not count. A layer that only moves its content needs no pixels of its own, so it does not count either.

Each call of `Render` is a frame, and so is each drawing into a [surface](surfaces.md). `FrameNumber` tells them apart.

## The caches

```csharp
if (renderer.LastStatistics is { } frame)
{
    var shapes = frame.ShapeCache;
    Console.WriteLine($"{shapes.Bytes >> 20} MB in {shapes.Entries} shapes and glyphs, {shapes.Evicted} thrown out");
}
```

The three caches are the ones that [CacheBudgets](performance.md#choose-a-budget) limits. If you have set a budget and `Evicted` stays above 0 while you draw the same picture, try a larger one.

The memory of the whole device also has your own textures and buffers. `GraphicsDevice.GetMemoryStatistics` reports it.

## Compare the numbers in a test

Without a GPU, the numbers are the same on every computer. So a test can check that a blinking caret draws only its own pixels:

```csharp
var renderer = new BitmapRenderer { CollectsStatistics = true };
renderer.Render(target, picture, new RenderOptions { Area = new Rect32(10, 10, 12, 30) });
if (renderer.LastStatistics?.DrawnPixels != 2 * 20)
{
    throw new InvalidOperationException("The caret draws too much.");
}
```

Compare the pixels, the layers and the new glyphs. Set `MaxThreads` to 1 if you also compare the caches, because more threads need more memory. A new version of the library may need another number of draw calls for the same picture. Do not compare the numbers of the two renderers with each other, because they work in different ways.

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
