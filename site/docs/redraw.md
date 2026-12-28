---
title: Drawing only what changed
---
# Drawing only what changed

When a caret blinks, a `RedrawHistory` lets you draw the few pixels around it and leave the rest of the window alone.

```csharp
var history = new RedrawHistory();
var painter = new BitmapRenderer();
var target = new WritableBitmap(size, BitmapFormat.Bgra8Srgb, BitmapAlpha.Opaque);
var options = new RenderOptions { Background = Colors.White };

// For each frame
recorder.Clear();
DrawFrame(recorder);
history.Update(recorder, options);
if (history.HasChanges(size))
{
    var area = history.GetArea(size, age: 1);
    var result = painter.Render(target, recorder, options with { Area = area });
    history.EndFrame(result);
}
```

Keep one history per window. Give `Update` the **whole frame** each time, as a recorder or a picture. If the frame has several pictures, draw them into one recorder first.

## Skip a frame

When `HasChanges` returns `false`, the window is already up to date. Call it before acquiring an image or drawing. When nothing changes, wait for the next event or timer.

**Call `EndFrame` only when you have shown the frame.** If you drop a frame, its changes carry over to the next one. Pass the [result of the draw](rendering.md#when-something-is-missing) so the history knows when to draw everything again. For example, an image that did not fit in GPU memory can fit next time.

## Areas

`GetArea` gives you a `PixelArea` in screen pixels. The first frame needs `PixelArea.Everything`. After that, a few rectangles often do. Two nearby changes can share a rectangle.

If you copy pixels from the bitmap to a window yourself, do it between `Render` and `EndFrame`. Intersect the area with the bitmap bounds first, because `PixelArea.Everything` has no finite size.

Here the window uses the same four bytes per pixel as the bitmap above. `stride` is the distance in bytes from one row of the window to the next.

```csharp
void CopyChanges(PixelArea area, Span<byte> window, int stride)
{
    var changes = area.Intersect(new Rect32(Point32.Zero, target.Size));
    using var reader = target.LockRead();
    for (var i = 0; i < changes.Count; i++)
    {
        Rect32 rect = changes[i];
        for (int y = rect.Top; y < rect.Bottom; y++)
        {
            var row = reader.GetRow(y).Slice(rect.Left * 4, rect.Width * 4);
            row.CopyTo(window[(y * stride + rect.Left * 4)..]);
        }
    }
}
```

- Use `age: 1` for a bitmap or texture that holds the last frame. With `age: 0` the history assumes you have no old pixels.
- Set a `Background`, even if it is `Colors.Transparent`. Otherwise you would draw the picture over itself.
- Leave the pixels outside the area alone. Clearing the target would lose them.
- Use `history.Add(rect)` for changes you know yourself, or `history.Invalidate()` when the whole window needs painting.

A history compares complete frames. If you add to a drawing with [`ContinuesTarget`](rendering.md#background), each call can change it, even with the same picture. You cannot use a history then.

## A window with a swapchain

The images of a swapchain take turns. The one you get can be several frames old. Read `ImageAge` **after** `Acquire` so `GetArea` includes all the changes since you last showed that image.

Here is the loop with the [window and device](vulkan.md#draw-into-a-window) from the GPU example. Call `ShowFrame` with the current size in pixels. Set `needsResize` when the size changes.

```csharp
var history = new RedrawHistory();
var needsResize = false;

void OnPaint() => history.Invalidate();

bool ShowFrame(uint width, uint height)
{
    if (width == 0 || height == 0)
    {
        return true; // wait until the window is visible
    }
    if (needsResize || swapchain.State == SwapchainState.NeedsResize)
    {
        swapchain.Resize(width, height);
        history.Invalidate();
        needsResize = swapchain.State == SwapchainState.NeedsResize;
        if (needsResize)
        {
            return true;
        }
    }

    recorder.Clear();
    DrawFrame(recorder);
    var options = new RenderOptions
    {
        Background = Colors.White,
        Transform = Matrix3x2F64.CreateScale(scaleOfTheScreen),
    };
    history.Update(recorder, options);
    var size = new Size32((int)swapchain.Width, (int)swapchain.Height);
    if (!history.HasChanges(size))
    {
        return true;
    }

    var status = swapchain.Acquire();
    needsResize = status is SwapchainStatus.Suboptimal or SwapchainStatus.OutOfDate;
    if (status is SwapchainStatus.Success or SwapchainStatus.Suboptimal)
    {
        size = new Size32((int)swapchain.Width, (int)swapchain.Height);
        var area = history.GetArea(size, swapchain.ImageAge);
        commands.Begin();
        var result = renderer.Render(commands, swapchain.Framebuffer, recorder,
            options with { Area = area, History = history });
        commands.End();
        device.Submit(commands, swapchain);
        status = swapchain.Present();
        needsResize |= status is SwapchainStatus.Suboptimal or SwapchainStatus.OutOfDate;
        if (status is SwapchainStatus.Success or SwapchainStatus.Suboptimal)
        {
            history.EndFrame(result);
        }
    }
    return status != SwapchainStatus.SurfaceLost;
}
```

Call `OnPaint` when the system asks for the pixels again, as with `WM_PAINT` on Windows. The picture can be the same even when the window has lost its pixels.

If `ShowFrame` returns `false`, dispose of the lost swapchain. Once the device has released the window, create a new swapchain and call `history.Invalidate()`. The [Gallery sample](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/samples/Gallery/PagePresenter.cs) also checks `IsWindowInUse` after disposal.

## Images that another thread replaces

Between `Update` and `Render` another thread can change an [`ImageSlot`](live-images.md). If you draw the new image in the old area, part of the old image can stay beside it.

With `History = history`, as in the loop, the renderer draws what `Update` saw. The new content appears in the next frame. You still need to set `Area`.

## What counts as a change

| What you draw | What changes |
| :--- | :--- |
| A rectangle with another color | The rectangle |
| A picture you recorded again at the same place | The parts that differ |
| A picture you moved | Both the old and the new place |
| A `WritableBitmap` | The pixels you wrote |
| A blur | The change and the pixels the blur can reach |
| A new scale for the frame | The whole window |

Keep the same gradient and image objects. New ones count as changes even when they look the same. To scroll a list, put it in a [picture](drawing.md) and move that picture as a whole.
