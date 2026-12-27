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

The surface starts transparent. With `new SurfaceOptions { IsOpaque = true }` it starts black and stays opaque after every draw. Erasing reveals black. By default both renderers store four bytes per pixel and mix linear light, which cuts colors outside of sRGB.

For an HTML canvas, mix the encoded numbers of sRGB (`BlendSpace.EncodedSrgb`) or Display P3 (`BlendSpace.EncodedDisplayP3`). Half-transparent white over black gives gray 128 in an encoded space and 188 in linear light. An 8-bit encoded canvas stores rounded colors without the [fine pattern](paints.md#no-bands), so a slow gradient can have bands. Set `IsFloat16 = true` to store 16-bit floats (eight bytes per pixel) in any blend space. A `Linear` float surface keeps wide-gamut and HDR light. An encoded float surface keeps numbers below 0 and above 1 with the mirrored sRGB curve.

```csharp
var p3Options = new SurfaceOptions { BlendSpace = BlendSpace.EncodedDisplayP3 };
using var p3Canvas = renderer.CreateSurface(new Size32(300, 150), p3Options);
var floatOptions = new SurfaceOptions { BlendSpace = BlendSpace.EncodedDisplayP3, IsFloat16 = true };
using var floatCanvas = renderer.CreateSurface(new Size32(300, 150), floatOptions);
```

## The view and a snapshot

- **Show what is there now** with `surface.View`. This is always the same image. Each frame takes its pixels once. A [redraw history](redraw.md) keeps the version that `Update` saw and finds the area of later writes at the next `Update`.
- **Keep what is there now** with `surface.Snapshot()`. A snapshot shares the pixels until the next write. When the surface uses an earlier bitmap or texture again, it copies only the rectangle around the changes since its last use. A first opaque rectangle or erase that covers every pixel needs no copy.

At the same size on whole pixels, a copy between two encoded canvases of the same space (sRGB to sRGB, or Display P3 to Display P3) keeps every byte. A copy between sRGB and Display P3 converts primaries. When scaling a view or snapshot, every kind of canvas filters light multiplied by alpha, as for other images, where browsers often filter the encoded products.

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

If [the device is lost](vulkan.md#when-the-device-is-lost), the pixels of its surfaces and snapshots are gone. Keep what the page drew and replay it on a new surface, or tell the page that it lost the canvas context. Record pictures that show the new view or snapshots again.

When a surface is idle, `surface.Trim()` frees spare versions and unused read buffers without changing the drawing, snapshots or outstanding reads.

## Writing and reading pixels

`Write` replaces a rectangle without blending. `BeginRead` takes the pixels of the moment. You can use and dispose the returned `SurfaceRead` on another thread while you keep drawing. The rectangle must have pixels and fit inside the surface. Both calls accept `Rgba8Srgb`, `Bgra8Srgb`, `Rgba8DisplayP3`, and `RgbaF16Linear`, starting at the top left.

```csharp
using var surface = renderer.CreateSurface(new Size32(640, 480));
var area = new Rect32(10, 20, 12, 21);
byte[] row = [255, 0, 0, 255, 0, 0, 255, 255];
surface.Write(area, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, row);
using var read = surface.BeginRead(area, BitmapFormat.Bgra8Srgb, BitmapAlpha.Straight);
var result = new byte[row.Length];
read.CopyTo(result);
```

- For rows with gaps, give `Write` or `CopyTo` the stride in bytes. This is the distance between the starts of two rows. A read leaves the gaps alone.
- With `BitmapAlpha.Straight`, as in HTML `ImageData`, the first three values give the color and the fourth gives the alpha. With `BitmapAlpha.Opaque`, a write ignores the fourth value and a read returns 255 (or `1` for floats) there.
- With `BitmapAlpha.PremultipliedEncoded`, the first three bytes are the encoded numbers multiplied by alpha, each limited to the alpha byte. An opaque surface divides these products by alpha before discarding it. It ignores the alpha of straight colors. With `BitmapFormat.RgbaF16Linear`, `BitmapAlpha.PremultipliedLinear` is also supported.
- The default surface multiplies by alpha in linear light, before encoding. With `EncodedSrgb` or `EncodedDisplayP3` it multiplies after encoding. A transfer of matching 8-bit encoded products keeps every valid byte. Matching straight bytes multiply or divide directly in the encoded space and round to the nearest byte, with ties going up. A fully transparent pixel gives black. At low alpha, few steps of each color remain.
- Writing `PremultipliedLinear` half floats with alpha 0 keeps additive light on a `Linear` float surface and stores transparent black on an encoded float surface, because an encoded product cannot be formed without alpha.
- On a GPU, `BeginRead` submits a copy of just the rectangle and returns. Check `IsCompleted` to see whether it is ready. `CopyTo` waits if needed. With a `BitmapRenderer` the copy is ready at once.

You can draw again or dispose the surface before calling `CopyTo`. Dispose the read before the renderer. Disposing one copy of the `SurfaceRead` ends all copies of it without waiting for the GPU. Later reads can use the same memory once the GPU has finished with it.

The [Gallery](gallery.md#surfaces) shows three moments of one drawing. It saves the first fish with `Snapshot`, draws the water behind it with `DestinationOver` and uses `BeginRead` for each picture on the page.

## When a recording is too large

Check the [result](rendering.md#when-something-is-missing) of `surface.Render`. If `IsComplete` is false, the surface still has its old pixels, also if only a picture with a [limit for its work](rendering.md#pictures-of-strangers) was cut. A complete recording with reduced quality stays. To keep a recording small, check `PictureRecorder.RecordedBytes` between strokes and draw what you have so far before recording more.

On the GPU, a surface first tries the whole recording. If it needs too many passes for blend modes, the surface tries shorter parts on a private texture. It keeps a layer or a nested picture together. It also keeps a recording with live images together so it sees each image only once.
