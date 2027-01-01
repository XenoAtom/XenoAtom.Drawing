---
name: xenoatom-drawing-performance
description: Makes drawing with XenoAtom.Drawing fast and keeps it cheap (RedrawHistory, PixelArea, RenderStatistics, CacheBudgets, Trim). Use when a window should redraw only what changed or skip idle frames, when scrolling or animation is slow, when frames allocate or memory grows, to measure GPU time, or to test that a change draws few pixels.
---
# Fast drawing with XenoAtom.Drawing

Three things decide the speed: how many frames you draw, how many pixels each one changes, and whether the renderer knows the objects from the last frame.

```csharp
using XenoAtom.Drawing;

var size = new Size32(640, 360);
var recorder = new PictureRecorder();       // keep everything here for all frames
var renderer = new BitmapRenderer { CollectsStatistics = true };
var target = new WritableBitmap(size, BitmapFormat.Bgra8Srgb, BitmapAlpha.Opaque);
var history = new RedrawHistory();
var options = new RenderOptions { Background = Colors.White };

for (var frame = 0; frame < 4; frame++)
{
    recorder.Clear();                       // record the whole frame, it is cheap
    recorder.FillRect(new RectF64(20, 20, 300, 200), Colors.SteelBlue);
    recorder.FillRect(new RectF64(340, 20, 342, 40), frame % 2 == 0 ? Colors.Black : Colors.White); // a caret

    history.Update(recorder, options);
    if (!history.HasChanges(size))
    {
        continue;                           // nothing to draw
    }
    PixelArea area = history.GetArea(size, age: 1);
    RenderResult result = renderer.Render(target, recorder, options with { Area = area });
    history.EndFrame(result);
    Console.WriteLine($"{renderer.LastStatistics?.DrawnPixels} of {size.Width * size.Height} pixels");
}
```

The first frame draws everything, and the others only the pixels around the caret.

## Rules

- Basics, from the skill `xenoatom-drawing`: `new RectF64(left, top, right, bottom)`, or `RectF64.FromSize(left, top, width, height)`. `FillRect`, `FillRoundedRect`, `FillEllipse`, `Fill(path, …)`, `StrokeLine`. The matrix is the last argument.
- **Keep objects.** Renderers find what they made of a `Bitmap`, a `PictureImage` or a `GeometryPath` **by reference**: the same content in a new object costs as much as the first time. `RedrawHistory` also takes a new image or gradient for a change, but compares paths, glyphs and nested pictures by content.
- **Keep one renderer** for the life of the window. Its caches belong to it. One GPU renderer can serve several windows.
- **Record everything, draw little.** Recording costs microseconds. Do not write your own dirty rectangles: `RedrawHistory` finds them.
- **Stop when nothing moves.** Wait for an event instead of drawing at 60 frames per second.
- **Move by whole pixels** of the screen. Then shapes and glyphs of the last frame are used again.
- **Clip** lists, layers and blurs to what is visible.
- In each frame: no LINQ, no `Finish()`, no `new` of paths, gradients, dashes, layouts or filters. Use `PathBuilder`, `PictureRecorder` and `ReusableTextLayout`, which are filled again.

## You want to

| To | Read |
| :--- | :--- |
| Redraw only what changed, skip frames | [references/redraw.md](references/redraw.md) |
| Know what counts as a change, and why too much is drawn | [references/what-changes.md](references/what-changes.md) |
| Scroll long lists, zoom and turn large drawings | [references/scrolling.md](references/scrolling.md) |
| Reach zero allocations | [references/allocations.md](references/allocations.md) |
| Find out why a frame is slow | [references/statistics.md](references/statistics.md) |
| Measure the time of the GPU | [references/gpu-time.md](references/gpu-time.md) |
| Limit memory, hide a window | [references/memory.md](references/memory.md) |
| Draw fast without a GPU, on servers, on many threads | [references/cpu.md](references/cpu.md) |
| Write tests for speed and pixels | [references/tests.md](references/tests.md) |
| Know what each feature costs | [references/costs.md](references/costs.md) |
| See a complete scrolling list | [references/example-list.md](references/example-list.md) |

The loop of a real window is in the skills `xenoatom-drawing-vulkan` and `xenoatom-drawing-metal`.

More depth, as Markdown: `https://raw.githubusercontent.com/XenoAtom/XenoAtom.Drawing/main/site/docs/performance.md`, `redraw.md`, `statistics.md` and `cpu.md` beside it.
