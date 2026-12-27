# Sending a picture to another process

Use `XenoAtom.Drawing.Processes` when one process records a [picture](drawing.md#pictures) and another draws it. The program supplies the transport. This example passes the bytes directly so you can run both sides together.

```csharp
using System.Buffers;
using XenoAtom.Drawing;
using XenoAtom.Drawing.Processes;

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

The [TwoProcesses sample](../samples/TwoProcesses/Program.cs) starts a second process and sends frames through a pipe. Run `dotnet run --project samples/TwoProcesses -c Release` from the repository root. The child writes the last frame to `train.png`.

## One message per frame

Keep one writer and one loader per connection. Each `Write` appends one message. Send its length and bytes, then reuse the buffer with `ResetWrittenCount()`. Deliver every message once, in order. Finish drawing before the next load, which can change live images in earlier pictures.

Both sides must use the same build. The first bytes identify the package version and commit. This check can catch a deployment mistake. It cannot authenticate the sender. The format can change with any build. Never use it to save pictures to a file.

## What stays

Put what moves together in a picture of its own. To scroll it, record a new parent that draws it at another position. A reference to a known path, gradient, glyph run, image or picture takes only an id. The loader returns the same object, so the renderer can reuse its work.

The writer holds weak references. Both sides keep unused ids for up to 120 more messages and up to 64 MiB in total, oldest out first. A resource that comes back after eviction travels in full again.

- Call `Write` even when only an [image slot or writable bitmap](images.md) changed. A slot sends its new content and valid area. A writable bitmap sends the rectangle of changes, or all pixels if its history ran out.
- The receiver needs no fonts or HarfBuzz. Each used glyph travels once per source as an outline, a painting or both. A loaded [glyph source](glyphs.md) knows only the numbers received so far. Later messages can add numbers. The shapes of known glyphs never change.
- For a video, surface view, snapshot or texture, set `PictureWriter.GetImageId` to give the image a number of your own. Set `PictureLoader.GetImage` to look it up. Return only images this sender may use. A different size causes a refusal. Return `null` to draw nothing and try again on the next frame using that image.

## Limits and refusal

Check the length before allocating a receive buffer. Copy shared memory first if the sender can still write it. `PictureLoader.MaxBytes` defaults to 512 MiB. It limits the message length and separately budgets retained resources and working memory. Your buffers, earlier frames you keep and renderer memory are outside that budget.

On refusal, `TryLoad` returns `false`, a null picture and a reason. The loader releases its tables and repeats that reason on every later call. Discard both endpoints and any pending messages. Do the same after a lost message, a failed write or a broken pipe. Start a fresh pair with a complete frame.

The writer does not refuse a picture whose `IsComplete` is `false`; check `picture.IsComplete` before sending it on if omitted nested pictures matter.

The package alone provides no security boundary. A small message can describe a picture that takes a long time to draw, for example one that draws the same child twice at every level. When you draw a picture from an untrusted process, use `Draw(picture, maxWork, matrix)` to [limit the work it can take](rendering.md#pictures-of-strangers).
