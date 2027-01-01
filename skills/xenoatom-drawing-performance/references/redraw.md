# Redraw only what changed

A `RedrawHistory` compares each frame with the ones before and gives the pixels that differ. One per window.

```csharp
var renderer = new BitmapRenderer();                     // keep it, or take one for the GPU

history.Update(recorder, options);                       // 1. always the whole frame, with the options
if (history.HasChanges(size))                            // 2. false: do not acquire, draw or present
{
    PixelArea area = history.GetArea(size, age: 1);      // 3. after you have the target
    RenderResult result = renderer.Render(target, recorder, options with { Area = area, History = history });
    history.EndFrame(result);                            // 4. only when the frame was shown
}
```

- **`age`** is how many frames old the pixels of the target are. 1: it holds the last frame, as your own bitmap or texture. 0: unknown, everything is drawn. With a swapchain, pass `swapchain.ImageAge` **after** `Acquire`.
- **Set a `Background`**, also if it is `Colors.Transparent`. An `Area` without one throws.
- Do not clear the target yourself.
- **`EndFrame` only for a shown frame.** If you drop one, its changes go into the next.
- **`History = history`** makes the renderer draw the same content of an `ImageSlot` that was compared, when other threads change it.
- `history.Invalidate()` after a resize, a lost window or device, and when the system asks to paint (`WM_PAINT`).
- `history.Add(rect)` for pixels that you changed in another way.
- Several pictures in a frame: draw them into one recorder first.
- It does not work with `ContinuesTarget`, where each call changes the pixels.

On the GPU of a Mac with Metal, always draw the whole window (`age: 0`), and use the history only to skip frames.

## Copy only the changes to a window

Without a GPU, copy the rectangles of the area from the bitmap to the surface of the window:

```csharp
void CopyChanges(PixelArea area, Span<byte> window, int stride)
{
    PixelArea changes = area.Intersect(new Rect32(Point32.Zero, target.Size)); // Everything has no finite size
    using var reader = target.LockRead();
    for (var i = 0; i < changes.Count; i++)
    {
        Rect32 rect = changes[i];
        for (int y = rect.Top; y < rect.Bottom; y++)
        {
            reader.GetRow(y).Slice(rect.Left * 4, rect.Width * 4).CopyTo(window[(y * stride + rect.Left * 4)..]);
        }
    }
}
```

## When to draw

- An event changed something: ask for one frame.
- An animation runs: draw until it ends, with the time from a clock. Then stop.
- A caret blinks: one timer twice a second. Only its pixels are drawn.
- An `ImageSlot`, a video or a `WritableBitmap` changed on another thread: that thread must wake the window.
