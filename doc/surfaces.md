# Drawing over several recordings

For a drawing program, each stroke adds to what is already on the canvas. A `DrawingSurface` keeps those pixels. You can show it in a picture that you record just once.

```csharp
var painter = new BitmapRenderer();
using var surface = painter.CreateSurface(new Size32(640, 480));
var page = new PictureRecorder();
page.DrawImage(surface.View, new RectF64(0, 0, 640, 480));
var picture = page.Finish();

var stroke = new PictureRecorder();
stroke.FillRect(new RectF64(10, 10, 130, 30), Colors.Teal);
surface.Render(stroke);
stroke.Clear();
stroke.ClearRect(new RectF64(50, 20, 70, 40));
surface.Render(stroke);
painter.Render(target, picture);
```

`Render` draws a recorder or a finished picture once. It leaves the recording in place. Here `Clear()` forgets the first stroke, and `ClearRect` erases a part of it on the surface. The [blend modes and backdrops](rendering.md#drawing-over-old-pixels) see the old pixels too.

The surface starts transparent. With `new SurfaceOptions { IsOpaque = true }` it starts black and stays opaque after every draw. Erasing reveals black. Both renderers store four bytes per pixel and mix linear light. For now this is the only supported `BlendSpace`. An HTML canvas needs `EncodedSrgb`.

## The view and a snapshot

- **Show what is there now** with `surface.View`. This is always the same image. Each frame takes its pixels once. A [redraw history](redraw.md) keeps the version that `Update` saw and finds the area of later writes at the next `Update`.
- **Keep what is there now** with `surface.Snapshot()`. A snapshot shares the pixels until the next write. When the surface uses an earlier bitmap or texture again, it copies only the rectangle around the changes since its last use. A first opaque rectangle or erase that covers every pixel needs no copy.

For example, to copy part of the drawing to its right, take a snapshot first. Drawing the surface's own view into it throws an `ArgumentException`.

```csharp
using var surface = renderer.CreateSurface(new Size32(640, 480));
surface.Render(picture);
using var saved = surface.Snapshot();
var copy = new PictureRecorder();
copy.DrawImage(saved, new RectF64(320, 0, 960, 480));
surface.Render(copy);
```

Use the surface and its renderer on one thread at a time. Show the view and snapshots with the same kind of renderer and, on the GPU, the same device. Another renderer that cannot read them throws a `NotSupportedException`. A `VulkanRenderer` submits the surface's commands itself, in order. Commands that show the surface keep the version they saw, even when submitted later or more than once.

Dispose a snapshot after the last render that uses it. A picture keeps a reference to it, so a later render that needs it throws an `ObjectDisposedException`. GPU commands already recorded still work. Disposing the surface ends the view but leaves snapshots valid. Dispose both before the GPU renderer, which also frees the memory of forgotten snapshots.

## When a recording is too large

Check the [result](rendering.md#when-something-is-missing) of `surface.Render`. If `IsComplete` is false, the surface still has its old pixels. A complete recording with reduced quality stays. To keep a recording small, check `PictureRecorder.RecordedBytes` between strokes and draw what you have so far before recording more.

On the GPU, a surface first tries the whole recording. If it needs too many passes for blend modes, the surface tries shorter parts on a private texture. It keeps a layer or a nested picture together. It also keeps a recording with live images together so it sees each image only once.
