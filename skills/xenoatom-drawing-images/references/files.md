# Load and save

```csharp
Bitmap photo = Bitmap.Load("photo.jpg");                                // also a Stream
Bitmap fromBytes = Bitmap.Decode(File.ReadAllBytes("photo.webp"));
Bitmap later = await Bitmap.LoadAsync(upload, cancellationToken);

photo.Save("photo.png");                                                // the extension chooses
photo.Save("small.jpg", new JpegEncodeOptions { Quality = 80 });
await photo.SaveAsync("photo.png", cancellationToken);
byte[] png = photo.Encode(PngEncodeOptions.Default);
using var stream = new MemoryStream();
photo.Save(stream, new PngEncodeOptions { CompressionLevel = 9 });      // a stream needs options
```

- Reading looks at the first bytes of the file, not at the extension.
- Writing knows `.png`, `.jpg` and `.jpeg`. Another extension throws `NotSupportedException`.
- Photos come upright. Set `IgnoreOrientation` to keep them as stored.
- Colors are converted to sRGB. To keep more see [hdr.md](hdr.md).
- A `WritableBitmap` has `Save` too. It takes a snapshot, so other threads can go on.

## Errors

| Call | A bad file |
| :--- | :--- |
| `Load`, `Decode`, `LoadAsync` | `BitmapDecodeException` with `Error` |
| `TryDecode(bytes, out bitmap, out error)` | `false` and the error |

`BitmapDecodeError` is `UnknownFormat`, `Damaged`, `Unsupported` or `LimitExceeded`. A file that is not there throws as usual in .NET.

## Only the header

```csharp
BitmapInfo info = BitmapInfo.Read("photo.jpg"); // or a span, or a stream
Console.WriteLine($"{info.Codec.Name} {info.Size.Width} x {info.Size.Height}, alpha: {info.HasAlpha}");
```

It also has `Density`, `Profile`, `HasGainMap` and `HotSpot` (of a cursor). `Size` is the size after turning the photo upright, `StoredSize` the one in the file. The number of frames needs a decoder.

## Options of the writers

| | |
| :--- | :--- |
| `JpegEncodeOptions` | `Quality` 1 to 100, `Subsampling` (`Chroma444` for text and sharp red edges) |
| `PngEncodeOptions` | `CompressionLevel`, `Filter` |

## Icons

An `.ico` has several sizes. `MinSize` chooses the smallest that is enough:

```csharp
Bitmap icon = Bitmap.Load("app.ico", new BitmapDecodeOptions { MinSize = new Size32(32, 32) });
```
