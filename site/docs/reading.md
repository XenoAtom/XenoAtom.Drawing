---
title: Reading and sending pictures
---
# Reading and sending pictures

Use `Picture.Read()` to see what a [picture](drawing.md) draws, for example to count its glyphs.

```csharp
var reader = picture.Read();
long count = 0;
while (reader.MoveNext())
{
    if (reader.Kind == PictureItemKind.Glyphs)
    {
        count += reader.Glyphs.Count;
    }
}
```

This counts the glyphs inside layers too. A draw of another picture is one item. To count its glyphs, read `reader.Picture` in turn when `Kind` is `PictureItemKind.Picture`.

To [send the whole picture](#send-a-picture-to-another-process), give it directly to a `PictureWriter`.

## Read an item

Call `MoveNext` before you read the first item. Check `Kind` before you use a property. A property for another kind throws `InvalidOperationException`.

| `PictureItemKind` | What you can read |
| :--- | :--- |
| `FillRect`, `FillEllipse` | `Rect` and `Paint` |
| `StrokeLine` | `From`, `To`, `Stroke` and `Paint` |
| `Fill` | `Path`, `FillRule` and `Paint` |
| `Glyphs` | `Glyphs`, `Paint` and `GlyphOptions` |
| `Image` | `Image`, `Destination` and `ImageOptions` |
| `Picture` | `Picture` and its limit `MaxWork`, if any |
| `Layer` | `LayerOptions` and `ReadFilterChanges()` |
| `ClipUnion` | `ClipShapeCount` and `GetClipShape(i)` |

`Transform` maps a draw into its parent coordinates. Each shape in a clip union has its own matrix. The reader lives on the stack, so copy what you need before an `await`.

An `ImageSlot` stays a slot. To see its current image and the part you can draw, call `slot.GetContent(out var validArea)`. When you follow references, keep a set of objects you have seen. Several draws can share a picture, and a slot can lead back to itself.

## Marks

A mark tells a tool which draws belong to a link, a control or a part of a document. Keep the meaning of the number in your own table.

```csharp
using (recorder.Mark(42))
using (recorder.Clip(card))
{
    recorder.Draw(picture);
}
```

You get a `Mark` item before the group and an `EndMark` after it. Both have the same `MarkId`. Marks can nest. An empty mark disappears. Changing the number leaves the pixels and [redraw history](redraw.md) alone.

## Record a copy

The [ReadPicture sample](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/samples/ReadPicture/PictureReplay.cs) reads each item in order and records it again.

- Keep a stack of scopes. At `EndClip`, `EndLayer` and the other ends, dispose the last scope you opened.
- Keep empty layers and planes too. A layer with `BlendMode.Clear` can erase earlier draws, and a plane can separate two groups in a [space](planes.md).
- Pass the filter changes along with the layer options. The options alone give the original values of the [filters](effects.md).
- For a kind you do not know, continue only if `CanSkip` is true.

The recording can be shorter than the calls that made it. A rectangular path can become a `FillRect`. A single shape can take the opacity of its layer. If recording left out a nested picture, `picture.IsComplete` is false. Check it before you make a copy or send the picture.

### Find the font

For [text](text.md) you recorded with `IncludeTextInGlyphs`, read `GlyphRun.Text` and `Clusters`. To find the file behind a glyph, ask its source.

```csharp
static void WriteFace(GlyphRun run, Stream output)
{
    if (Font.TryGetFont(run.Source, out var font))
    {
        var face = font.Face;
        var bytes = new byte[face.DataLength];
        face.CopyDataTo(bytes);
        output.Write(bytes);
    }
}
```

This writes the whole file, unpacked for a web font. Keep `FaceIndex` too if the file has several faces. Check the font license before you share the file.

Use `run.Size` for the size. Several sizes can share a source. A [source of your own](text-lines.md#an-icon-font) has no `Font` to return.

## Send a picture to another process

A `PictureWriter` writes pictures as bytes, and a `PictureLoader` in the other program makes pictures of them. **Both programs must use the same build of the library.** You provide the pipe or other connection. Here both ends share a buffer so you can try them in one program.

```csharp
using System.Buffers;
using XenoAtom.Drawing;

var recorder = new PictureRecorder();
recorder.FillEllipse(new(4, 4, 60, 60), Colors.Teal);
var writer = new PictureWriter();
var bytes = new ArrayBufferWriter<byte>();
writer.Write(recorder.Finish(), bytes);

// In the drawing process, give the loader exactly the bytes of this frame.
var loader = new PictureLoader();
if (!loader.TryLoad(bytes.WrittenSpan, out var picture, out var error))
{
    throw new InvalidDataException(error);
}
picture.ToBitmap(new(64, 64)).Save("circle.png");
```

The [TwoProcesses sample](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/samples/TwoProcesses/Program.cs) starts a child process and sends frames through a pipe. The child saves the last frame as `train.png`.

### One message per frame

1. Keep one writer and one loader per connection. Each `Write` appends one message.
2. Send its length and its bytes. You can then call `ResetWrittenCount()` to reuse the buffer.
3. Give `TryLoad` each complete message once, in order. Finish drawing before the next load, which can change images in earlier frames.

The format can change with any build, also within 1.x. Keep your document in its own format.

### What changes between frames

The first message carries the paths, images, glyphs and pictures it uses. Later messages can refer to them by number. Keep the parts that stay the same as pictures so that a scroll needs only a new parent.

- Call `Write` even when only a [slot or writable bitmap](live-images.md) changed.
- The receiver needs no fonts or HarfBuzz to draw the picture. The writer sends the shapes of the glyphs it uses.

A video, surface view, snapshot or texture does not travel. The sender gives it a number, and the receiver finds its own image for this number:

```csharp
// Number 1 is the camera in both processes
var writer = new PictureWriter { GetImageId = image => 1 };
var loader = new PictureLoader { GetImage = number => number == 1 ? target : null };
```

Return only an image that the sender may use. It must have the size that was recorded. With `null`, nothing is drawn, and the next frame asks again.

### Limits and errors

Check the length before you allocate a buffer. `PictureLoader.MaxBytes` limits the message size and sets a budget for resources and working memory. Copy shared memory first if the sender can still write it.

The build check cannot tell you who sent the message. Even a small message can ask the renderer to draw the same picture many times. For a picture you do not trust, limit the work of [drawing it](rendering.md) with `Draw(picture, maxWork)`.

If `TryLoad` returns `false`, read `error` and close the connection. A failed write or a lost message also ends the sequence. Discard pending messages and start with a new writer, a new loader and a complete frame.
