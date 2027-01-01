---
title: Speed and memory
---
# Speed and memory

Keep a `Picture` of a scrolling list and move it by whole screen pixels to reuse work on the GPU.

```csharp
var y = Math.Round(scroll * scaleOfTheScreen) / scaleOfTheScreen;
recorder.Clear();
using (recorder.Clip(new RectF64(0, 0, 300, 600)))
{
    recorder.Draw(list, Matrix3x2F64.CreateTranslation(0, -y));
}
```

Here `scroll` is in the units of the picture. Use the same screen scale in [`RenderOptions.Transform`](rendering.md). The letters stay steady and the GPU can use the paths it already has.

## Where to start

- [Ask what a frame did](statistics.md): how many pixels, layers and new glyphs it drew, and how long the GPU took.
- [Skip a frame](redraw.md) when nothing changed. If a caret blinks, draw only the area around it.
- Set `Background` when you fill a window with one color. You can skip clearing it yourself.
- Keep the same renderer, images, paths and text layouts. A new object with the same content can cost as much as the first one.
- [Clip](drawing.md) a long list to the part you show. Put the clip around a [layer](layers.md) to keep its size down.

## What stays on the GPU

You can record the frame again each time. What matters is what you put in it.

| What you draw | What the GPU can use again |
| :--- | :--- |
| A `GeometryPath` or a clip by a path | Its shape, even in another color or moved by whole pixels |
| A stroke of a path | Its outline if you keep the stroke and move by whole pixels |
| Small upright letters | Images of the glyphs, shared between texts |
| A `Bitmap` | The texture it got when you first drew it |
| A `WritableBitmap` | The pixels you left alone. Write only the rectangle that changed |
| A `PictureImage` | The pixels of the picture, even when you turn the image |

You can change a rectangle, ellipse or line in each frame at little cost. A path that turns, grows or moves by a fraction of a pixel needs more work.

## Content that moves

For a large drawing that turns, such as a map, try a `PictureImage`. Choose the size in pixels that you need on the screen. Keep the image for the whole animation.

```csharp
var map = new PictureImage(picture, new RectF64(0, 0, 800, 600), new Size32(1600, 1200));

// For each frame
recorder.Clear();
recorder.DrawImage(map, new RectF64(0, 0, 800, 600), matrix);
```

The first frame costs more. If you enlarge the image, its edges can look soft. Draw the picture itself again when the animation stops.

## Windows

Give the [swapchain](vulkan.md#draw-into-a-window) a depth buffer and choose a [format](vulkan.md#formats) that matches how you blend. Save the [pipeline cache](vulkan.md#a-faster-start) to start faster next time.

One renderer can serve several windows in turn. They share its caches. Size them for all the windows together.

## What layers cost

A GPU layer needs room for its pixels. A blur needs several more steps. Keep the layer around the part that needs the effect. For example, blur the shadow of a button on its own. For large or animated blurs where speed matters more than exact Gaussian tails, set [`RenderOptions.BlurQuality`](effects.md#blur) to `BlurQuality.Fast`.

Some blend modes and backdrops need a copy of the pixels below them. Cards side by side can share this step. Stacked cards that read each other need a step each.

## Without a GPU

- Put text over one color where you can. The renderer can look up the finished colors of its pixels.
- Use `BitmapAlpha.Opaque` for images that have no transparency. At their own size, on whole pixels and in the format of the target, the renderer can often copy their pixels.
- Keep bitmaps you draw at a smaller size. They keep the smaller copies that the renderer needs.
- When compositing large `WritableBitmap` buffers at 1:1, set [`ReadsWritableBitmapsDirectly`](cpu.md#reading-writable-bitmaps-directly) to avoid keeping a second full copy of their pixels.
- For many pictures at once, use [one renderer per worker](cpu.md#threads-and-servers) and try `MaxThreads = 1`.

## Frames without allocations

```csharp
var painter = new BitmapRenderer();
var options = new RenderOptions { Background = Colors.White };

void Frame()
{
    recorder.Clear();
    DrawFrame(recorder);
    painter.Render(target, recorder, options);
}

Frame(); // let the lists grow
Frame();
long before = GC.GetAllocatedBytesForCurrentThread();
Frame();
long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
```

Once lists grow to size and caches warm up, recording and rendering allocate **zero managed bytes**. Measure several frames. The counter sees only the calling thread, but your own code counts too.

If you still see allocations, look for objects you create in `DrawFrame`. Keep gradients and strokes with dash arrays. When a path changes in every frame, clear and fill the same `PathBuilder` and give it to the recorder. For a text that changes, [fill the same layout](text.md#text-that-changes-often). For a frame you draw only once, pass the recorder straight to `Render`. `Finish` makes a new picture, so [draw the recorder](drawing.md#pictures) of a part that changes often.

## How much memory stays

These are some of the usual amounts. They grow as you draw.

| What | Space to allow |
| :--- | :--- |
| A `PictureRecorder` or `PathBuilder` | Its largest recording, even after `Clear` |
| A `Bitmap` with all its smaller copies | About a third more than the original pixels for most formats |
| A `PictureImage` | 8 bytes per pixel, plus smaller copies |
| A `TextLayoutBuilder` or `TextShaper` | 4 MiB by default for shaped text |
| A `BitmapRenderer` | Up to 64 MiB for small glyphs and up to 512 MiB for filter and blur targets |
| A `VulkanRenderer` or a `MetalRenderer` | Usually up to 64 MiB for path edges and 256 MiB for image textures, or more if one frame needs it |
| A GPU layer | 8 bytes per pixel for color and, with Vulkan, 4 for depth when used |

A renderer drops old entries as it draws. With the default budgets, many small updates, such as a blinking caret, let it keep what the last full frame needed.

## Choose a budget

```csharp
var budgets = new CacheBudgets { Images = 32L << 20, Layers = 0 };
var painter = new BitmapRenderer(budgets);
using var gpu = new VulkanRenderer(device, budgets);
using var text = new TextLayoutBuilder(cacheBudget: 1L << 20);
```

Each budget is in bytes per renderer. Leave it unset for the usual limits. Zero keeps nothing in that cache. Here each renderer keeps up to 32 MiB for images and no spare layer targets. The text builder has its own budget of 1 MiB.

Without a GPU, the smaller copies of a `Bitmap` belong to the bitmap. They do not count here, and they live as long as it does.

| `CacheBudgets` | What it covers |
| :--- | :--- |
| `Images` | Copies of images, including pictures drawn as images and smaller levels |
| `Shapes` | Edges, tiles, glyphs and lists for seamless layers |
| `Layers` | Spare targets for layers, filters, planes and color conversions |

**A frame can use more while it draws.** The budgets cover what the renderer keeps for reuse. Allow room too for frame lists, worker buffers, pipelines, your own objects and commands that still need their data.

A small budget can mean more allocations. If `RenderLimitKinds.Shapes` keeps coming back for a frame with many path clips, raise `Shapes` or draw fewer clips. Repeating the same frame can leave out the same clips.

## A hidden window

```csharp
renderer.Trim();
commands.Reset(); // for each GPU command buffer you no longer need
```

Call `Trim` when you hide a window or the system asks for memory. Both renderers drop what they can make again. The GPU keeps its pipelines. A [drawing surface](surfaces.md) has its own `Trim`.

A recorded command buffer keeps the resources it reads until you reset it, start another recording or dispose of it. The GPU holds on to anything it still uses. The next frame has to prepare its data again, so leave the caches in place during an animation.
