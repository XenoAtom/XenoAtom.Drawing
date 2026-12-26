# Images: bitmaps, PNG and JPEG

`XenoAtom.Drawing` has images in memory, [draws](#drawing) them, and reads and writes PNG and JPEG. The codecs are managed code, so there is no native library, and a damaged or hostile file cannot do more than throw a `BitmapDecodeException`.

```csharp
Bitmap photo = Bitmap.Load("photo.jpg");        // or LoadAsync, or Decode for bytes in memory
photo.Save("photo.png");                        // the extension chooses the format
photo.Save("small.jpg", new JpegEncodeOptions { Quality = 80 });

// Without decoding the pixels
BitmapInfo info = BitmapInfo.Read("photo.jpg");
Console.WriteLine($"{info.Codec.Name}, {info.Size}, {info.Profile}");

// A thumbnail: JPEG decodes 1/2, 1/4 or 1/8 of the size in much less memory
Bitmap thumbnail = Bitmap.Load("photo.jpg", new BitmapDecodeOptions { MinSize = new Size32(320, 0) });
```

## The types

| Type | What it is |
| :--- | :--- |
| `Bitmap` | Pixels that never change. Any thread can use it, a renderer copies it to the GPU once, and there is nothing to dispose |
| `WritableBitmap` | Pixels that change: a video, a plot, or what a program paints itself. It knows which area has changed |
| `BitmapFormat` | How the pixels are stored |
| `BitmapAlpha` | What their alpha means: `Opaque`, `Straight` or `PremultipliedLinear` |
| `BitmapInfo` | What a file says about its image: size, orientation, profile, and more |
| `BitmapDecodeOptions` | What to make of a file, and how much it may cost |
| `PngEncodeOptions`, `JpegEncodeOptions` | How to write a file |
| `ColorProfile` | What the numbers of a file mean as colors |
| `IBitmapCodec`, `BitmapCodecs` | The place for other formats |

## Pixels

The first row is the top of the image, and rows follow each other without a gap.

| Format | A pixel | Light |
| :--- | :--- | :--- |
| `Rgba8Srgb` | 4 bytes: red, green, blue, alpha. The default | sRGB |
| `Bgra8Srgb` | 4 bytes: blue, green, red, alpha | sRGB |
| `Gray8Srgb` | 1 byte, always opaque | sRGB |
| `Rgb10Srgb` | A `uint`: 10 bits each for red, green and blue, from low to high. The top two bits are set. Always opaque | sRGB |
| `RgbaF16Linear` | Four `Half`. Keeps colors that sRGB does not have, below 0 and above 1 | Linear |

```csharp
var size = new Size32(256, 64);
Bitmap gradient = Bitmap.Create(size, BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, size, static (pixels, size) =>
{
    for (var i = 0; i < pixels.Length; i++)
    {
        pixels[i] = (byte)(i % size.Width);
    }
});
Bitmap linear = gradient.ConvertTo(BitmapFormat.RgbaF16Linear);
```

- `PremultipliedLinear` means that the colors were multiplied by the alpha **in linear light**, and then encoded. [Skia, WPF and Cairo](#pixels-of-other-libraries) mean something else with "premultiplied".
- `ConvertTo` goes through linear light. It clips colors that a format does not have, and gray is the luminance. An alpha is never lost silently: say `BitmapAlpha.Opaque` to drop it.

### Pixels of other libraries

Skia, WPF, Cairo and many others multiply the numbers that are already encoded. Half transparent white is 128 there, and 188 in a bitmap that is `PremultipliedLinear`. The bytes do not say which one they are, so a wrong value gives wrong colors, and no exception. Bring such pixels here as `Straight`:

- **Skia:** read them with `SKAlphaType.Unpremul`.
- **WPF:** convert them to `PixelFormats.Bgra32` instead of `Pbgra32`.
- **Cairo** has only multiplied pixels. Divide them by the alpha. This changes the array, whose rows must have no gaps:

```csharp
static Bitmap FromCairo(byte[] pixels, Size32 size)
{
    for (var i = 0; i < pixels.Length; i += 4)
    {
        var alpha = pixels[i + 3];
        for (var j = i; j < i + 3 && alpha > 0; j++)
        {
            pixels[j] = (byte)Math.Min(255, (pixels[j] * 255 + alpha / 2) / alpha);
        }
    }
    return new Bitmap(size, BitmapFormat.Bgra8Srgb, BitmapAlpha.Straight, pixels);
}
```

For the other way, `ConvertTo` gives `Straight` pixels, which Skia and WPF can read. For Cairo, multiply them.

## Pixels that change

```csharp
var plot = new WritableBitmap(new Size32(640, 480), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);

using (var writer = plot.LockWrite(new Rect32(100, 50, 140, 60)))
{
    for (var y = 0; y < writer.Area.Height; y++)
    {
        writer.GetRow(y).Fill(255);
    }
}
```

Give the area that changes: only this area is copied to the GPU and drawn again. The bitmap is locked until the end of `using`, also for a thread that draws it, so keep it short. Do not use a row or the pixels after that. In a bitmap that is `Opaque`, write the full alpha, and set the top two bits of `Rgb10Srgb`. If you already have the pixels, `Write` copies them in one call, and there is no lock to end. `ToBitmap` makes a copy that never changes, for example to save it.

A program that keeps its own copy of the pixels asks for the changes:

```csharp
long revision = 0;
using (var reader = plot.LockRead())
{
    Rect32 changed = reader.GetChangesSince(revision); // the whole bitmap for 0 or a revision that is too old
    revision = reader.Revision;
}
```

## Drawing

```csharp
recorder.DrawImage(photo, new RectF64(0, 0, 320, 240));

// One picture of a sheet
recorder.DrawImage(sheet, new RectF64(10, 10, 42, 42), new ImageOptions { Source = new RectF64(64, 0, 96, 32) });

// Turned, and then also half transparent
recorder.DrawImage(photo, new RectF64(0, 0, 320, 240), Matrix3x2F64.CreateRotation(0.1));
recorder.DrawImage(photo, new RectF64(0, 0, 320, 240), new ImageOptions { Opacity = 0.5 }, Matrix3x2F64.CreateRotation(0.1));
```

The image is stretched to the destination, so give both the same proportions. The edges of a destination between two pixels, or of a turned one, are smooth.

| `ImageOptions` | Meaning | Default |
| :--- | :--- | :--- |
| `Source` | The part to draw, in pixels of the image. The filter reads only pixels that touch it, in the [copy that is drawn](vulkan.md#limits). Outside of the image, its border goes on | The whole image |
| `NineSliceCenter` | The middle of an image in [nine parts](#nine-parts) | Not split |
| `NineSlicePixelsPerUnit` | How many pixels of the image are in one unit of the destination, in the corners of nine parts. Without `NineSliceCenter`, it does not count | 1 |
| `Filter` | How pixels are mixed | `LinearMipmap` |
| `Opacity` | What the alpha is multiplied with, from 0 to 1 | 1 |

### Filters

| `ImageFilter` | For | When the image gets smaller |
| :--- | :--- | :--- |
| `LinearMipmap` | Everything. The default | Smaller copies of the image are used, so nothing flickers |
| `Linear` | An image that is a bit smaller and must stay sharp | Below half of the size, pixels are skipped, and fine lines get holes |
| `Nearest` | Pixel art, and looking at pixels | Pixels are skipped |
| `Cubic` | Enlarging: sharper than `Linear`. At an edge, it can be a bit brighter or darker than the pixels | The same as `LinearMipmap` |

- Pixels are mixed in linear light and multiplied by their alpha, so a transparent pixel leaves no dark edge.
- An image that is drawn with its size on whole pixels of the target keeps every pixel, with each filter. Only `Cubic` changes a premultiplied color that is brighter than its alpha: it cuts it off there.
  `Linear` and `LinearMipmap` then read one pixel instead of four, so this is also the fastest way to draw an image.
- `Linear` and `LinearMipmap` round a place in the image to 1/256 of a pixel of the copy that they read, because GPUs do that. So an image looks the same with and without a GPU.
- `LinearMipmap` takes the direction in which the image gets smaller the most. An image that is only squeezed in one direction also gets softer in the other one.

### Nine parts

A button or a frame of any size can come from one small image. `NineSliceCenter` is the part of the image that stretches:

```csharp
// 64 × 64 pixels for a display with a scale of 2. The corners have 16 pixels, which are 8 units.
recorder.DrawImage(button, new RectF64(20, 60, 180, 100), new ImageOptions { NineSliceCenter = new RectF64(16, 16, 48, 48), NineSlicePixelsPerUnit = 2 });
```

- The corners keep their size: a pixel of the image is one unit of the destination, unless `NineSlicePixelsPerUnit` says something else. A matrix changes them like everything else.
- The parts between the corners stretch along their side, and the middle in both directions.
- If the destination is too small for the corners, all of them shrink by the same factor until they fit.
- `NineSliceCenter` can touch a side of the image. Then there are no corners at this side.

No line can be seen between the parts, also if the image is turned.

### Patterns, and images in other shapes

An `ImagePattern` fills any shape, any stroke and any text. It becomes a [paint](paints.md) by itself, as a gradient does:

```csharp
// Paper that repeats
recorder.FillRect(new RectF64(0, 0, 800, 600), new ImagePattern(paper) { TileX = ImageTile.Repeat, TileY = ImageTile.Repeat });

// A photo of 400 × 400 pixels in a circle of 100 units
recorder.FillEllipse(new RectF64(20, 20, 120, 120), new ImagePattern(photo)
{
    Transform = Matrix3x2F64.CreateFromRects(new RectF64(0, 0, 400, 400), new RectF64(20, 20, 120, 120)),
});
```

A pixel of the image is one unit of the shape, and the image begins at the origin and not at the shape. `Transform` changes both.

| `ImageTile` | What is outside of the image |
| :--- | :--- |
| `Clamp` | Its border goes on. The default |
| `Repeat` | The image starts again |
| `Mirror` | It starts again, and every second one is mirrored |
| `None` | Nothing. Each filter except `Nearest` makes the edge of the image soft |

### Pictures with a `WritableBitmap`

A `Picture` never changes, but the pixels of a `WritableBitmap` in it can. They are the ones that the bitmap has when a renderer draws the picture, so the same picture shows a new frame of a video without being recorded again. A frame that is on its way to the screen keeps its pixels.

`Render` reads the bitmap when its pixels have changed since the last frame. Then it waits while another thread writes, and throws an `InvalidOperationException` if the thread that calls it still reads or writes the bitmap itself. If nothing has changed, it draws the pixels that it has and never waits.

Pixels that the GPU makes, such as a 3D view, need no bitmap: see [Textures of the application](vulkan.md#textures-of-the-application).

### What draws nothing

- A source, a center or a destination that is empty, or has a number that is infinite or `NaN`. This includes a center completely outside of the source.
- An `Opacity` or a `NineSlicePixelsPerUnit` that is not finite or not above 0. Without `NineSliceCenter`, the second one does not count.
- An `ImagePattern` or a call with a matrix that is not finite.

Huge numbers draw something finite: an image that is much smaller than a pixel is one color. An `ImageFilter` or an `ImageTile` that does not exist counts as the default.

## Colors

**A bitmap is always sRGB, or linear light with the primaries of sRGB.** The decoder converts the numbers of a file, so there is no profile to carry around. Choose `RgbaF16Linear` to keep the strong colors of a photo in Display P3. All other formats clip them.

```csharp
var options = new BitmapDecodeOptions { Format = BitmapFormat.RgbaF16Linear };
Bitmap wide = Bitmap.Load("photo-p3.jpg", options);
```

A decoded bitmap is `Opaque` if its format has no alpha, or if every pixel has the full alpha in that format. Otherwise it is `Straight`.

What counts in a PNG is the first of these that can be converted: `cICP`, `iCCP`, `sRGB`, `gAMA` with `cHRM`. In a JPEG, it is the ICC profile. A file without any of them is sRGB.

| Description | Supported |
| :--- | :--- |
| ICC profile | Red, green and blue with a matrix and curves, such as Display P3, Adobe RGB and ProPhoto RGB. Gray with a curve |
| `cICP`, primaries | sRGB (1), BT.470 BG (5), SMPTE 170M (6, 7), Rec. 2020 (9), DCI-P3 (11), Display P3 (12) |
| `cICP`, curves | BT.1886 (1, 6, 14, 15), gamma 2.2 (4), gamma 2.8 (5), linear (8), sRGB (13), PQ (16) |

In PQ, white has 203 candelas per square meter, and brighter colors have numbers above 1.

**Other profiles are refused**, such as those for printing, which describe four inks with tables. Their numbers would give wrong colors, and nobody would know. Set `IgnoreUnsupportedProfile` to take the numbers as if there were no profile. `BitmapInfo.Profile` tells before decoding whether this is necessary.

## Files

**Streams.** `BitmapInfo.Read(stream)` reads ahead and can pass the end of the image. To decode from the same stream afterwards, return to the start of the image. `Bitmap.Load(stream)` reads to the end of the stream. Both leave it open.

**Orientation.** A photo that was taken with a turned camera is turned upright. `BitmapInfo.StoredSize` is the size before that, and `IgnoreOrientation` leaves the pixels as they are stored.

**PNG.** All kinds of colors, all bit depths, interlaced files and transparency. 16 bits are kept in `RgbaF16Linear` as well as a `Half` can, and rounded in the other formats. Writing keeps every pixel, whatever the options. Only two kinds of bitmaps change: linear light becomes sRGB with 16 bits, and premultiplied colors are divided by their alpha.

**JPEG.** Baseline and progressive files with 8 bits, in gray, YCbCr, RGB, or with the four inks that Adobe writes. The pixels are the same as those of libjpeg-turbo with its default settings, bit by bit. Not supported are 12 bits, arithmetic coding, and files without a loss. Writing gives baseline files, and refuses a bitmap with an alpha: draw it over a color first, or drop the alpha.

**Damaged files.** A file that is damaged or ends too early gives a `BitmapDecodeException`, and never half of an image. `Error` says what kind of failure it is:

| `BitmapDecodeError` | Meaning |
| :--- | :--- |
| `UnknownFormat` | No codec knows the first bytes |
| `Damaged` | The file breaks the rules of its format, or its end is missing |
| `Unsupported` | The file is valid, but needs something that the codec does not have |
| `LimitExceeded` | The image needs more than the options allow |

**Limits.** A small file can ask for a huge image. By default, an image has at most 32,768 × 32,768 pixels and needs at most 512 MiB, for its pixels and for the work of the codec together. Both are checked before memory is allocated. For files from strangers, choose what your program needs:

```csharp
var limits = new BitmapDecodeOptions { MaxWidth = 8192, MaxHeight = 8192, MaxMemory = 128L << 20 };
Bitmap avatar = await Bitmap.LoadAsync(upload, limits, cancellationToken);
```

The limits also bound the time. A JPEG can go over all its pixels up to 256 times: a file of 400 KB that is made for this takes about 5 seconds with the default limits, on an Apple M4 Pro. A smaller `MaxMemory` makes this shorter, and the `CancellationToken` stops it at any time.

## Other formats

A codec for WebP, AVIF or anything else implements `IBitmapCodec`. After `Register`, all methods above know it, and the one that was registered last is asked first. Reading chooses the codec by the first bytes of a file, not by its name. Saving chooses it by the extension, or by the type of the options if there are any.

```csharp
BitmapCodecs.Register(new MyWebPCodec());
```

`Decode` of a codec has little to do for the options. `CreateBitmap` turns plain pixels upright, converts their profile and their format, and checks the limits:

```csharp
public Bitmap Decode(ReadOnlySpan<byte> data, BitmapDecodeOptions options, CancellationToken cancellationToken)
{
    if (!TryReadInfo(data, out var info))                       // size, orientation, profile
    {
        throw new BitmapDecodeException(BitmapDecodeError.Damaged, "The file ends too early.");
    }
    options.ThrowIfTooLarge(info.StoredSize, 4L * info.StoredSize.Width * info.StoredSize.Height);
    byte[] pixels = DecodePixels(data, cancellationToken);      // red, green, blue, alpha
    return options.CreateBitmap(info, info.StoredSize, pixels, stride: info.StoredSize.Width * 4);
}
```

## Speed

Images of 2048 × 1365 pixels on an Apple M4 Pro with one thread, beside SkiaSharp 4.159, which has libjpeg-turbo and libpng inside:

| Task | XenoAtom.Drawing | SkiaSharp | Ratio |
| :--- | ---: | ---: | ---: |
| Decode a JPEG | 4.5 ms | 3.3 ms | 1.4 |
| Decode a JPEG at 1/4 of its size | 2.3 ms | | |
| Decode a JPEG with Display P3 to sRGB | 13.6 ms | 23.3 ms | 0.6 |
| Decode a PNG, photo | 16.1 ms | 13.6 ms | 1.2 |
| Decode a PNG, screenshot | 2.8 ms | 3.6 ms | 0.8 |
| Encode a JPEG | 9.2 ms | 9.0 ms | 1.0 |
| Encode a PNG, photo | 149 ms | 416 ms | 0.4 |
| Encode a PNG, screenshot | 25 ms | 58 ms | 0.4 |
| sRGB to linear light in half floats | 5.6 ms | 7.1 ms | 0.8 |
| Half floats to sRGB | 6.2 ms | 7.8 ms | 0.8 |

`Load` and `Decode` work on the thread that calls them. `LoadAsync` reads the file without blocking a thread and decodes on the thread pool.
