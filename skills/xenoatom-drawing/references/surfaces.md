# Drawing surfaces

A `DrawingSurface` keeps its pixels, and each `Render` adds to them. Use it for a paint program, an HTML canvas, or a chart that only grows. For a normal user interface record the whole frame instead.

```csharp
var renderer = new BitmapRenderer(); // or a VulkanRenderer, a MetalRenderer
using var surface = renderer.CreateSurface(new Size32(640, 480), new SurfaceOptions { BlendSpace = BlendSpace.EncodedSrgb });

var batch = new PictureRecorder();
batch.StrokeLine(new(10, 10), new(100, 80), new Stroke(6) { Cap = LineCap.Round }, Colors.Teal);
if (surface.Render(batch).IsComplete)
{
    batch.Clear(); // otherwise the next Render adds the old calls again
}

batch.ClearRect(new RectF64(40, 20, 60, 50)); // erases pixels of earlier batches
surface.Render(batch);

recorder.DrawImage(surface.View, new RectF64(0, 0, 640, 480)); // show it
```

| `SurfaceOptions` | For |
| :--- | :--- |
| `IsOpaque` | Starts black, no alpha |
| `BlendSpace` | `EncodedSrgb` for an HTML canvas |
| `IsFloat16` | HDR, or many faint strokes |

- `View` is always the same object and shows the pixels of the moment. A `Picture` can keep it.
- `Snapshot()` keeps the pixels of now. It copies only when you draw again. Dispose it. Use it for undo steps.
- A surface cannot draw its own `View` into itself. Draw a snapshot.
- Use a surface only with the renderer that made it, on one thread at a time. Dispose it, and its snapshots, **before** the renderer.
- If `Render` is not complete, the surface still has its old pixels. `OmittedBy` says why. Smaller batches help against `Shapes` and `LayerPixels`, not against `Nesting`. `PictureRecorder.RecordedBytes` tells how large a batch is.
- When a GPU device is lost, the pixels are gone.

## Pixels in and out

```csharp
using var surface = new BitmapRenderer().CreateSurface(new Size32(640, 480));
var area = Rect32.FromSize(10, 20, 2, 1);
byte[] row = [255, 0, 0, 255, 0, 0, 255, 255];
surface.Write(area, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, row); // replaces, no blending

using SurfaceRead read = surface.BeginRead(area, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
var result = new byte[row.Length];
read.CopyTo(result); // waits when the GPU is not ready. Look at IsCompleted first
```

To save a surface, read the whole area and make a `Bitmap` of it:

```csharp
static void Save(DrawingSurface surface, string path)
{
    Size32 size = surface.Size;
    var bytes = new byte[size.Width * size.Height * 4];
    using (var read = surface.BeginRead(new Rect32(Point32.Zero, size), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight))
    {
        read.CopyTo(bytes);
    }
    new Bitmap(size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, bytes).Save(path);
}
```
