# From a picture to pixels

## One bitmap

```csharp
Bitmap bitmap = picture.ToBitmap(new(1280, 720), new RenderOptions
{
    Background = Colors.White,
    Transform = Matrix3x2F64.CreateScale(2), // 640 x 360 units
});
bitmap.Save("picture.png");                                     // .png or .jpg
bitmap.Save("small.jpg", new JpegEncodeOptions { Quality = 85 });
byte[] file = bitmap.Encode(PngEncodeOptions.Default);          // for a web response
```

`PictureRecorder` has the same `ToBitmap`, and keeps its content. A JPEG has no alpha: set a `Background`.

To crop, move the picture: `Transform = Matrix3x2F64.CreateTranslation(-area.Left, -area.Top)`.

## Many frames

```csharp
var renderer = new BitmapRenderer(); // keep all of them
var target = new WritableBitmap(new Size32(1280, 720), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
var options = new RenderOptions { Background = Colors.White };

for (var i = 0; i < 100; i++)
{
    recorder.Clear();
    DrawFrame(recorder);
    renderer.Render(target, recorder, options);
    target.Save($"frame-{i:000}.png"); // or LockRead() for the pixels, without a copy
}
```

After the first frames, `Render` allocates nothing, but the first write after a `Save` or `Snapshot` copies all pixels, because the file or the snapshot keeps the old ones. `ToBitmap` in a loop allocates each bitmap.

| `Background` | The target |
| :--- | :--- |
| A color | Every pixel is written. No clearing needed |
| `Colors.Transparent` | Starts empty |
| Not set | Keeps its old pixels, and the picture goes over them |

## Into memory of your own

```csharp
var buffer = new BitmapSpan(size, BitmapFormat.Bgra8Srgb, BitmapAlpha.PremultipliedEncoded, pixels, stride: size.Width * 4);
new BitmapRenderer().Render(buffer, picture, new RenderOptions { Background = Colors.Transparent });
```

`Bgra8Srgb` with `PremultipliedEncoded` is what GDI, WPF (`Pbgra32`), Cairo and most windows take.

## On a server

- Without a GPU there is nothing native to install for `XenoAtom.Drawing`. A Linux container may have no fonts: ship your own.
- One `BitmapRenderer` per worker, with `MaxThreads = 1` when many requests run at once. By default a large picture uses several threads.
- Cancel a frame with a token. The target then has old and new pixels:

```csharp
using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(2));
try
{
    new BitmapRenderer().Render(target, picture, new RenderOptions { Background = Colors.White }, stop.Token);
}
catch (OperationCanceledException)
{
    // discard the target
}
```

## Was all of it drawn?

Only a target that is too large throws. A picture that has too much in it is drawn without some parts. Ask:

```csharp
Bitmap result = picture.ToBitmap(size, new RenderOptions(), out RenderResult info);
if (!info.IsComplete || !info.HasFullQuality)
{
    Console.WriteLine($"Left out: {info.OmittedBy}. Lower quality: {info.ReducedBy}");
}
```

## Compare in tests

The renderer without a GPU gives the same pixels for any number of threads. A new version can change single pixels, and a GPU rounds in other places, so allow a small difference.
