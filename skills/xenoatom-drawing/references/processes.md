# Pictures between processes

A `PictureWriter` turns pictures into bytes, and a `PictureLoader` in the other process makes pictures of them. Use it to record in one process and draw in another.

> **Both sides need exactly the same build of the library.** The format changes with any version. It is not a file format: save your own model, or a PNG.

```csharp
using System.Buffers;
using XenoAtom.Drawing;

// Sender: one writer for each connection
var writer = new PictureWriter();
var bytes = new ArrayBufferWriter<byte>();
var recorder = new PictureRecorder();
recorder.FillEllipse(new(4, 4, 60, 60), Colors.Teal);
writer.Write(recorder.Finish(), bytes); // one message. Send its length, then its bytes
// bytes.ResetWrittenCount() after sending

// Receiver: one loader for each connection, messages in order, each one once
var loader = new PictureLoader { MaxBytes = 64L << 20 };
if (!loader.TryLoad(bytes.WrittenSpan, out Picture? picture, out string? error))
{
    throw new InvalidDataException(error); // close the connection
}
picture.ToBitmap(new(64, 64)).Save("circle.png");
```

- The first message carries paths, images and glyphs. Later ones refer to them. So keep the parts that stay the same as `Picture` objects, and a scroll sends only a few bytes.
- Call `Write` for each frame, also when only an `ImageSlot` or a `WritableBitmap` has changed.
- Finish drawing a frame before you load the next one.
- The receiver needs no fonts.
- After a failed `Write`, a lost message or a `TryLoad` that returns `false`, start again: new writer, new loader, whole frame.

## Images that cannot travel

Video, surface views, snapshots and GPU textures are not sent. The sender gives a number, and the receiver finds its own image, of the same size:

```csharp
var writer = new PictureWriter { GetImageId = image => 1 };
var loader = new PictureLoader { GetImage = number => number == 1 ? target : null };
```

## A sender that you do not trust

- Check the length against a limit before you allocate. Copy shared memory first.
- Limit the work too: `recorder.Draw(picture, maxWork: 4000L * size.Width * size.Height)`.
- The check of the build does not prove who sent the message.

A complete pair of programs with a pipe: [TwoProcesses](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/samples/TwoProcesses/Program.cs).
