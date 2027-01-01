# What did a frame do?

`BitmapRenderer`, `VulkanRenderer` and `MetalRenderer` have the same two members:

```csharp
renderer.CollectsStatistics = true; // off by default, costs next to nothing
renderer.Render(commands, swapchain.Framebuffer, recorder, options);
if (renderer.LastStatistics is { } frame)
{
    Console.WriteLine($"{frame.DrawnPixels}/{frame.TargetPixels} px, {frame.DrawCalls} calls, {frame.Layers} layers, "
        + $"{frame.Clips} clips, {frame.NewShapes} shapes, {frame.NewGlyphs} glyphs, evicted {frame.ShapeCache.Evicted}");
}
```

| Symptom | Look at | Repair |
| :--- | :--- | :--- |
| Too many pixels | `DrawnPixels`, `Area` | `RedrawHistory`, see [what-changes.md](what-changes.md) |
| `NewShapes` above 0 for the same content, with a GPU | Paths are made again | Keep `GeometryPath` and `Stroke`. Move by whole pixels |
| `NewGlyphs` above 0 for the same text | The scale or the fraction of a pixel changes | Round the offset. No zoom in small steps |
| `Layers` high | Each needs memory and is drawn twice | Opacity on single shapes, clips around layers, fewer blurs |
| `Evicted` above 0 in each frame | A budget is too small | Raise it in `CacheBudgets` |
| `DrawCalls` high | Changes between kinds of work, blend modes, clips by path | Group similar things |
| `ImageCache.Bytes` grows | New `Bitmap` objects all the time | Keep them |

- Compare only numbers of the same renderer and the same version. `DrawnPixels`, `TargetPixels`, `Area`, `TargetSize` and `FrameNumber` keep their meaning in all versions, the others describe internal work.
- Without a GPU, `NewShapes` counts all paths of the frame, because that renderer keeps no edges.
- The numbers are a struct. Copy them, and keep a list of the last frames.
- `LastStatistics` is a `RenderStatistics?`: use `is { } frame`, `?.` or `.Value`. It is `null` until a frame was counted.
- Each `Render` is a frame, also the one of a `DrawingSurface`.

## Is it the GPU or the CPU?

Measure the time of `Render` with a `Stopwatch`, and [the time of the GPU](gpu-time.md). `Acquire` and `Present` wait for the display, so leave them out.

- `Render` is long: many new shapes, glyphs or images, or a huge number of calls.
- The GPU is long: many pixels, layers, blurs, a large window.
- Both are short, but it stutters: the pace of your loop, or work on the thread of the window.

The first frame is always slow: shaders, glyphs and images are prepared. See `PrepareAsync` in the skills for Vulkan and Metal.
