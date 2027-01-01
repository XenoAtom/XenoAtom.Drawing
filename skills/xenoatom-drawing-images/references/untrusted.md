# Files from strangers

A file of a few kilobytes can ask for gigabytes. Limits are checked **before** memory is allocated. The defaults are 32,768 x 32,768 pixels and 512 MiB. For uploads take less:

```csharp
private static readonly BitmapDecodeOptions s_upload = new()
{
    MaxWidth = 8192,
    MaxHeight = 8192,
    MaxBytes = 128L << 20,             // decoded pixels and working memory
    MaxAnimationPixels = 100_000_000,  // all frames together
};

static byte[]? MakeAvatar(byte[] file, CancellationToken cancellationToken)
{
    const int Side = 256;
    var options = new BitmapDecodeOptions
    {
        MaxWidth = s_upload.MaxWidth,
        MaxHeight = s_upload.MaxHeight,
        MaxBytes = s_upload.MaxBytes,
        MinSize = new Size32(Side, Side), // a large JPEG is decoded smaller
    };
    if (!Bitmap.TryDecode(file, options, out Bitmap? image, out BitmapDecodeError? error, cancellationToken))
    {
        Console.WriteLine($"Rejected: {error}");
        return null;
    }

    double side = Math.Min(image.Width, image.Height);
    var source = RectF64.FromSize((image.Width - side) / 2, (image.Height - side) / 2, side, side);
    var recorder = new PictureRecorder();
    recorder.DrawImage(image, new RectF64(0, 0, Side, Side), new ImageOptions { Source = source });
    return recorder.ToBitmap(new Size32(Side, Side), new RenderOptions { Background = Colors.White })
        .Encode(new JpegEncodeOptions { Quality = 85 }, cancellationToken);
}
```

- Limit the length of the upload before you read it into memory. The decoder cannot do that for you.
- Encoding again removes metadata such as the place of a photo, and everything that was hidden in the file.
- Pass a `CancellationToken` with a time limit.
- `AllowIncomplete` accepts cut files. Leave it off for uploads.
- A profile that cannot be converted is an error, `Unsupported`, not a picture with wrong colors. `IgnoreUnsupportedProfile` loads it anyway.

For SVG files see the skill `xenoatom-drawing-svg`. Fonts of strangers need a process of their own: see `xenoatom-drawing-text`.
