# Pixels that change

A `WritableBitmap` can stay in a `Picture`. Each frame shows its pixels of the moment.

```csharp
var plot = new WritableBitmap(new Size32(640, 480), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque); // keep it
recorder.DrawImage(plot, new RectF64(0, 0, 640, 480));

using (var writer = plot.LockWrite(new Rect32(100, 50, 140, 60))) // only the part that changes
{
    for (var y = 0; y < writer.Area.Height; y++)
    {
        Span<ColorRgba8> row = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, ColorRgba8>(writer.GetRow(y));
        row.Fill(new ColorRgba8(200, 30, 30));
    }
}
```

- `GetRow(y)` counts from the top of the locked area, and holds only its columns.
- Lock as little as possible. Only what was locked since the last frame is uploaded and counts as changed. Areas that are far apart can become one.
- Do not read from the row what you did not write in this lock, unless you want the old pixels: they are there.
- **End the lock before you draw, save or lock again.** On the same thread a second lock throws. Another thread waits.
- `Write(area, pixels, stride)` copies ready pixels in one call.
- `Snapshot()` shares the pixels of now as a `Bitmap`, and the next writer copies. `ToBitmap()` copies at once.

Read with `LockRead()`:

```csharp
using (var reader = plot.LockRead())
{
    ReadOnlySpan<byte> firstRow = reader.GetRow(0);
    Rect32 changed = reader.GetChangesSince(revision: 0); // what to upload to a screen of your own
    long now = reader.Revision;
}
```

## An emulator, a plot, a software renderer

```csharp
void ShowFrame(ReadOnlySpan<byte> frame) // width * height * 4 bytes
{
    plot.Write(new Rect32(Point32.Zero, plot.Size), frame, stride: plot.Width * 4);
    recorder.Clear();
    recorder.DrawImage(plot, card, new ImageOptions { Filter = ImageFilter.Pixelated });
}
```

Use `Opaque` when there is no alpha.

## As the target

`BitmapRenderer.Render(target, recorder, options)` draws into a `WritableBitmap`. A picture can even show the bitmap that it is drawn into: it sees the old pixels.

`BitmapRenderer` keeps its own copy of each `WritableBitmap` in a picture. For large ones at their own size, `ReadsWritableBitmapsDirectly = true` saves the copy, but then the bitmap is locked for the whole frame.
