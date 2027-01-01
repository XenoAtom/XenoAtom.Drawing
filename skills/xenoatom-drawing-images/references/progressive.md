# Show a file while it arrives

Give each part of the file to the decoder, and decode again when you draw:

```csharp
static async Task LoadAsync(Stream stream, IBitmapCodec codec, ImageSlot slot, Action askForFrame, CancellationToken cancellationToken)
{
    using BitmapDecoder decoder = codec.CreateDecoder(new BitmapDecodeOptions { AllowIncomplete = true });
    WritableBitmap? target = null;
    var buffer = new byte[64 * 1024];
    int count;
    do
    {
        count = await stream.ReadAsync(buffer, cancellationToken);
        BitmapDecodeStatus status = decoder.Update(buffer.AsSpan(0, count), isFinalBlock: count == 0);
        if (status != BitmapDecodeStatus.NeedsHeader && decoder.FrameCount > 0)
        {
            target ??= decoder.CreateTarget();
            BitmapDecodeResult result = decoder.Decode(0, target, cancellationToken);
            slot.SetContent(target, result.Available); // only the pixels that are there
            askForFrame();
        }
    }
    while (count > 0);
}
```

| Member | Meaning |
| :--- | :--- |
| `Update` | Cheap. Keeps the bytes and reads the header |
| `Decode` | The work. Call it at most once per frame of the window, not for each packet |
| `BitmapDecodeResult.Available` | The area that has pixels |
| `BitmapDecodeResult.Changed` | The area with new pixels since the last call |
| `BitmapDecodeResult.IsFinal` | No better pixels will come |
| `decoder.Info` | The header, once it is there: `Size`, `HasAlpha` |

- The codec comes from `BitmapCodecs.Find(firstBytes)`. It needs the start of the file, so read the first part before you create the decoder, and pass it to `Update` too.
- The size of the slot must be known when you lay out the page. Take it from `decoder.Info`, or from the HTML or the database.
- A progressive JPEG and an interlaced PNG show the whole image at once, first soft, then sharp.
- Without `AllowIncomplete`, a file that ends too early throws a `BitmapDecodeException` at the end.
- On an error, keep what the target has or set the slot to a placeholder.
