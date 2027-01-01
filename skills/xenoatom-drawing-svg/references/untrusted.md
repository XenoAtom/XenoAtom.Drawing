# SVG files from strangers

The reader opens no file and no address, and runs no script. Limits are on by default, also without options:

| `SvgOptions` | Default | Above it |
| :--- | :--- | :--- |
| `MaxLength` | 32 MiB of a file, or as many `char` of a string | The file is an error |
| `MaxElements` | 250,000 units of work. Each copy of a `use` counts | The file is an error |
| `MaxImageBytes` | 256 MiB of decoded pixels | The image is left out |

For uploads take less:

```csharp
private static readonly SvgOptions s_upload = new()
{
    MaxLength = 2 << 20,
    MaxElements = 50_000,
    MaxImageBytes = 32L << 20,
    Fonts = FontCollection.FromFolder("fonts"), // the same result on each server
};

static byte[]? MakePreview(byte[] upload, CancellationToken cancellationToken)
{
    if (!SvgPicture.TryParse(upload, s_upload, out SvgPicture? svg, out string? error))
    {
        Console.WriteLine($"Rejected: {error}");
        return null;
    }
    var size = new Size32(512, 512);
    double scale = Math.Min(size.Width / svg.Size.Width, size.Height / svg.Size.Height);
    if (!double.IsFinite(scale) || scale <= 0)
    {
        return null;
    }

    // A small file can ask for endless work, such as hundreds of large blurs
    var recorder = new PictureRecorder();
    recorder.Draw(svg.Picture, maxWork: 1000L * size.Width * size.Height, Matrix3x2F64.CreateScale(scale));

    using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
    stop.CancelAfter(TimeSpan.FromSeconds(5));
    var target = new WritableBitmap(size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
    RenderResult result = new BitmapRenderer { MaxThreads = 1 }.Render(
        target,
        recorder,
        new RenderOptions { Background = Colors.White, BlendSpace = BlendSpace.EncodedSrgb },
        stop.Token); // throws OperationCanceledException
    return result.IsComplete ? target.Snapshot().Encode(PngEncodeOptions.Default, stop.Token) : null;
}
```

- `maxWork` counts filled pixels. 1000 times the target is generous for an icon.
- `RenderResult.OmittedBy` has `RenderLimitKinds.Work` if the limit was reached.
- Never pass a link of the file to `File.Open` or an `HttpClient` without a check: `LoadImage` gets what the stranger wrote.
- Send a PNG to other users, not the SVG: in a browser, the original can run scripts.
