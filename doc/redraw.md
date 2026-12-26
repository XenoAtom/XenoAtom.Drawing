# Drawing only what has changed

Most frames of an interface change little: a caret blinks, or a row below the mouse gets another color. A `RedrawHistory` compares each frame with the one before. So a program finds out that nothing has changed, and draws no frame, or that only some pixels have, and draws only these.

## Skipping a frame

```csharp
using XenoAtom.Drawing;

var history = new RedrawHistory();
var options = new RenderOptions { Background = Colors.White };
var size = new Size32(640, 480);

void DrawFrame(PictureRecorder recorder)
{
    history.Update(recorder, options);
    if (!history.HasChanges(size))
    {
        return; // The window already shows this
    }
    // Render and present the recorder here
    history.EndFrame();
}
```

- **Each window needs a history of its own.**
- **`Update` gets everything that the frame shows,** as one picture or one recorder. Draw several pictures into one first.
- **Call `HasChanges` before you draw,** not between drawing and `EndFrame`.
- **Call `EndFrame` only for a frame that was shown.** The changes of a dropped one come again with the next.
- The recorder can be cleared directly after `Update`.

A frame that is left out does not wait for the display, as `Acquire` and `Present` do. If nothing moves, sleep until the next message of the window or the next tick of a timer.

## Drawing a part of a frame

`GetArea` says where the frame differs, as a `PixelArea`: a few rectangles, or `PixelArea.Everything`. With it as the `Area` of the `RenderOptions`, a renderer changes only the pixels in these rectangles, to those of a complete frame.

```csharp
var history = new RedrawHistory();
var needsResize = false; // Set it when the window gets another size

// When the window needs its pixels again, as WM_PAINT of Windows says
void OnPaint() => history.Invalidate();

// For each frame
void ShowFrame(uint width, uint height)
{
    if (needsResize)
    {
        swapchain.Resize(width, height);
        history.Invalidate();
    }

    recorder.Clear();
    DrawFrame(recorder);
    var options = new RenderOptions { Background = Colors.White };
    history.Update(recorder, options);
    var size = new Size32((int)swapchain.Width, (int)swapchain.Height);
    if (!history.HasChanges(size)) // The window already shows this
    {
        return;
    }

    var status = swapchain.Acquire();
    if (status is SwapchainStatus.Success or SwapchainStatus.Suboptimal)
    {
        var area = history.GetArea(size, swapchain.ImageAge); // What this image lacks: it can have an older frame
        commands.Begin();
        renderer.Render(commands, swapchain.Framebuffer, recorder, options with { Area = area });
        commands.End();
        device.Submit(commands, swapchain);
        status = swapchain.Present();
        if (status is SwapchainStatus.Success or SwapchainStatus.Suboptimal)
        {
            history.EndFrame();
        }
    }
    needsResize = status != SwapchainStatus.Success;
}
```

- **The picture is the one of the whole window,** in every frame. The renderer leaves out what does not touch the area.
- **The history does not see that a window has lost its pixels.** Call `Invalidate` after a `Resize`, for a new swapchain, and when the system wants the pixels again. Otherwise the window stays wrong until something in the picture changes.
- **The images of a window are shown in turns.** `ImageAge` says how many frames ago this one was shown, and the area has the changes of all frames since. Do not clear the image. A texture of your own always has the last frame, so its age is 1.
- **An area needs a `Background`,** which can be transparent. Without it, the picture would be drawn over its own old pixels, so `Render` throws an `ArgumentException`. Only a new bitmap, as `RenderToBitmap` and `ToBitmap` create it, needs none: it is transparent outside of the area.
- **For changes that a program knows better**, `Add` takes an area.

The sample `Gallery` has [a loop](../samples/Gallery/PagePresenter.cs) that also replaces a swapchain whose surface is lost.

**Is it worth it?** A program can pass the area in every frame: it never costs more than a few hundredths of a millisecond. On an Apple M4 Pro, a caret in a window of 3072 × 2048 pixels takes 0.12 ms of the GPU instead of 0.24 ms, and a card of a dashboard 0.13 ms instead of 0.36 ms. If more than a quarter of the window changes, little is saved.

## What counts as a change

- **The same path, `GlyphRun`, gradient or image must be the same object.** For another object with the same content, its pixels count as changed. So keep a `TextLayout` and a `GeometryPath`. Rectangles, ellipses, lines, colors and strokes are compared by their values, so a frame can be recorded again.
- **Two pictures or two layers at the same place are compared with each other,** so a new picture for a control only changes the pixels that differ. If one was moved, both places count as a whole.
- Of a `WritableBitmap`, only the pixels that were written count. A [texture of the application](vulkan.md#textures-of-the-application) always counts as changed.
- A change in a [layer with a blur](effects.md#blur) counts as far as the blur can bring it, and one near a [backdrop](effects.md#frosted-glass) also changes this one.
- These change everything: other `RenderOptions` except `Area`, more than 1,024 changes in one picture, and a [blend mode](layers.md#blend-modes) that reaches out of its layer, as far as its clip.
