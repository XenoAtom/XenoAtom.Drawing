# Images that come later

An `ImageSlot` has a size and a content that you can replace. Record the picture once:

```csharp
var slot = new ImageSlot(new Size32(4000, 3000));             // the size of the photo, from BitmapInfo
recorder.DrawImage(slot, new RectF64(0, 0, 400, 300));        // draws nothing yet

slot.SetContent(thumbnail);
slot.SetContent(photo);                                       // later, from any thread
slot.SetContent(null);                                        // nothing again
```

- `ImageOptions.Source` counts in the size of the **slot**. Content of another size is stretched to it, so a thumbnail fits without other code.
- Any `ImageSource` can be the content: a `Bitmap`, a video, another slot.
- The window does not know of it. Ask for a new frame after `SetContent`.
- One frame never shows two contents. If you draw only what changed, pass `History` in the options (skill `xenoatom-drawing-performance`).

## Load in the background

```csharp
async Task ShowAsync(string path, ImageSlot place, Action askForFrame, CancellationToken cancellationToken)
{
    try
    {
        Bitmap image = await Bitmap.LoadAsync(path, cancellationToken); // decodes on a thread of the pool
        place.SetContent(image);
        askForFrame();
    }
    catch (BitmapDecodeException)
    {
        // leave the placeholder
    }
}
```

`LoadAsync` never holds up the thread of a user interface, and the token stops reading and decoding. Do not wrap `Load` in a `Task.Run`.

## Only what can be seen

`VisibleImages` lists the images of a picture that a window shows, and how many pixels each one covers:

```csharp
var images = new VisibleImages(); // keep it

// The window and 500 pixels below it
images.Update(recorder, new Rect32(0, 0, size.Width, size.Height + 500), options.Transform);
foreach (VisibleImage visible in images.Items)
{
    if (visible.Image is ImageSlot empty && empty.GetContent(out _) is null)
    {
        var minSize = new Size32((int)Math.Ceiling(visible.Size.Width), (int)Math.Ceiling(visible.Size.Height));
        // start to load the file of this slot, with BitmapDecodeOptions.MinSize = minSize
    }
}
```

Keep a table from each slot to its file, and mark the ones that are loading. To free memory, set the content of slots that are far away to `null`.

An image in nine parts or a pattern waits until the whole content is there. To show a file while it arrives see [progressive.md](progressive.md).
