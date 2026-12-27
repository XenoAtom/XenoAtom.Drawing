# Drawing only what has changed

Most frames of an interface change little: a caret blinks, or a row below the mouse gets another color. A `RedrawHistory` compares each frame with the one before. So a program finds out that nothing has changed, and draws no frame, or that only some pixels have, and draws only these.

## Skipping a frame

```csharp
using XenoAtom.Drawing;

var history = new RedrawHistory();
var options = new RenderOptions { Background = Colors.White };
var size = new Size32(640, 480);

void ShowFrame(PictureRecorder recorder)
{
    history.Update(recorder, options);
    if (!history.HasChanges(size))
    {
        return; // The window already shows this
    }
    RenderResult result = default; // Render and present the recorder here, and keep what Render returns
    history.EndFrame(result);
}
```

- **Each window needs a history of its own.** It compares whole frames. Calling `Update` with [`ContinuesTarget`](rendering.md#drawing-over-old-pixels) throws an `ArgumentException`: two equal recordings can change the pixels twice.
- **`Update` gets everything that the frame shows,** as one picture or one recorder. Draw several pictures into one first.
- **Call `HasChanges` before you draw,** not between drawing and `EndFrame`.
- **Call `EndFrame` only for a frame that was shown.** The changes of a dropped one come again with the next.
- **Give `EndFrame` the [`RenderResult`](rendering.md#when-something-is-missing).** What had no place in this frame can have one in a later one, also if nothing changes there. So after a frame that is not complete, the next change draws everything again. If its `OmittedBy` has `RenderLimitKinds.Memory`, the next frame does so also without a change. If only its `ReducedBy` has it, an image lacks its [smaller copies](images.md#smaller-copies), and the next change draws everything again. With `RenderLimitKinds.Work`, a change at one place can move what is [left out](rendering.md#pictures-of-strangers) to another one. So after a frame that only drew an area, the next one draws everything once, and as long as something is left out, each change of the picture draws everything, also one that nobody sees. `EndFrame()` without it is for frames that have everything.
- **Clear the recorder at the start of the next frame.** The history does not need it after `Update`, but `Render` does.

A frame that is left out does not wait for the display, as `Acquire` and `Present` do. If nothing moves, sleep until the next message of the window or the next tick of a timer.

## Drawing a part of a frame

`GetArea` says what has to be drawn again, as a `PixelArea`: a few rectangles, or `PixelArea.Everything`. With it as the `Area` of the `RenderOptions`, a renderer changes only the pixels in these rectangles, to those of a complete frame. Here, a bitmap keeps the last frame, and the `history`, the `options` and the `size` are the ones from above:

```csharp
var target = new WritableBitmap(size, BitmapFormat.Bgra8Srgb, BitmapAlpha.Opaque);
var renderer = new BitmapRenderer();

// For each frame
recorder.Clear();
DrawFrame(recorder);
history.Update(recorder, options);
if (history.HasChanges(size))
{
    PixelArea area = history.GetArea(size, age: 1); // the target has the frame before this one
    RenderResult result = renderer.Render(target, recorder, options with { Area = area });
    history.EndFrame(result);

    area = area.Intersect(new Rect32(Point32.Zero, size)); // the first area is PixelArea.Everything, which has no size
    for (var i = 0; i < area.Count; i++)
    {
        Rect32 changed = area[i]; // copy these pixels to the window, with target.LockRead()
    }
}
```

- **The picture is the one of the whole frame,** each time. The renderer leaves out what does not touch the area.
- **An area can have more pixels than have changed, but never fewer.** Rectangles that are near each other become one.
- **An area needs a `Background`,** which can be transparent. Without it, the picture would be drawn over its own old pixels, so `Render` throws an `ArgumentException`. Only a new bitmap, as `RenderToBitmap` and `ToBitmap` create it, needs none: it is transparent outside of the area.
- **For changes that a program knows better**, `Add` takes an area.

### A window with a swapchain

A swapchain has several images, which are shown in turns. So the one that comes next can lack more than one frame. `ImageAge` says how many frames ago it was shown, and the area has the changes of all frames since:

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
        var area = history.GetArea(size, swapchain.ImageAge);
        commands.Begin();
        var result = renderer.Render(commands, swapchain.Framebuffer, recorder, options with { Area = area });
        commands.End();
        device.Submit(commands, swapchain);
        status = swapchain.Present();
        if (status is SwapchainStatus.Success or SwapchainStatus.Suboptimal)
        {
            history.EndFrame(result);
        }
    }
    needsResize = status != SwapchainStatus.Success;
}
```

- **The history does not see that a window has lost its pixels.** Call `Invalidate` after a `Resize`, for a new swapchain, and when the system wants the pixels again. Otherwise the window stays wrong until something in the picture changes.
- **Do not clear the image.** The pixels outside of the area are the ones of its last frame.
- **A texture of your own** always has the last frame, so its age is 1, as the one of the bitmap above.

The sample `Gallery` has [a loop](../samples/Gallery/PagePresenter.cs) that also replaces a swapchain whose surface is lost.

**Is it worth it?** A program can pass the area in every frame: it never costs more than a few hundredths of a millisecond. On an Apple M4 Pro, a caret in a window of 3072 × 2048 pixels takes 0.12 ms of the GPU instead of 0.24 ms, and a card of a dashboard 0.13 ms instead of 0.36 ms. If more than a quarter of the window changes, little is saved.

### Images that another thread replaces

Between `Update` and `Render`, another thread can give an [`ImageSlot`](images.md#images-that-are-replaced) a new content. The area does not have its pixels yet, so a part of the new image would stand beside the old one. With the history in the options, the frame shows what `Update` has read, and the next frame shows the new content:

```csharp
history.Update(recorder, options);
PixelArea area = history.GetArea(size, swapchain.ImageAge);
RenderResult result = renderer.Render(commands, swapchain.Framebuffer, recorder, options with { Area = area, History = history });
history.EndFrame(result);
```

`History` does not set the `Area`. Without another thread, it changes nothing.

## What counts as a change

- **The same gradient or image must be the same object.** For another object with the same content, its pixels count as changed. Rectangles, ellipses, lines, colors and strokes are compared by their values, so a frame can be recorded again.
- **Paths and glyphs are compared by their points and places**, unless they are the same object. This is for up to a million points in a frame. The ones after them count as changed.
- **Two pictures or two layers at the same place are compared with each other,** so a new picture for a control only changes the pixels that differ. If one was moved, both places count as a whole.
- **Content that moves belongs into a picture or a [layer with a matrix](layers.md#a-layer-with-a-matrix).** Then only its matrix changes. If each of its shapes gets a new place, each one is a change of its own.
- Of a `WritableBitmap`, only the pixels that were written count.
- Of an `ImageSlot`, the pixels of its old and of its new content count. If only the area that it shows gets larger or smaller, the difference does.
- Of a [`PictureImage`](images.md#a-picture-as-an-image), the pixels count that show what has changed in its picture.
- A [texture of the application](vulkan.md#textures-of-the-application) always counts as changed. With `UsesExplicitInvalidation`, it does so only after `Invalidate`.
- A change in a [layer with a blur](effects.md#blur) counts as far as the blur can bring it, and one near a [backdrop](effects.md#frosted-glass) also changes this one.
- An unbounded [tile filter](effects.md#more-than-one-picture) can repeat a small change everywhere. The history compares its commands and live images. It redraws the whole layer if the inputs change or the comparison reaches its limit.
- A change to a command or a live image on a plane counts for the whole projected plane, within its clip. The renderer chooses the page scale from the target and its limits, so the history cannot know which pixels beside an image crop the plane will read.
- These change everything: other `RenderOptions` except `Area`, more than 1,024 changes in one picture, and a [blend mode](layers.md#blend-modes) that reaches out of its layer, as far as its clip.
